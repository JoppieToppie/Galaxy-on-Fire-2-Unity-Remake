// NpcShipCrew.cs
// NpcShip: a crew pilot's wingman (remake, SavedGameRules.Crew, Data.Crew): their own guns at their gunnery's share,
// breaking off to mend by their nerve, experience for their kills, their radio lines and their death (part of the partial
// NpcShip; its fields are in NpcShip.cs).

using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class NpcShip
    {
        /// <summary>The crew pilot flying it (null = a hired gun or any other ship).</summary>
        public CrewMember CrewPilot => crewMember;

        /// <summary>After MakeWingman: the crew pilot's own guns (Crew.Primary / Secondary; none mounted = unarmed but the EMP
        /// blaster), their face.</summary>
        public void MakeCrew(CrewMember m)
        {
            crewMember = m;   // (wingCrew stays: a mod crew's ship speaks its lines first, CrewLine)
            if (m.portrait != null && m.portrait.Length == 5) wingFace = m.portrait;
            crewLastHull = Hp.hull;
            Target.SaveFromDeath = CrewEmergency;   // their emergency system, if fitted (NpcShipCrewOrders)
            Target.PlateStatus = CrewStatus;        // the lock plate: what they are doing
            var equipment = new System.Collections.Generic.List<ItemData>();
            foreach (var e in db.BuiltInItems(m.ship)) equipment.Add(db.Item(e.item));
            foreach (var e in m.equipment) equipment.Add(db.Item(e.item));
            crewFlight = Database.BuildFlightStats(db.Ship(m.ship), equipment).original;
            crewTractor = Crew.Mounted(db, m, 13);
            SetupCrewGear(m);                       // their beams, cloak and repair bot, as the player's (NpcShipCrewOrders)
            if (gun == null) return;   // unarmed (a Challenge)
            var (item, damage, reload) = Crew.Primary(db, m);
            if (item < 0) { rig?.HideAll(); gun = null; return; }
            SetGun(item, damage / Mathf.Max(1f, gunBase), reload);
            if (gun != null && gun.isBeam) gun.AutoAim = () => target;
            var (second, secondDamage) = Crew.Secondary(db, m);
            // their missiles count down from the mounted launcher's rounds and reload from their hold (the user's wish)
            crewLauncher = second >= 0 ? m.equipment.Find(e => e.item == second && db.Item(e.item)?.TypeId == 1) : null;
            if (crewLauncher != null && (crewLauncher.amount > 0 || Crew.ReloadSecondary(m, crewLauncher)))
            {
                SetSecondaryGun(second, secondDamage / Mathf.Max(1f, gunBase));
                if (secondGun != null) secondGun.Fired += (g, i) => CrewMissileFired();
            }
        }

        /// <summary>A missile away: one round less; none left: reloaded from their hold, else no more missiles this flight.</summary>
        void CrewMissileFired()
        {
            var m = crewMember;
            if (m == null || crewLauncher == null) return;
            crewLauncher.amount = Mathf.Max(0, crewLauncher.amount - 1);
            if (crewLauncher.amount > 0 || Crew.ReloadSecondary(m, crewLauncher)) return;
            traffic.Warn(string.Format(Localization.Extra("crewOutOfMissiles", "{0} is out of {1}."), m.name, GameNames.Item(crewLauncher.item)));
            secondRig?.HideAll();
            secondGun = null;
            useSecond = false;
        }

        /// <summary>A frame: hits taken train piloting; below their nerve's share they break off (no fighting, Crew.RetreatShare)
        /// and the hull mends 1 % a second until 60 %.</summary>
        void UpdateCrewPilot(float dtMs)
        {
            var m = crewMember;
            if (m == null) return;
            if (Hp.hull < crewLastHull) m.pilotingUse++;
            UpdateCrewEmergency(dtMs);
            UpdateCrewGear(dtMs);
            float share = Hp.hull / (float)Mathf.Max(1, Hp.maxHull);
            float retreat = Crew.RetreatShare(m.nerve);
            if (!crewAway && retreat > 0f && share < retreat) { crewAway = true; m.nerveUse++; }
            bool fallBack = wingCommand == Crew.OrderFallBack;   // ordered out of the fight: mending to full
            if (crewAway || fallBack)
            {
                crewMend += Hp.maxHull * 0.01f * dtMs / 1000f;
                int add = (int)crewMend;
                crewMend -= add;
                Hp.hull = Mathf.Min(Hp.maxHull, Hp.hull + add);
                if (Hp.hull >= Hp.maxHull * 0.6f) crewAway = false;
                if (fallBack && Hp.hull >= Hp.maxHull) EndTask(Localization.Extra("crewPatchedUp", "{0} is patched up: they form up."));
            }
            crewLastHull = Hp.hull;
        }

        // ---- the crew's orders: mine asteroids, collect cargo ----------------------------------------------------------

        ItemData crewTractor;
        FlightTuning crewFlight;
        float crewBoostLeft, crewBoostCooldown;

        float CrewSpeed(float dtMs)
        {
            if (crewFlight == null) return 1f;
            float pace = FlightBonus.Scale(crewFlight.bonus.topSpeed);
            crewBoostCooldown = Mathf.Max(0f, crewBoostCooldown - dtMs);
            bool chase = CrewGearOn && !Hp.empDisabled && attacking && target != null
                && (target.transform.position - transform.position).sqrMagnitude > 1500f * 1500f;
            if (chase && crewBoostCooldown <= 0f && crewFlight.boostRechargeMs > 0)
            {
                crewBoostLeft = crewFlight.boostDurationMs;
                crewBoostCooldown = crewBoostLeft + crewFlight.boostRechargeMs;
            }
            if (crewBoostLeft <= 0f) return pace;
            crewBoostLeft -= dtMs;
            return chase && !boosting ? pace * FlightBonus.Scale(crewFlight.boostSpeed) : pace;
        }

        const float TaskRangeM = 2500f;          // the rocks and crates within this of the player (m)
        const float EnemyNearM = 1500f;          // an enemy this near (m, the warn line's TailM): fight first, then back to work

        /// <summary>A frame of the job (Crew.OrderMine / OrderCollect): an enemy near = no job (the wingman fights as ordered
        /// before); else to the nearest rock or crate near the player, mining a tonne every Crew.MineTickMs at the rock until
        /// its Crew.RockTonnes (then it breaks up as a mined rock does), or taking a reached crate's loot (Crew.TakeLoot), into
        /// their own hold. Their hold full or nothing left: they form up.</summary>
        void UpdateCrewTask(float dtMs)
        {
            crewTaskPos = null;
            crewPace = 1f;
            if (crewMember == null) return;
            if (crewHaul > 0) { Haul(dtMs); return; }
            if (wingCommand != Crew.OrderMine && wingCommand != Crew.OrderCollect && wingCommand != Crew.OrderSalvage) return;
            var player = traffic.Player;
            if (player == null || !player.Alive) return;
            foreach (var s in traffic.Ships)
                if (s != this && !s.Gone && !s.IsWingman && s.Current == State.Fly && s.Target.Alive && s.Target.hostileToPlayer
                    && (s.transform.position - transform.position).sqrMagnitude < EnemyNearM * EnemyNearM) return;
            if (Crew.HoldFree(db, crewMember) <= 0)
            {
                // mining: off to sell it and back (Haul); the rest: they form up
                if (wingCommand == Crew.OrderMine && HaulAndResume(Localization.Extra("crewHaulFull", "{0}'s hold is full: off to sell at the station."))) return;
                EndTask(Localization.Extra("crewHoldsFull", "{0}'s hold is full: they form up."));
                return;
            }
            if (wingCommand == Crew.OrderMine) Mine(dtMs, player.transform.position);
            else if (wingCommand == Crew.OrderCollect) Collect(dtMs, player.transform.position);
            else Salvage(dtMs);
        }

        void Mine(float dtMs, Vector3 playerPos)
        {
            if (crewRock == null || !crewRock.Alive || !crewRock.gameObject.activeInHierarchy)
            {
                crewRock = null;
                crewDug = 0;
                const float miningRange = 10000f;
                float best = miningRange * miningRange;
                foreach (var t in Target.All)
                {
                    if (t == null || !t.isAsteroid || !t.Alive || t.oreItem < 0 || !t.gameObject.activeInHierarchy) continue;
                    if (traffic.LivingWingmen.Exists(w => w != this && w.crewRock == t)) continue;   // one pilot a rock
                    float d = (t.transform.position - playerPos).sqrMagnitude;
                    if (d < best) { best = d; crewRock = t; }
                }
                if (crewRock == null) { EndTask(Localization.Extra("crewNoRocks", "No asteroids near: {0} forms up.")); return; }
            }
            var rock = crewRock.transform.position;
            crewTaskPos = rock;
            float reach = Mathf.Max(1f, crewRock.scale) * 2500f * M + 60f;
            float dist = (rock - transform.position).magnitude;
            if (dist < reach * 2f) crewPace = Mathf.Clamp((dist - reach) / reach, 0.15f, 1f);   // slowing in, then holding still at the rock
            if (dist > reach) return;
            crewPace = 0f;
            crewTaskMs += dtMs;
            float tick = Crew.MineTickMs(Crew.Drill(db, crewMember));
            if (crewTaskMs < tick) return;
            crewTaskMs -= tick;
            if (Crew.AddToHold(db, crewMember, crewRock.oreItem, 1) <= 0) return;   // (full: the next frame forms up)
            crewDug++;
            if (crewDug < Crew.RockTonnes(crewRock.quality, Crew.Drill(db, crewMember))) return;
            traffic.Warn(string.Format(Localization.Extra("crewMined", "{0}: {1} t {2}"), crewMember.name, crewDug, GameNames.Item(crewRock.oreItem)));
            crewRock.Explode();   // as a mined rock: no crate
            if (Crew.AddXp(crewMember, 1f)) CrewLevelUp();
            crewRock = null;
            crewDug = 0;
        }

        void Collect(float dtMs, Vector3 playerPos)
        {
            if (crewCrate == null || !crewCrate.HasLoot || crewCrate.pulled || crewCrate.claimedByOther)
            {
                crewCrate = null;
                float best = TaskRangeM * TaskRangeM;
                foreach (var c in Crate.All)
                {
                    if (c == null || c.Stolen || c.remote || c.claimedByOther || c.pulled || c.missionCrate || !c.HasLoot) continue;
                    if (traffic.LivingWingmen.Exists(w => w != this && w.crewCrate == c)) continue;
                    float d = (c.transform.position - playerPos).sqrMagnitude;
                    if (d < best) { best = d; crewCrate = c; }
                }
                if (crewCrate == null) { EndTask(Localization.Extra("crewNoCrates", "No cargo left to collect: {0} forms up.")); return; }
            }
            crewTaskPos = crewCrate.transform.position;
            float to = (crewCrate.transform.position - transform.position).magnitude;
            if (to < 400f) crewPace = Mathf.Clamp(to / 400f, 0.25f, 1f);   // slowing in so it isn't overshot
            if (to > 90f)
            {
                if (CrewGearOn && !Hp.empDisabled && crewTractor != null && to <= CombatRadar.TractorReachUnits(crewTractor) * M)
                    crewCrate.transform.position = Vector3.MoveTowards(crewCrate.transform.position, transform.position,
                        CombatRadar.TractorPullSpeed(crewTractor) * dtMs / 1000f);
                return;
            }
            var c2 = crewCrate;
            crewCrate = null;
            foreach (var (item, units) in Crew.TakeLoot(db, crewMember, c2.loot, c2.jettisoned, c2.race))
                traffic.Warn(string.Format(Localization.Extra("crewMined", "{0}: {1} t {2}"), crewMember.name, units, GameNames.Item(item)));
            if (!c2.HasLoot) Destroy(c2.gameObject);
            Crew.AddXp(crewMember, 0.25f);
        }

        /// <summary>The job is over: they form up, the HUD says why ('why' with "{0}" for the name).</summary>
        void EndTask(string why)
        {
            crewRock = null;
            crewCrate = null;
            crewTaskPos = null;
            wingCommand = Crew.OrderFormUp;
            traffic.Warn(string.Format(why, crewMember.name));
        }

        /// <summary>One of the pilot's lines now and then (Crew.Chance, Traffic.CrewSay's quiet time); 'arg' fills "{0}".</summary>
        void CrewSays(string kind, float? chance = null, object arg = null)
        {
            if (crewMember == null || traffic == null) return;
            string line = CrewLine(kind, arg);
            if (line != null) traffic.CrewSay(line, crewMember.name, wingFace, chance ?? Crew.Chance);
        }

        /// <summary>A line of that kind: a mod crew's for its ship (wingmen.json "radio"; "mourn" falls back to its "lost"),
        /// else the pilot's own (Crew.Line); 'arg' fills "{0}".</summary>
        string CrewLine(string kind, object arg = null)
        {
            System.Func<int, int> random = n => Random.Range(0, n);
            string line = wingCrew?.Line(kind, random) ?? (kind == Crew.Mourn ? wingCrew?.Line(WingmanCrew.Lost, random) : null)
                          ?? Crew.Line(crewMember, kind, random);
            if (line == null || arg == null) return line;
            try { return string.Format(line, arg); }
            catch (System.FormatException) { return line; }   // a mod's line with a stray brace
        }

        /// <summary>A kill of its own: experience; a new level says so, else now and then a kill line.</summary>
        void CrewKill()
        {
            if (crewMember == null) return;
            if (Crew.OnKill(crewMember)) CrewSays(Crew.LevelUp, 1f, crewMember.Level);
            else CrewSays(Crew.Kill);
        }

        /// <summary>The player's kill while it flies: half the experience.</summary>
        public void CrewAssist()
        {
            if (crewMember != null && Crew.OnAssist(crewMember)) CrewSays(Crew.LevelUp, 1f, crewMember.Level);
        }

        /// <summary>A level from flight time (Crew.Tick).</summary>
        public void CrewLevelUp() { if (crewMember != null) CrewSays(Crew.LevelUp, 1f, crewMember.Level); }

        /// <summary>Killed: gone for good (Crew.Died); a cry on the radio, then static; another crew member may mourn.</summary>
        void CrewDied()
        {
            var m = crewMember;
            if (m == null) return;
            int lost = Crew.Died(m, out var dropped);
            if (dropped.Count > 0) SetLoot(dropped);   // a crate a kind where they died (DropCrate), the rest lost
            if (lost > 0) traffic.Warn(string.Format(Localization.Extra("crewCargoLost", "Lost with {0}: {1} t of cargo."), m.name, lost));
            traffic.CrewDeath(m, CrewLine(Crew.Death), CrewLine(Crew.Static), wingFace);
            var other = traffic.LivingWingmen.Find(w => w != this && w.crewMember != null);
            other?.CrewSays(Crew.Mourn, 0.75f, m.name);
        }
    }
}
