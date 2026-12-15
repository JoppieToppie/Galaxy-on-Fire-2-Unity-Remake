// Valkyrie.cs
// Remake-only (a player's suggestion on Discord, 2026-11-30: "rebuild Valkyrie and use it for stuff like this, second home
// but it is used for facilities"; the user's go-ahead the same day), part of the Station facilities rule (Facilities):
//   unlock     a GoF2 campaign once the Supernova campaign is finished (Story.LastIndex, the user's call: by then the
//              Valkyrie is lost for good; its orbit at Herjaza (101) is empty from GoneFrom, OrbitLayout.IsEmptyOrbit); single player only (in a session the
//              orbit is everyone's), not in free play (the battlestation still stands there) nor a mod's campaign
//   the work   Stages stages at Kothar's yard (Yard, the deep science station next door): each its goods delivered from the
//              hold over as many trips as it takes (Deliver), then its credits paid (StartStage), then StageMinutes of
//              playing time; after the last one the battlestation stands at Herjaza again, dockable, its hangar the
//              battlestation room
//   the home   like the owned Kaamo Club (KaamoClub.HasStorage / StorageAt): the Store tab, its stored hulls parked on
//              the hangar's pads, old hulls kept when buying; one storage with the club's, open at either; the map's house
//              on Herjaza. HomeBays facilities at the Valkyrie need no slot licence, can make any kind (one product of each), wear HomeLife
//              times slower (its own crew); and from any station a crew from the Valkyrie can repair a facility for
//              CrewCost times the price (collecting still means flying there)
// The numbers: docs/notes/shop.md "Valkyrie".

using System.Collections.Generic;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Valkyrie
    {
        public const int Station = 101, SystemIndex = 23, Yard = 100, Stages = 3, GoneFrom = 0x54;
        public const float HomeLife = 2f, CrewCost = 2f;
        public const int HomeBays = 2;   // the user: "yes build the 2 spots"
        static readonly long[] StageCost = { 5000000, 10000000, 15000000 };   // 30 M, the Kaamo Club's price
        static readonly int[] StageMinutes = { 60, 90, 120 };
        static readonly int[] StageTons = { 40, 50, 60 };
        // Hull frame (Titanium, Mechanical Supplies, Hydraulics), systems (Electronics, Nanotech, Energy Cells), dock and
        // hangar (Optics, Plastics, Microchips).
        static readonly int[][] StageGoods = { new[] { 155, 125, 130 }, new[] { 118, 121, 122 }, new[] { 129, 120, 127 } };

        static float Now => Session.PlaySeconds;

        /// <summary>The project can be seen and worked on.</summary>
        public static bool Available => Facilities.Enabled && !NetSession.Active && !Session.FreePlay
                                        && string.IsNullOrEmpty(Session.ModCampaign) && Session.CampaignMission >= Story.LastIndex;

        /// <summary>Stages started (the last one may still be under construction).</summary>
        public static int Stage => System.Math.Clamp(Session.ValkyrieStage, 0, Stages);
        public static bool Building => Stage > 0 && Now < Session.ValkyrieReadyAt;
        public static bool Rebuilt => Available && Stage >= Stages && !Building;
        /// <summary>The Valkyrie's own facility: no slot, any kind, slower wear.</summary>
        public static bool IsHome(int station) => station == Station && Rebuilt;

        /// <summary>The stage the yard takes goods and credits for now (0-based); -1 while one is building or all are done.</summary>
        public static int Open => Building || Stage >= Stages ? -1 : Stage;

        public static long Cost(int stage) => StageCost[System.Math.Clamp(stage, 0, Stages - 1)];
        public static int Minutes(int stage) => StageMinutes[System.Math.Clamp(stage, 0, Stages - 1)];
        public static int MinutesLeft => Building ? (int)System.Math.Ceiling((Session.ValkyrieReadyAt - Now) / 60f) : 0;

        /// <summary>The stage's goods, the tons each needs and the tons delivered so far.</summary>
        public static (int item, int need, int delivered)[] Goods(int stage)
        {
            int s = System.Math.Clamp(stage, 0, Stages - 1);
            var l = new (int, int, int)[StageGoods[s].Length];
            for (int i = 0; i < l.Length; i++)
                l[i] = (StageGoods[s][i], StageTons[s], s == Open ? Delivered(i) : s < Stage ? StageTons[s] : 0);
            return l;
        }

        static int Delivered(int i) => Session.ValkyrieDelivered != null && i < Session.ValkyrieDelivered.Length ? Session.ValkyrieDelivered[i] : 0;

        /// <summary>Tons the hold could deliver to the open stage now.</summary>
        public static int Deliverable()
        {
            int n = 0, s = Open;
            if (s < 0) return 0;
            foreach (var (item, need, got) in Goods(s)) n += System.Math.Min(Shop.CargoOf(item), need - got);
            return n;
        }

        /// <summary>Moves what the open stage still needs from the hold to the yard; returns the tons delivered.</summary>
        public static int Deliver()
        {
            int s = Open;
            if (!Available || s < 0) return 0;
            if (Session.ValkyrieDelivered == null || Session.ValkyrieDelivered.Length != StageGoods[s].Length)
                System.Array.Resize(ref Session.ValkyrieDelivered, StageGoods[s].Length);
            int total = 0;
            var goods = Goods(s);
            for (int i = 0; i < goods.Length; i++)
            {
                int n = System.Math.Min(Shop.CargoOf(goods[i].item), goods[i].need - goods[i].delivered);
                if (n <= 0) continue;
                Shop.RemoveFromCargo(goods[i].item, n);
                Session.ValkyrieDelivered[i] += n;
                total += n;
            }
            return total;
        }

        /// <summary>What stops the open stage from starting: null when it can.</summary>
        public static string Refusal()
        {
            int s = Open;
            if (s < 0) return Building ? Localization.Extra("valkyrieBusy", "The yard is still working on the last stage.") : null;
            var missing = new System.Collections.Generic.List<string>();
            if (Session.Credits < Cost(s)) missing.Add(GameNames.Credits(Cost(s) - Session.Credits));
            foreach (var (item, need, got) in Goods(s))
                if (got < need) missing.Add($"{need - got} t {GameNames.Item(item)}");
            return missing.Count == 0 ? null
                : string.Format(Localization.Extra("facilityMissing", "You still need: {0}."), string.Join(", ", missing));
        }

        /// <summary>Pays for the open stage (its goods all delivered) and starts the work.</summary>
        public static bool StartStage()
        {
            int s = Open;
            if (!Available || s < 0 || Refusal() != null) return false;
            Session.Credits -= Cost(s);
            Session.ValkyrieStage = s + 1;
            Session.ValkyrieReadyAt = Now + Minutes(s) * 60f;
            Session.ValkyrieDelivered = new int[0];
            Modding.ModScripts.Raise("valkyrieStageStarted", s + 1);
            return true;
        }

        // ---- its VIP Card (the user: "give the vip card a facility discount at the Valkyrie, should be its own item and
        // nothing to do with kaamo"): sold in the Valkyrie's Store tab, VipDiscountPercent off building, upgrading and
        // repairing the Valkyrie's own facilities. The Kaamo Club's card is another (KaamoClub.Vip*).
        public const long VipPrice = 1000000;
        public const int VipDiscountPercent = 20;

        public static bool VipForSale => Rebuilt && !Session.ValkyrieVip;

        public static bool BuyVip()
        {
            if (!VipForSale || Session.Credits < VipPrice) return false;
            Session.Credits -= VipPrice;
            Session.ValkyrieVip = true;
            return true;
        }

        /// <summary>A facility price at 'station' with the card: VipDiscountPercent off at the Valkyrie, else as it is.</summary>
        public static long WithVip(long price, int station) =>
            IsHome(station) && Session.ValkyrieVip && price > 0 ? price - price * VipDiscountPercent / 100 : price;

        public static string StageName(int stage) => stage switch
        {
            0 => Localization.Extra("valkyrieStageHull", "Hull frame"),
            1 => Localization.Extra("valkyrieStageSystems", "Systems"),
            _ => Localization.Extra("valkyrieStageDock", "Dock and hangar"),
        };

        // ---- Corny (a player's suggestion on Discord, 2026-11-30): Cornelius Tenner, whom Alice's Void wiring left speaking
        // only Void (the Valkyrie add-on's end: Keith takes him to Deep Science, Kothar next door), sits in the rebuilt
        // Valkyrie's lounge (Herjaza's Terran bar), still in the alien font.
        public const int CornySpeaker = 56;

        /// <summary>Shop.EnterStation: Corny among the visitors at the rebuilt Valkyrie, in place of the last generic small
        /// talker of a full bar (5, AgentGenerator.CreateAgents' most), else as one more.</summary>
        public static void SeatCorny(int station, List<Agent> agents)
        {
            if (agents == null || !IsHome(station) || agents.Exists(a => a.corny)) return;
            var corny = new Agent
            {
                name = StoryTable.SpeakerName(CornySpeaker), race = 0, male = true, station = station, corny = true,
                offer = AgentOffer.SmallTalk, portrait = (int[])StoryTable.Portrait(CornySpeaker)?.Clone() ?? new int[5],
            };
            int i = agents.FindLastIndex(a => !a.IsStory && a.offer == AgentOffer.SmallTalk);
            if (agents.Count >= 5 && i >= 0) agents[i] = corny;
            else agents.Add(corny);
        }

        /// <summary>A line of Void like the add-on's (step 81's "ZTDON OBZFD JMNG XWXFR!"): 2-4 words of 3-6 capitals.</summary>
        public static string VoidLine(System.Random rng)
        {
            var words = new string[rng.Next(2, 5)];
            for (int w = 0; w < words.Length; w++)
            {
                var c = new char[rng.Next(3, 7)];
                for (int k = 0; k < c.Length; k++) c[k] = (char)('A' + rng.Next(26));
                words[w] = new string(c);
            }
            return string.Join(" ", words) + (rng.Next(3) == 0 ? "." : "!");
        }
    }
}
