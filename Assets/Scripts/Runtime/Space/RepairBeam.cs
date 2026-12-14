// RepairBeam.cs
// The automatic repair and transfusion beams (Reference/research/combat_equipment.md 3.4): RepairBeam(item, sort)
// 0xb3fb8 / update 0xb41c4 / render 0xb49dc, one per mounted sort (both can coexist). No button, no HUD element.
//   repair (sort 37: 207 Nirai SPP-C1, 208 SPP-M50)       heals damaged friendly NPCs (hull only): dt * 0.03 * attr54 / 100
//   transfusion (sort 41: 222 Crimson Drain, 223 Pandora Leech)  drains hostile ships dt * 0.01 * attr54 / 100 (whole points
//                     through Player::damage, so kill credit like a gun) and gives the player's shield the same (only
//                     while it isn't full and a shield is mounted)
// Every 2500 ms the attr 55 slots are refilled from the ships within attr 53 units, keeping the most damaged ones (the
// transfusion skips cloaked ones). Beam meshes 19092 / 19093 from the player to each target, scaled to the distance;
// loop sounds 2271 / 2272 / 2267 / 2268 while any slot is filled.
// Remake, multiplayer: the other games' ships here (Target.NetShips) are picked too, after this game's: a hostile one is
// drained through its owner (Target.RemoteDamage, this player's hit), a friendly one (a squadmate, a friendly NPC another
// player's game runs) healed through its owner (Target.RemoteHeal), whole points batched every 250 ms.
// Remake (Data.Crew, the user's request 2026-11-30 "as if the player is using them"): a crew pilot's mounted beams on their
// ship (AttachCrew), by the same rules from it: the repair beam also takes the player and the other crew ships (never its
// own), the transfusion fills their shield and its kills are theirs; the loop is heard from the ship (Sfx's distance rule).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public class RepairBeam : MonoBehaviour
    {
        const float M = 0.05f, RetargetMs = 2500f;

        /// <summary>Multiplayer: how often the hull points owed to another game's ship are sent (whole points, batched).</summary>
        const float RemoteSendMs = 250f;

        bool transfusion;
        float rangeUnits, rate;
        Target[] slots;
        NpcShip[] ships;   // the slot's ship when this game runs it, null for another game's (Target.NetShips)
        Transform[] beams;
        float[] acc, sendMs;
        readonly System.Collections.Generic.Dictionary<Target, float> fractions = new System.Collections.Generic.Dictionary<Target, float>();
        float retargetMs;
        Target player;      // the beam's owner: the player's ship, or the crew ship carrying it
        Hitpoints playerHp; // the owner's pools (the transfusion fills its shield)
        NpcShip crew;       // remake (Data.Crew): the crew ship carrying it, null = the player's
        Traffic traffic;
        AudioSource loop;

        /// <summary>PlayerEgo::setShip: a beam object per mounted sort 37 / 41.</summary>
        public static void AttachAll(GameObject player, Database db, Target target, Traffic traffic)
        {
            foreach (int sort in new[] { 37, 41 })
            {
                var item = Shop.FirstMounted(db, sort);
                if (item == null) continue;
                var b = player.AddComponent<RepairBeam>();
                b.Setup(item, sort == 41, target, traffic);
            }
        }

        /// <summary>Remake (Data.Crew, NpcShip.MakeCrew): a crew pilot's mounted repair / transfusion beam on their ship.</summary>
        public static void AttachCrew(NpcShip ship, Database db, CrewMember m, Traffic traffic)
        {
            foreach (int sort in new[] { 37, 41 })
            {
                var item = Crew.Mounted(db, m, sort);
                if (item == null) continue;
                var b = ship.gameObject.AddComponent<RepairBeam>();
                b.crew = ship;
                b.Setup(item, sort == 41, ship.Target, traffic);
            }
        }

        void Setup(ItemData item, bool drain, Target target, Traffic level)
        {
            transfusion = drain;
            rangeUnits = item.Attr(53, 15000);
            rate = item.Attr(54, 60) / 100f;
            int n = Mathf.Max(1, item.Attr(55, 1));
            slots = new Target[n];
            ships = new NpcShip[n];
            beams = new Transform[n];
            acc = new float[n];
            sendMs = new float[n];
            player = target;
            playerHp = target.hitpoints;
            traffic = level;
            var assets = CombatAssets.Load();
            var prefab = assets == null ? null : drain ? assets.transfusionBeam : assets.repairBeam;
            if (prefab != null)
                for (int i = 0; i < n; i++)
                {
                    var go = Instantiate(prefab);
                    go.name = drain ? "Transfusion beam" : "Repair beam";
                    GunRig.StripForFx(go);
                    go.SetActive(false);
                    beams[i] = go.transform;
                }
            AudioClip clip = null;
            if (assets != null)
                clip = item.index switch { 207 => assets.repairLoop1, 208 => assets.repairLoop2, 222 => assets.drainLoop1, _ => assets.drainLoop2 };
            if (clip != null)
            {
                loop = gameObject.AddComponent<AudioSource>();
                loop.clip = GoF2Remake.Modding.ModSounds.Get(clip);
                loop.loop = true;
                loop.playOnAwake = false;
                loop.spatialBlend = 0f;
            }
        }

        void OnDestroy()
        {
            if (beams != null) foreach (var b in beams) if (b != null) Destroy(b.gameObject);
        }

        /// <summary>The owner may use it now: alive, and a crew pilot flying with their equipment on (NpcShip.CrewGearOn).</summary>
        bool Working => player.Alive && (crew == null || crew.CrewGearOn);

        /// <summary>The local player's ship in a slot (a crew beam's): healed here, not through the network.</summary>
        static bool Local(Target t, NpcShip s) => s == null && t != null && t.isPlayer;

        static bool Drainable(Target t, NpcShip s) => t != null && t.Alive && !t.cloaked && !t.invulnerable &&
            !t.phased && !t.playerProof && !t.untargetable && t.hostileToPlayer && (s == null || !s.RadarHidden && s.Hp.vulnerable);

        bool Candidate(NpcShip s)
        {
            if (s == null || s == crew || s.Gone || s.Current != NpcShip.State.Fly || s.Asleep || !s.Target.Alive) return false;
            if ((s.transform.position - transform.position).magnitude / M >= rangeUnits) return false;
            if (transfusion)
                return Drainable(s.Target, s) && playerHp != null && playerHp.maxShield > 0
                       && playerHp.shield < playerHp.maxShield;
            return s.Target.friendToPlayer && s.Hp.hull < s.Hp.maxHull;
        }

        /// <summary>Remake, multiplayer: another game's ship here (Target.NetShips: the other players, the NPCs another
        /// player's game runs). The transfusion drains a hostile one through its owner (Target.RemoteDamage, as this player's
        /// hit: where players may fight, a player too); the repair beam heals a friendly one (a squadmate, a friendly NPC)
        /// through its owner (Target.RemoteHeal). Before, both only saw this game's own ships, so in an orbit another player
        /// runs they did nothing.</summary>
        bool RemoteCandidate(Target t)
        {
            if (t == null || !t.isActiveAndEnabled || t.isPlayer || !t.Alive || t.untargetable) return false;
            if ((t.transform.position - transform.position).magnitude / M >= rangeUnits) return false;
            if (transfusion)
                return Drainable(t, null) && t.RemoteDamage != null && playerHp != null
                       && playerHp.maxShield > 0 && playerHp.shield < playerHp.maxShield;
            return t.friendToPlayer && t.RemoteHeal != null && t.hp < t.maxHp;
        }

        /// <summary>The hull points the pick compares: this game's ship's own, another game's from its fraction and real
        /// maximum (Target.netMaxHull).</summary>
        static float Hull(Target t, NpcShip s) =>
            s != null ? s.Hp.hull : t.maxHp > 0f ? t.hp / t.maxHp * (t.netMaxHull > 0f ? t.netMaxHull : t.maxHp) : t.hp;

        /// <summary>The slot rule: a free slot, else replace the healthiest ship that is healthier than this one.</summary>
        void Offer(Target t, NpcShip s)
        {
            float hull = Hull(t, s);
            int free = System.Array.IndexOf(slots, null);
            if (free >= 0) { slots[free] = t; ships[free] = s; return; }
            int worst = -1;
            for (int i = 0; i < slots.Length; i++)
                if (Hull(slots[i], ships[i]) > hull && (worst < 0 || Hull(slots[i], ships[i]) > Hull(slots[worst], ships[worst]))) worst = i;
            if (worst >= 0) { ReleaseSlot(worst); slots[worst] = t; ships[worst] = s; }
        }

        void ReleaseSlot(int i)
        {
            var t = slots[i];
            if (t != null && t.Alive && ships[i] == null && !Local(t, null) && (!transfusion || Drainable(t, null))) Send(i, true);
            slots[i] = null;
            ships[i] = null;
            acc[i] = sendMs[i] = 0f;
        }

        void Retarget()
        {
            fractions.Clear();
            for (int i = 0; i < slots.Length; i++)
            {
                var old = slots[i];
                float fraction = acc[i] - Mathf.Floor(acc[i]);
                ReleaseSlot(i);
                if (old != null) fractions[old] = fraction;
            }
            if (traffic == null || !Working) return;
            // a crew pilot's repair beam: the player's ship is a friendly ship to mend too
            var p = traffic.Player;
            if (crew != null && !transfusion && p != null && p.Alive && p.hitpoints != null && p.hitpoints.hull < p.hitpoints.maxHull
                && (p.transform.position - transform.position).magnitude / M < rangeUnits) Offer(p, null);
            foreach (var s in traffic.Ships) if (Candidate(s)) Offer(s.Target, s);
            foreach (var t in Target.NetShips) if (RemoteCandidate(t)) Offer(t, null);   // empty in single player
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && fractions.TryGetValue(slots[i], out float remainder)) acc[i] = remainder;
        }

        /// <summary>Another game's ship: the whole points gathered go to its owner, batched every RemoteSendMs ('now': at
        /// once).</summary>
        void Send(int i, bool now)
        {
            var t = slots[i];
            if (t == null || acc[i] < 1f || (!now && sendMs[i] > 0f)) return;
            int whole = (int)acc[i];
            acc[i] -= whole;
            sendMs[i] = RemoteSendMs;
            if (!t.Alive) return;
            if (transfusion) t.Damage(whole, crew != null);   // Target.RemoteDamage: the owner takes it as this player's (crew's) hit
            else t.RemoteHeal?.Invoke(whole);
        }

        void Update()
        {
            float dtMs = Time.deltaTime * 1000f * (crew == null ? TimeExtender.PlayerFactor : 1f);
            if (dtMs <= 0f) return;
            retargetMs -= dtMs;
            if (retargetMs < 0f) { retargetMs = RetargetMs; Retarget(); }
            bool any = false;
            for (int i = 0; i < slots.Length; i++)
            {
                var t = slots[i];
                var s = ships[i];
                if (t == null || !Working || !t.Alive || transfusion && !Drainable(t, s) || (s != null ? s.Gone || s.Current != NpcShip.State.Fly : !t.isActiveAndEnabled))
                {
                    ReleaseSlot(i);
                    t = null; s = null;
                }
                var beam = beams[i];
                if (t == null) { if (beam != null && beam.gameObject.activeSelf) beam.gameObject.SetActive(false); continue; }
                any = true;
                float amount = dtMs * (transfusion ? 0.01f : 0.03f) * rate;
                bool local = Local(t, s);
                if (s == null && !local) sendMs[i] -= dtMs;
                if (transfusion)
                {
                    // RepairBeam::update 0xb41c4: it drains and refills only while the shield isn't full (getShieldDamageRate
                    // < 100); with a full shield the beam stays drawn on its target until the next pick but does nothing (it
                    // kept draining the target's hull).
                    if (playerHp != null && playerHp.shield < playerHp.maxShield)
                    {
                        acc[i] += amount;
                        float drained = 0f;
                        if (s == null)
                        {
                            // The remote damage callback has no acknowledgement of applied points.
                            Send(i, false);
                            drained = amount;
                        }
                        else while (acc[i] >= 1f && s.Target.Alive)
                        {
                            acc[i] -= 1f;
                            float before = s.Hp.Combined;
                            s.Target.Damage(1f, crew != null);
                            drained += Mathf.Clamp(before - Mathf.Max(0f, s.Hp.Combined), 0f, 1f);
                            if (crew != null && !s.Target.Alive) crew.CrewBeamKill();   // their kill, as a gun's
                        }
                        playerHp.shield = Mathf.Min(playerHp.maxShield, playerHp.shield + drained);
                    }
                }
                else
                {
                    acc[i] += amount;   // Player::heal: a fractional accumulator, hull only
                    var hp = s != null ? s.Hp : local ? t.hitpoints : null;
                    if (hp == null) Send(i, false);
                    else
                    {
                        int whole = (int)acc[i];
                        if (whole > 0) { acc[i] -= whole; hp.hull = Mathf.Min(hp.maxHull, hp.hull + whole); t.hp = hp.hull; }
                    }
                }
                if (beam == null || slots[i] == null) continue;
                if (!beam.gameObject.activeSelf) beam.gameObject.SetActive(true);
                var d = t.transform.position - transform.position;
                if (d.sqrMagnitude < 1e-6f) continue;
                beam.SetPositionAndRotation(transform.position, Quaternion.LookRotation(d, transform.up));
                beam.localScale = new Vector3(1f, 1f, d.magnitude / M);
            }
            if (loop == null) return;
            if (any && crew != null) Sfx.Place(loop, transform.position, 0.7f);   // a crew ship's: heard from where it flies
            if (any && !loop.isPlaying) { if (crew == null) loop.volume = 0.7f * Settings.SfxVolume; loop.Play(); }
            else if (!any && loop.isPlaying) loop.Stop();
        }
    }
}
