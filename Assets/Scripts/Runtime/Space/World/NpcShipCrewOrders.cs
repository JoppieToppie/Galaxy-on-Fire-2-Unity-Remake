// NpcShipCrewOrders.cs
// NpcShip: a crew pilot's further orders (remake, SavedGameRules.Crew, Data.Crew; the user's request 2026-11-29 "add all"):
// cover (the locked friend, another crew ship say, else the player), guard (the locked object, else the spot), fall back
// (out of the fight, mending to full), salvage a derelict (Settings.DerelictWrecks), haul (their hold sold at the orbit's
// station, then back to the order before), the hold-fire toggle, their own equipment as the player's works (the beams
// through RepairBeam, shield injector, emergency system with its bubble, cloak, repair bot), and what they are doing (CrewStatus: the flight menu and the lock plate). Part of the partial NpcShip;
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
                float gap = Mathf.Abs(d - hold2);
                crewPace = gap < 20f ? 0f : Mathf.Clamp(gap / hold2, 0.15f, 1f);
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

        // ---- their equipment ------------------------------------------------------------------------------------------

        /// <summary>The equipment is on: a crew pilot flying, not docked for a haul, the menu not holding it
        /// (CrewMember.holdGear). Their RepairBeam components ask it.</summary>
        public bool CrewGearOn => crewMember != null && !crewMember.holdGear && crewHaul != 2 && Current == State.Fly;

        /// <summary>Their turrets hold fire too: the hold-fire toggle, breaking off, a haul.</summary>
        bool CrewHoldsFire => crewMember != null && (crewMember.holdFire || crewAway || crewHaul > 0);

        /// <summary>A transfusion beam's kill (RepairBeam): theirs, as a gun's.</summary>
        internal void CrewBeamKill() => CrewKill();

        /// <summary>MakeCrew: their equipment set up as the player's is at launch (PlayerEgo::setShip, PlayerCloak.Attach,
        /// PlayerHealth.Setup): the repair / transfusion beams (RepairBeam.AttachCrew), the cloak (a mounted one, else the
        /// ship's integrated one; the look is the Specters', NpcCloak) and the repair bot's rates.</summary>
        void SetupCrewGear(CrewMember m)
        {
            RepairBeam.AttachCrew(this, db, m, traffic);
            var c = Crew.Mounted(db, m, 21) ?? (db.IntegratedCloak(m.ship) >= 0 ? db.Item(db.IntegratedCloak(m.ship)) : null);
            if (c != null && model != null)
            {
                crewCloak = new Flight.Cloak(c.index, c.Attr(35, 10000), c.Attr(36, 2000), c.Attr(38, 1), Session.Difficulty, c.Attr(Flight.Cloak.CooldownAttr));
                cloak ??= new NpcCloak(model);
            }
            if (Crew.Mounted(db, m, 15) is ItemData bot) PlayerHealth.RepairRates(bot, out crewBotHullMs, out crewBotArmorMs);
        }

        /// <summary>A frame of their own equipment, as the player's works (PlayerEgo::update): the repair bot always; unless the
        /// menu holds it (CrewMember.holdGear), the shield injector (kind 43: an empty shield takes attr 59 t Blue Plasma (202)
        /// from their hold and refills at 0.15 a ms, sounds 2258 / 2257 / 2259 from the ship) and the cloak (UpdateCrewCloak).
        /// The beams are RepairBeam components; the emergency system (27) is CrewEmergency.</summary>
        void UpdateCrewGear(float dtMs)
        {
            var m = crewMember;
            if (m == null) return;
            if (crewBotHullMs > 0f && Hp.hull < Hp.maxHull) { Hp.Repair(dtMs, crewBotHullMs, crewBotArmorMs); Target.hp = Hp.hull; }
            if (crewCloak != null) UpdateCrewCloak(dtMs, m);
            crewInjectorCooldownLeftMs = PlayerHealth.TickInjectorCooldown(crewInjectorCooldownLeftMs, dtMs);
            if (m.holdGear) { EndCrewInjector(false); return; }
            if (Hp.maxShield <= 0 || !(Crew.Mounted(db, m, 43) is ItemData injector)) return;
            if (!crewInjecting)
            {
                int fuel = PlayerHealth.InjectorFuelItem(injector), cost = PlayerHealth.InjectorFuelCost(injector);
                if (crewInjectorCooldownLeftMs > 0f || Hp.shield >= 1f || Crew.HoldCount(m, fuel) < cost) return;
                if (cost > 0)
                {
                    Crew.TakeFromHold(m, fuel, cost);
                    traffic.Warn(string.Format(Localization.Extra("crewInjector", "{0}: shield injector, -{1} t {2}"), m.name, cost, GameNames.Item(fuel)));
                }
                crewInjecting = true;
                if (assets != null) Sfx.PlayAt(assets.injectorInit, transform.position);
                crewInjectorLoop = CrewLoop(crewInjectorLoop, assets != null ? assets.injectorLoop : null);
            }
            if (Hp.shield < Hp.maxShield)
            {
                Hp.shield = PlayerHealth.InjectorRefill(injector, Hp.shield, Hp.maxShield, dtMs);
                if (crewInjectorLoop != null)
                {
                    Sfx.Place(crewInjectorLoop, transform.position, 1f);
                    crewInjectorLoop.pitch = 0.8f + 0.4f * Hp.ShieldFraction;   // FMOD parameter 0 = the shield fraction
                }
                if (Hp.shield < Hp.maxShield) return;
            }
            crewInjectorCooldownLeftMs = PlayerHealth.InjectorCooldownMs(injector);
            EndCrewInjector(true);
        }

        void EndCrewInjector(bool full)
        {
            if (!crewInjecting) return;
            crewInjecting = false;
            if (crewInjectorLoop != null) crewInjectorLoop.Stop();
            if (full && assets != null) Sfx.PlayAt(assets.injectorEnd, transform.position);
        }

        /// <summary>A looping source on the ship for 'clip' (made once), started; null without the clip. Its volume and side
        /// follow the ship (Sfx.Place) while it plays.</summary>
        AudioSource CrewLoop(AudioSource src, AudioClip clip)
        {
            if (clip == null) return src;
            if (src == null)
            {
                src = gameObject.AddComponent<AudioSource>();
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
            }
            src.clip = GoF2Remake.Modding.ModSounds.Get(clip);
            Sfx.Place(src, transform.position, 1f);
            src.Play();
            return src;
        }

        /// <summary>Their cloak by the player's rules (Flight.Cloak: attr 38 Energy Cells (122) from their hold, charging attr
        /// 36 ms, cloaked attr 35 ms with its fades, the difficulty's cooldown; an EMP breaks it, BreakCloak), its look the
        /// Specters' (NpcCloak) and sound 30 from the ship. They engage it as a pilot would: breaking off, falling back or
        /// below 35 % of the hull, while a hostile ship is going for them (Threat), unless the menu holds their equipment.</summary>
        void UpdateCrewCloak(float dtMs, CrewMember m)
        {
            if (crewCloak.Update(dtMs, Cheats.NoEquipmentCooldown) == Flight.Cloak.Event.Engaged)
            {
                cloak?.Cloak(Mathf.Max(1f, crewCloak.durationMs - 2f * Flight.Cloak.FadeMs));   // NpcCloak adds the two fades
                if (assets != null) Sfx.PlayAt(assets.cloak, transform.position);
            }
            if (crewCloak.State != Flight.Cloak.Phase.Ready || m.holdGear || crewHaul > 0 || Hp.empDisabled) return;
            bool hurt = crewAway || wingCommand == Crew.OrderFallBack || Hp.hull < Hp.maxHull * 0.35f;
            if (!hurt || Threat(transform.position, 2500f, Target) == null) return;
            if (!crewCloak.TryStart(Crew.HoldCount(m, Flight.Cloak.EnergyCellItem))) return;
            Crew.TakeFromHold(m, Flight.Cloak.EnergyCellItem, crewCloak.cells);
        }

        /// <summary>Target.SaveFromDeath for a crew ship with an emergency system (kind 27): the hull at 1 and attr 41 ms (10 s)
        /// out of harm in the player's v_shield bubble (EmergencyBubble) with its loop (1115) from the ship, the system used
        /// up (taken off their ship), as the player's.</summary>
        bool CrewEmergency()
        {
            var m = crewMember;
            if (m == null || m.holdGear || crewSavedMs > 0f || !(Crew.Mounted(db, m, 27) is ItemData sys)) return false;
            m.equipment.RemoveAll(e => e.item == sys.index);
            Hp.hull = 1;
            Target.hp = 1;
            Hp.vulnerable = false;
            crewSavedMs = crewSavedLength = sys.Attr(41, 10000);
            traffic.Warn(string.Format(Localization.Extra("crewEmergency", "{0}'s emergency system saved them."), m.name));
            crewBubble?.Hide();
            crewBubble = EmergencyBubble.Show(assets, model != null ? model : transform, model != null ? model.GetComponentInChildren<Renderer>() : null);
            crewSavedLoop = CrewLoop(crewSavedLoop, assets != null ? assets.invincibility : null);
            return true;
        }

        /// <summary>The emergency system's time out of harm: the bubble grows, holds and shrinks; at its end they can be hit.</summary>
        void UpdateCrewEmergency(float dtMs)
        {
            if (crewSavedMs <= 0f) return;
            crewSavedMs -= dtMs;
            Hp.vulnerable = false;
            crewBubble?.Update(Mathf.Max(0f, crewSavedMs), crewSavedLength);
            if (crewSavedLoop != null && crewSavedLoop.isPlaying) Sfx.Place(crewSavedLoop, transform.position, 1f);
            if (crewSavedMs > 0f) return;
            Hp.vulnerable = true;
            crewBubble?.Hide();
            crewBubble = null;
            if (crewSavedLoop != null) crewSavedLoop.Stop();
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
