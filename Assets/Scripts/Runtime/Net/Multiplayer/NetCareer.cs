// NetCareer.cs
// Remake (the multiplayer progression rework, docs/notes/multiplayer-progression.md): the session's side of the pilot
// career (Data.Career). On each game: the wing bonus's squadmates in the orbit, a minute flown beside them (Wingtime), the
// pilot's card on NetPlayer (rank, face, statistics, motto) for the others' profile cards, the deeds the server must hear
// about (kills for the squad's share and the world's goals, ore, trade) sent in batches, and what the server hands back
// (a squadmate's kill, an assist, a reward). On the server: a kill shared with the killer's squadmates flying in the same
// orbit, assists for everyone else who hit an NPC in its last 20 s, rewards paid (credits through the profile's saved game,
// NetProfiles.MoveCredits, so its upload check fits them).

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetCareer
    {
        const float WingSeconds = 60f, CardSeconds = 4f, FlushSeconds = 2f;
        static float wingTimer, cardTimer, flushTimer;
        static string cardSent;
        static readonly Dictionary<Deed, long> pending = new Dictionary<Deed, long>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            wingTimer = cardTimer = flushTimer = 0f;
            cardSent = null;
            pending.Clear();
        }

        /// <summary>Squadmates of the local player flying in the same orbit (both in space).</summary>
        public static int MatesInOrbit()
        {
            var me = NetPlayer.Local;
            if (me == null || !me.IsSpawned || me.SquadId == 0 || !me.InSpace) return 0;
            int n = 0;
            foreach (var p in NetPlayer.All)
                if (p != null && p != me && p.IsSpawned && p.SquadId == me.SquadId && p.InSpace && p.Station == me.Station) n++;
            return n;
        }

        /// <summary>GameHooks.CareerDeed: what the server must hear about, gathered for a batch.</summary>
        public static void OnDeed(Deed deed, long amount)
        {
            if (!NetGame.Active || amount <= 0) return;
            switch (deed)
            {
                case Deed.Kill: case Deed.PirateKill: case Deed.Ore: case Deed.TradeProfit: case Deed.Mission:
                    pending.TryGetValue(deed, out long n);
                    pending[deed] = n + amount;
                    break;
            }
        }

        /// <summary>Every game, every frame (NetState.Update).</summary>
        internal static void Tick(NetState state)
        {
            var me = NetPlayer.Local;
            if (me == null || !me.IsSpawned) return;
            float dt = Time.unscaledDeltaTime;
            if (MatesInOrbit() > 0)
            {
                if ((wingTimer += dt) >= WingSeconds) { wingTimer = 0f; Career.Note(Deed.Wingtime); }
            }
            if ((cardTimer -= dt) <= 0f)
            {
                cardTimer = CardSeconds;
                string card = Career.CardText();
                if (card != cardSent) { cardSent = card; me.SetCard(card); }
            }
            if ((flushTimer -= dt) <= 0f && pending.Count > 0)
            {
                flushTimer = FlushSeconds;
                foreach (var kv in pending) state.CareerDeedRpc((byte)kv.Key, kv.Value);
                pending.Clear();
            }
        }

        // ---- what the server sends

        internal static void OnSquadKill(int count, string from)
        {
            for (int i = 0; i < count; i++) Career.Note(Deed.SquadKill);
        }

        internal static void OnAssist(int count)
        {
            for (int i = 0; i < count; i++) Career.Note(Deed.Assist);
        }

        internal static void OnDeedGranted(Deed deed, int count)
        {
            if (count > 0) Career.Note(deed, count);
        }

        internal static void OnReward(long credits, int renown, int tokens, string text)
        {
            if (credits > 0) { Session.AddCredits(credits); GoF2Remake.UI.UiHooks.RefreshStationCredits?.Invoke(); }
            if (renown > 0) Career.AddRenown(renown, false);
            if (tokens > 0) Career.State.tokens += tokens;
            if (!string.IsNullOrEmpty(text))
            {
                NetChat.Notice(text);
                GameHooks.Notice?.Invoke(text);
            }
            NetProfileClient.Upload();
        }

        // ---- the server

        /// <summary>Most of one deed a 2 s batch may carry (a modified game can't hand itself the world's goals).</summary>
        static long Cap(Deed d) => d switch
        {
            Deed.Kill => 30, Deed.PirateKill => 30, Deed.Ore => 400, Deed.TradeProfit => 20000000, Deed.Mission => 3, _ => 0,
        };

        /// <summary>Server: a game's batch of deeds.</summary>
        internal static void OnDeedReport(ulong client, Deed deed, long amount)
        {
            var from = NetSquad.Find(client);
            if (from == null || amount <= 0) return;
            amount = System.Math.Min(amount, Cap(deed));
            if (amount <= 0) return;
            if (deed == Deed.Kill && from.SquadId != 0 && from.InSpace)
                foreach (var p in NetPlayer.All)
                    if (p != null && p != from && p.IsSpawned && p.SquadId == from.SquadId && p.InSpace && p.Station == from.Station)
                        NetState.Instance?.SquadKill(p.OwnerClientId, (int)amount, from.DisplayName);
            NetWorld.OnDeed(client, from, deed, amount);
        }

        /// <summary>Server: an NPC ('target', a NetProxy's network id) was destroyed by 'killer' (a client; MaxValue = an
        /// NPC's or nobody's): an assist for every other player who hit it in the last 20 s.</summary>
        internal static void GiveAssists(ulong target, ulong killer)
        {
            var state = NetState.Instance;
            if (state == null) return;
            foreach (ulong shooter in state.RecentShooters(target, 20f))
                if (shooter != killer && NetSquad.Find(shooter) != null) state.Assist(shooter);
        }

        /// <summary>Server: a reward to a player online now (credits through the profile's saved game).</summary>
        internal static void Reward(ulong client, long credits, int renown, int tokens, string text)
        {
            if (credits > 0 && NetProfiles.Enabled)
            {
                string id = NetProfiles.AccountOf(client);
                if (id != null) NetProfiles.MoveCredits(client, id, credits);
            }
            NetState.Instance?.CareerReward(client, credits, renown, tokens, text);
        }
    }
}
