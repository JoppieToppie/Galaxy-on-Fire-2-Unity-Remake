// NpcShipCrewOrders.cs
// NpcShip: a crew pilot's further orders (remake, SavedGameRules.Crew, Data.Crew; the user's request 2026-11-29 "add all"):
// cover (the locked friend, another crew ship say, else the player), guard (the locked object, else the spot), fall back
// (out of the fight, mending to full), salvage a derelict (Settings.DerelictWrecks), haul (their hold sold at the orbit's
// station, then back to the order before), the hold-fire toggle, their own equipment (repair beam, shield injector,
// emergency system), and what they are doing (CrewStatus: the flight menu and the lock plate). Part of the partial NpcShip;
// its fields are in NpcShip.cs.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class NpcShip
    {
        const float CoverM = 1500f;      // a ship this near the covered one is a threat to it (m)
        const float GuardM = 2500f;      // a hostile ship this near the guarded spot is engaged (m)
        const float GuardHoldM = 400f;   // they wait this far off the guarded spot (m)
        const float HaulDockM = 1500f;   // they "dock" this near the station's centre (m)

        /// <summary>An order's friend from the lock (cover, guard): a living, non-hostile ship or object that isn't this ship;
        /// null = the player (cover) or the spot (guard).</summary>
        Target OrderFriend(Target locked, bool anyObject) =>
            locked != null && locked.Alive && !locked.hostileToPlayer && !locked.isPlayer && locked != Target
            && (anyObject || !locked.isAsteroid) ? locked : null;

        /// <summary>WingmanCommand's crew orders: the lock picks the rock, the friend or the wreck where one fits.</summary>
        void StartCrewOrder(int command, Target locked)
        {
            crewRock = null; crewCrate = null; crewWreck = null; crewCover = null; crewGuardPos = null;
            crewDug = 0; crewTaskMs = 0f; crewResume = 0;
            if (crewHaul == 1) crewHaul = 0;   // flying in: called back
            if (command == Crew.OrderMine && locked != null && locked.isAsteroid && locked.Alive && locked.oreItem >= 0) crewRock = locked;
            if (command == Crew.OrderCover || command == Crew.OrderFallBack) crewCover = OrderFriend(locked, false);
            if (command == Crew.OrderGuard)
            {
                crewCover = OrderFriend(locked, true);
                if (crewCover == null && traffic.Player != null) crewGuardPos = traffic.Player.transform.position;
            }
            if (command == Crew.OrderSalvage && locked != null && locked.GetComponent<NpcShip>() is NpcShip w && Derelict(w)) crewWreck = w;
            if (command == Crew.OrderHaul) { crewHaul = 1; crewHaulMs = 0f; }
        }

        /// <summary>UpdateWingman's crew branch (after the job's own flying): cover, guard, fall back, hold fire. True when it
        /// chose where to fly (and what to attack).</summary>
        bool UpdateCrewOrders(Transform player)
        {
            if (crewMember == null) return false;
            bool hold = crewMember.holdFire || crewAway;
            if (crewHaul > 0) { target = null; attacking = false; targetPos = crewTaskPos ?? transform.position; followingWaypoint = true; return true; }
            if (wingCommand == Crew.OrderFallBack)
            {
                target = null; attacking = false;
                var lead = crewCover != null && crewCover.Alive ? crewCover.transform : player;
                if (lead != null) FormUpOn(lead, 2.5f);
                return lead != null;
            }
            if (wingCommand == Crew.OrderCover)
            {
                if (crewCover != null && !crewCover.Alive) { EndTask(Localization.Extra("crewCoverGone", "{0} has no one left to cover: they form up.")); return false; }
                var who = crewCover != null ? crewCover : traffic.Player;
                if (who == null) return false;
                if (!hold && Threat(who.transform.position, CoverM, who) is Target t) { target = t; attacking = true; targetPos = t.transform.position; return true; }
                target = null; attacking = false;
                FormUpOn(who.transform, 1f);
                return true;
            }
            if (wingCommand == Crew.OrderGuard)
            {
                if (crewCover != null && !crewCover.Alive) { EndTask(Localization.Extra("crewGuardGone", "Nothing left to guard: {0} forms up.")); return false; }
                Vector3 at = crewCover != null ? crewCover.transform.position : crewGuardPos ?? transform.position;
                if (!hold && Threat(at, GuardM, crewCover) is Target t) { target = t; attacking = true; targetPos = t.transform.position; return true; }
                target = null; attacking = false;
                var off = transform.position - at;
                float d = off.magnitude, hold2 = GuardHoldM;
                targetPos = at + (d > 1f ? off / d : transform.forward) * hold2;
                crewPace = Mathf.Clamp((d - hold2) / hold2, 0f, 1f);   // waiting there, nearly still
                followingWaypoint = true;
                return true;
            }
            if (!hold) return false;
            target = null; attacking = false;   // hold fire: in formation whatever the order
            if (player != null) FormUpOn(player, 1f);
            return player != null;
        }

        /// <summary>The nearest hostile ship going for 'who' (its target), else the nearest within 'range' of 'at'.</summary>
        Target Threat(Vector3 at, float range, Target who)
        {
            Target best = null;
            float bestD = range * range;
            bool bestOnWho = false;
            foreach (var s in traffic.Ships)
            {
                if (s == this || s.Gone || s.IsWingman || s.Current != State.Fly || s.Hidden || !s.Target.Alive || !s.Target.hostileToPlayer) continue;
                bool onWho = who != null && s.target == who;
                float d = (s.transform.position - at).sqrMagnitude;
                if (!onWho && d >= range * range) continue;
                if (onWho && !bestOnWho || onWho == bestOnWho && d < bestD) { best = s.Target; bestD = d; bestOnWho = onWho; }
            }
            return best;
        }

        // ---- salvage, haul ---------------------------------------------------------------------------------------------

        static bool Derelict(NpcShip s) => s != null && !s.Gone && s.Spec.derelict && s.DockingType != 0;

        /// <summary>A derelict anywhere in the orbit (the locked one first): at it for Crew.SalvageMs, then its hold
        /// (WreckField.DerelictLoot, no blueprint: that is the hacking game's) goes into theirs, what has no room in a crate.</summary>
        void Salvage(float dtMs)
        {
            if (!Derelict(crewWreck))
            {
                crewWreck = null;
                crewTaskMs = 0f;
                float best = float.MaxValue;
                foreach (var s in traffic.Ships)
                {
                    if (!Derelict(s) || traffic.LivingWingmen.Exists(w => w != this && w.crewWreck == s)) continue;
                    float d = (s.transform.position - transform.position).sqrMagnitude;
                    if (d < best) { best = d; crewWreck = s; }
                }
                if (crewWreck == null) { EndTask(Localization.Extra("crewNoWrecks", "No wreck to salvage: {0} forms up.")); return; }
            }
            var at = crewWreck.transform.position;
            crewTaskPos = at;
            float reach = Mathf.Max(100f, crewWreck.Spec.hitRadius * M) + 150f;
            float dist = (at - transform.position).magnitude;
            if (dist < reach * 2f) crewPace = Mathf.Clamp((dist - reach) / reach, 0.15f, 1f);
            if (dist > reach) return;
            crewPace = 0f;
            crewTaskMs += dtMs;
            if (crewTaskMs < Crew.SalvageMs(crewMember)) return;
            var wreck = crewWreck;
            crewWreck = null;
            wreck.DockingType = 0;
            var rest = new List<ItemStack>();
            foreach (var s in WreckField.DerelictLoot(db))
            {
                int took = Crew.AddToHold(db, crewMember, s.item, s.amount);
                if (took > 0) traffic.Warn(string.Format(Localization.Extra("crewMined", "{0}: {1} t {2}"), crewMember.name, took, GameNames.Item(s.item)));
                if (took < s.amount) rest.Add(new ItemStack(s.item, s.amount - took));
            }
            if (rest.Count > 0) Crate.Spawn(at + wreck.transform.up * 300f * M, rest, wreck.Spec.race, Crate.LookJunk);
            if (Crew.AddXp(crewMember, 1f)) CrewLevelUp();
            EndTask(Localization.Extra("crewSalvaged", "{0} has salvaged the wreck."));
        }

        /// <summary>Their hold full while mining: off to the station to sell, then back to mining (the user's wish: a small
        /// mining operation); 'why' with "{0}" for the name.</summary>
        bool HaulAndResume(string why)
        {
            if (!traffic.HasStation) return false;
            int resume = wingCommand;
            StartCrewOrder(Crew.OrderHaul, null);
            wingCommand = Crew.OrderHaul;
            crewResume = resume;
            traffic.Warn(string.Format(why, crewMember.name));
            return true;
        }

        /// <summary>Haul: to the station; there "docked" (hidden, out of harm) for Crew.HaulDockedMs while their hold is sold
        /// (Crew.SellHold: the player's credits); then back out to the order before, else in formation.</summary>
        void Haul(float dtMs)
        {
            var station = traffic.StationPosition;
            if (crewHaul == 1)
            {
                crewTaskPos = station;
                float d = (station - transform.position).magnitude;
                if (d < HaulDockM * 2f) crewPace = Mathf.Clamp((d - HaulDockM) / HaulDockM, 0.2f, 1f);
                if (d > HaulDockM) return;
                crewHaul = 2;
                crewHaulMs = 0f;
                SetVisible(false);
                Target.invulnerable = Target.untargetable = true;
                var (units, credits, stored) = Crew.SellHold(db, crewMember, traffic.StationIndex);
                traffic.Warn(units <= 0 ? string.Format(Localization.Extra("crewHaulNothing", "{0} docked: nothing to sell."), crewMember.name)
                    : stored ? string.Format(traffic.StationIndex == Data.Valkyrie.Station ? Localization.Extra("crewHaulStoredValkyrie", "{0} stored {1} t on the Valkyrie.")
                        : Localization.Extra("crewHaulStored", "{0} stored {1} t at the Kaamo Club."), crewMember.name, units)
                    : string.Format(Localization.Extra("crewHaulSold", "{0} sold {1} t: +{2}"), crewMember.name, units, GameNames.Credits(credits)));
                return;
            }
            crewTaskPos = transform.position;
            crewPace = 0f;
            crewHaulMs += dtMs;
            if (crewHaulMs < Crew.HaulDockedMs) return;
            crewHaul = 0;
            SetVisible(true);
            Target.invulnerable = Target.untargetable = false;
            int back = crewResume;
            crewResume = 0;
            wingCommand = back != 0 ? back : Crew.OrderFormUp;
            traffic.Warn(string.Format(Localization.Extra("crewHaulBack", "{0} is back out of the station."), crewMember.name));
        }

        // ---- their equipment -------------------------------------------------------------------------------------------

        /// <summary>A frame of their own equipment, unless the menu holds it (CrewMember.holdGear): a repair beam (kind 37)
        /// mends the player's hull, else the most damaged crew ship within its reach (attr 53), at its rate (the original's
        /// dt * 0.03 * attr54 / 100); a shield injector (43) refills an empty shield for 30 t Blue Plasma (202) from their
        /// hold at 0.15 a ms. The emergency system (27) is CrewEmergency.</summary>
        void UpdateCrewGear(float dtMs)
        {
            var m = crewMember;
            if (m == null || m.holdGear) { crewInjecting = false; return; }
            crewRepairSaidMs -= dtMs;
            if (Crew.Mounted(db, m, 37) is ItemData beam)
            {
                float reach = beam.Attr(53, 15000) * M, rate = beam.Attr(54, 60) / 100f;
                Hitpoints mend = null;
                string whom = null;
                var p = traffic.Player;
                if (p != null && p.Alive && p.hitpoints != null && p.hitpoints.hull < p.hitpoints.maxHull
                    && (p.transform.position - transform.position).magnitude < reach) { mend = p.hitpoints; whom = Localization.Extra("crewYou", "you"); }
                else
                    foreach (var w in traffic.LivingWingmen)
                        if (w != this && w.crewMember != null && w.Hp.hull < w.Hp.maxHull && (w.transform.position - transform.position).magnitude < reach
                            && (mend == null || w.Hp.hull / (float)w.Hp.maxHull < mend.hull / (float)mend.maxHull)) { mend = w.Hp; whom = w.crewMember.name; }
                if (mend != null)
                {
                    crewRepairAcc += dtMs * 0.03f * rate;
                    int add = (int)crewRepairAcc;
                    crewRepairAcc -= add;
                    mend.hull = Mathf.Min(mend.maxHull, mend.hull + add);
                    if (mend == p?.hitpoints) p.hp = mend.hull;
                    if (crewRepairSaidMs <= 0f)
                    {
                        crewRepairSaidMs = 30000f;
                        traffic.Warn(string.Format(Localization.Extra("crewRepairing", "{0} is repairing {1}."), m.name, whom));
                    }
                }
            }
            if (Hp.maxShield <= 0 || !(Crew.Mounted(db, m, 43) is ItemData injector)) return;
            if (!crewInjecting)
            {
                int cost = injector.Attr(59, 30);
                if (Hp.shield >= 1f || Crew.HoldCount(m, 202) < cost) return;
                Crew.TakeFromHold(m, 202, cost);
                crewInjecting = true;
                traffic.Warn(string.Format(Localization.Extra("crewInjector", "{0}: shield injector, -{1} t {2}"), m.name, cost, GameNames.Item(202)));
            }
            if (Hp.shield < Hp.maxShield) { Hp.shield = Mathf.Min(Hp.maxShield, Hp.shield + Mathf.Max(dtMs * 0.15f, 1f)); return; }
            crewInjecting = false;
        }

        /// <summary>Target.SaveFromDeath for a crew ship with an emergency system (kind 27): the hull at 1 and 10 s (attr 41)
        /// out of harm, the system used up (taken off their ship), as the player's.</summary>
        bool CrewEmergency()
        {
            var m = crewMember;
            if (m == null || m.holdGear || !(Crew.Mounted(db, m, 27) is ItemData sys)) return false;
            m.equipment.RemoveAll(e => e.item == sys.index);
            Hp.hull = 1;
            Target.hp = 1;
            Hp.vulnerable = false;
            crewSavedMs = sys.Attr(41, 10000);
            traffic.Warn(string.Format(Localization.Extra("crewEmergency", "{0}'s emergency system saved them."), m.name));
            return true;
        }

        // ---- what they are doing ---------------------------------------------------------------------------------------

        /// <summary>The pilot's doing in a few words (the flight menu's pilot rows, the lock plate): the order, the job's
        /// progress, the hold-fire toggle.</summary>
        public string CrewStatus()
        {
            if (crewMember == null) return null;
            string X(string key, string text) => Localization.Extra(key, text);
            string doing;
            if (crewHaul == 2) doing = X("crewDoingDocked", "Docked at the station");
            else if (crewHaul == 1) doing = X("crewDoingHaul", "Flying to the station");
            else if (crewAway) doing = X("crewDoingMend", "Breaking off to mend");
            else switch (wingCommand)
            {
                case 2: doing = X("crewDoingWaypoint", "Securing the waypoint"); break;
                case 3: doing = string.Format(X("crewDoingAttack", "Attacking {0}"), wingTarget != null ? wingTarget.displayName : "?"); break;
                case Crew.OrderFormUp: doing = X("crewDoingForm", "In formation"); break;
                case Crew.OrderMine: doing = crewRock != null && crewDug > 0 ? $"{X("crewDoingMine", "Mining")} · {crewDug} t" : X("crewDoingMine", "Mining"); break;
                case Crew.OrderCollect: doing = X("crewDoingCollect", "Collecting cargo"); break;
                case Crew.OrderCover: doing = string.Format(X("crewDoingCover", "Covering {0}"), crewCover != null ? crewCover.displayName : X("crewYou", "you")); break;
                case Crew.OrderGuard: doing = crewCover != null ? string.Format(X("crewDoingGuard", "Guarding {0}"), crewCover.displayName) : X("crewDoingGuardSpot", "Guarding a position"); break;
                case Crew.OrderFallBack: doing = $"{X("crewDoingFallBack", "Falling back")} · {Mathf.RoundToInt(100f * Hp.hull / Mathf.Max(1, Hp.maxHull))} %"; break;
                case Crew.OrderSalvage:
                    doing = crewWreck != null && crewTaskMs > 0f ? $"{X("crewDoingSalvage", "Salvaging")} · {Mathf.RoundToInt(100f * crewTaskMs / Crew.SalvageMs(crewMember))} %"
                                                                  : X("crewDoingSalvage", "Salvaging");
                    break;
                default: doing = X("crewDoingFree", "Fire at will"); break;
            }
            if (attacking && target != null && wingCommand != 3)
            {
                string fight = X("crewDoingFight", "fighting");
                // fire at will: the fight is all there is to say ("Fighting"); another order keeps its words
                doing = wingCommand == Crew.OrderFormUp || wingCommand > 3 ? $"{doing} · {fight}"
                      : fight.Length > 0 ? char.ToUpper(fight[0]) + fight.Substring(1) : fight;
            }
            if (crewMember.holdFire) doing = $"{doing} · {X("crewDoingHoldFire", "holding fire")}";
            return doing;
        }
    }
}
