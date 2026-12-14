// NpcShipTargeting.cs
// Part of NpcShip: relations (hostile / friend flags), sleeping and waking, and target selection: the original's
// rules, the cloak pursuit and the remake's smart targeting (NpcTargetRules). The scans' box tests run in NpcScan's Burst
// job when many ships scan (ScanHits), else here.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Visuals;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class NpcShip
    {
        /// <summary>§4.2: hostile / friend flags for the markers and the AI.</summary>
        void UpdateRelations()
        {
            int r = Race;
            bool alwaysHostile = r == Standing.Pirate || r == Standing.Void || r == Standing.Specter;
            bool hostile = alwaysHostile || Standing.IsEnemy(r);
            bool friend = !alwaysHostile && Standing.IsFriend(r);
            // PlayerFighter::update's order: always-enemy, then Loma's paid toll (pirates neither hostile nor friendly), then a
            // turned ship, and the always-friend flag last (setAlwaysEnemy doesn't clear it: a story ally stays one).
            if (alwaysEnemy) { hostile = true; friend = false; }
            if (alwaysNeutral) { hostile = false; friend = false; }
            if (r == Standing.Pirate && traffic != null && traffic.LomaTollPaid) { hostile = false; friend = false; }
            if (turnedEnemy) { hostile = true; friend = false; }
            if (HostileToLocalBySquad != null && HostileToLocalBySquad(this)) { hostile = true; friend = false; }   // multiplayer
            int territory = TerritoryToLocal != null ? TerritoryToLocal(this) : 0;   // multiplayer: a faction station's defence
            if (territory > 0 && !turnedEnemy) { hostile = false; friend = true; }
            else if (territory < 0) { hostile = true; friend = false; }
            if (alwaysFriend) { hostile = false; friend = true; }
            if (mindControlMs > 0f) { hostile = true; friend = false; }   // remake mods: a boss's mind control (NpcDevices)
            if (GameHooks.LocalPilotIsPirate?.Invoke() == true && !alwaysFriend && !IsWingman)
            {
                friend = r == Standing.Pirate && !turnedEnemy && !(HostileToLocalBySquad?.Invoke(this) ?? false);
                hostile = !friend && r >= 0;
            }
            Target.hostileToPlayer = hostile;
            Target.friendToPlayer = friend;
        }


        public bool UsesScannerDetection => CombatRadar.NpcSensorsEnabled(db);


        public bool Detects(Target t)
        {
            if (t == null) return false;
            if (!UsesScannerDetection) return true;
            return CombatRadar.DetectsFrom(db, transform.position,
                CombatRadar.NpcSensorRange(db, Spec != null ? Spec.ship : -1, detectRange, CombatRadar.DefaultNpcScannerRangeUnits), t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool InBox(Target t) => InBox(t, transform.position, BoxReach, Time.frameCount);

        /// <summary>InBox from 'self' (this ship's position, read once by a loop's caller); 'reach' = BoxReach.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool InBox(Target t, Vector3 self, float reach, int frame) => UsesScannerDetection ? Detects(t) : Within(CentreOf(t, frame) - self, reach);

        float BoxReach { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => (detectRange > 0f ? detectRange : NpcTables.DetectRange) * M; }

        /// <summary>The box test (the same function NpcScan's Burst job runs).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool Within(Vector3 d, float r) => NpcScanMath.Within(d.x, d.y, d.z, r);

        // ---- NpcScan: the box tests of the orbit's scanning ships in one Burst job ----------------------------------------
        // (Its per-ship fields are here, beside their only users; none has an initializer, so the parts' order can't matter.)

        Target[] scanList;   // the enemy list as last mapped to NpcScan's ids (scanIds), scanCount long, of id table scanGen
        int[] scanIds;
        int scanCount, scanGen, scanStamp, scanStart;   // scanStamp == NpcScan.Stamp: this frame's slots from scanStart
        Vector3 scanSelf;
        float scanReach;

        /// <summary>Taken into the frame's batch: a ship whose Update will likely run a box scan (asleep, or flying without
        /// a target). Only a guess: a ship left out, or in it but not scanning, costs time, never a different answer.</summary>
        internal bool ScanCandidate => Current == State.Fly && enemies.Count > 0 && !UsesScannerDetection
            && (Asleep ? !inactive : !attacking && !IsTurret && !IsFreighter && !IsWingman && !parked && !frozen);

        /// <summary>The reach its scan will use: a sleeping freighter / fixed object's +-50 000 (UpdateSleep), else BoxReach
        /// (which a sleeper's SleepTarget reach equals whenever it scans).</summary>
        internal float ScanReachNow => Asleep && (IsFixed || IsFreighter) ? NpcTables.DetectRange * M : BoxReach;

        /// <summary>Its enemies' ids in NpcScan's table ('count' of them), mapped again only when the list changed.</summary>
        internal int[] ScanMap(out int count)
        {
            int n = enemies.Count;
            bool same = scanGen == NpcScan.Gen && scanCount == n;
            for (int i = 0; same && i < n; i++) same = ReferenceEquals(enemies[i], scanList[i]);
            if (!same)
            {
                if (scanList == null || scanList.Length < n) { scanList = new Target[n + 8]; scanIds = new int[n + 8]; }
                for (int i = 0; i < n; i++) { var t = enemies[i]; scanList[i] = t; scanIds[i] = NpcScan.IdOf(t); }
                scanCount = n;
                scanGen = NpcScan.Gen;
            }
            count = n;
            return scanIds;
        }

        internal void ScanSlot(int stamp, int start, Vector3 self, float reach)
        {
            scanStamp = stamp;
            scanStart = start;
            scanSelf = self;
            scanReach = reach;
        }

        /// <summary>This frame's batch answers this scan: true with 'at' = enemy 0's slot (NpcScan.Hit(at + i)), when the batch
        /// was made from this very position (exactly), reach and enemy list; false = test on the main thread.</summary>
        bool ScanHits(Vector3 self, float reach, out int at)
        {
            at = 0;
            if (UsesScannerDetection || !NpcScan.Ready(traffic) || scanStamp != NpcScan.Stamp || scanReach != reach
                || scanSelf.x != self.x || scanSelf.y != self.y || scanSelf.z != self.z) return false;
            int n = enemies.Count;
            if (n != scanCount) return false;
            for (int i = 0; i < n; i++) if (!ReferenceEquals(enemies[i], scanList[i])) return false;
            at = scanStart;
            return true;
        }

        /// <summary>Remake (performance): the target's position as measured once a frame (Target.BroadSphere's centre), so a
        /// box test per enemy needs no engine calls (its transform and position).</summary>
        static Vector3 CentreOf(Target t, int frame)
        {
            t.BroadSphere(frame, out var c);
            return c;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool Valid(Target t) => t != null && t.Targetable && !t.npcIgnored;

        /// <summary>State 5 (sleeping): a hostile sleeper wakes when the player (or the steered Liberator) comes within its
        /// detect range per axis (+-50 000 by default, not while the player is cloaked) or within +-25 000 (cloaked too);
        /// other ships never wake it. A non-hostile sleeper wakes when its target is within the detect range; fixed objects
        /// and freighters on any enemy within +-50 000. Hostile sleepers stay hidden after the tutorial (PlayerFighter,
        /// index &gt; 1). An inactive ship only wakes by script.</summary>
        void UpdateSleep()
        {
            bool hide = Hidden;
            if (modelGo != null && modelGo.activeSelf == hide) modelGo.SetActive(!hide);
            Target.untargetable = true;
            if (inactive) return;
            if (UsesScannerDetection)
            {
                // Sleepers wake only on a detectable, uncloaked hostile contact.
                foreach (var e in enemies)
                    if (Valid(e) && !e.cloaked && Detects(e) &&
                        (e.isPlayer ? Target.hostileToPlayer : Standing.RacesHostile(Race, e.race))) { Wake(); return; }
                if (RemotePlayers != null && HostileToRemote != null)
                    foreach (var e in RemotePlayers)
                        if (Valid(e) && !e.cloaked && HostileToRemote(this, e) && Detects(e)) { Wake(); return; }
                return;
            }
            var self = transform.position;
            int frame = Time.frameCount;
            bool Near(Vector3 p, float units) => Within(p - self, units * M);
            // Freighters and fixed objects are PlayerFixedObjects: PlayerFixedObject::update (0x17f480) state 5 wakes them on
            // the first active enemy within +-50 000 per axis (a constant: no detect range, and no cloak test, only
            // Player::isActive).
            if (IsFixed || IsFreighter)
            {
                // (the batch's box first: the in-box test has no side effect left once the batch measured the centres)
                if (ScanHits(self, NpcTables.DetectRange * M, out int slot))
                {
                    for (int i = 0; i < enemies.Count; i++) if (NpcScan.Hit(slot + i) && Valid(enemies[i])) { Wake(); return; }
                    return;
                }
                foreach (var e in enemies)
                    if (Valid(e) && Near(CentreOf(e, frame), NpcTables.DetectRange)) { Wake(); return; }
                return;
            }
            // PlayerFighter::update: KIPlayer+0x124 is the detect range (50 000 by default; 0 = never by proximity).
            float dr = detectRange >= 0f ? detectRange : NpcTables.DetectRange;
            if (dr <= 0f) return;
            var sleepTarget = SleepTarget(dr, self, frame);
            if (Target.hostileToPlayer)
            {
                // 0xf19b8: a hostile sleeper (Player+0x5c) has its target delta (+0x16c) overwritten by the player's position,
                // or the steered rocket's (PlayerEgo::isInRocketControl), whatever its target is: within +-25 000 per axis it
                // wakes at once (no cloak test), and state 5 (0xf2750) wakes it within the detect range unless its target
                // (+0x144, the player unless another ship was picked) is cloaked (+0x5e). Other ships never wake it.
                var player = traffic != null ? traffic.Player : null;
                Vector3? at = WeaponSystem.GuidedRocket ?? (player != null ? player.transform.position : (Vector3?)null);
                if (at.HasValue && (Near(at.Value, 25000f) || (sleepTarget != null && !sleepTarget.cloaked && Near(at.Value, dr)))) { Wake(); return; }
                // Multiplayer: another player it is hostile to wakes it the same way.
                var remote = RemotePlayers;
                if (remote != null && HostileToRemote != null)
                    foreach (var r in remote)
                    {
                        if (r == null || !r.Alive || !r.isActiveAndEnabled || !HostileToRemote(this, r)) continue;
                        var rp = CentreOf(r, frame);
                        if (Near(rp, 25000f) || (!r.cloaked && Near(rp, dr))) { Wake(); return; }
                    }
            }
            // State 5: the delta to the target itself, within the detect range (not for a cloaked target).
            else if (sleepTarget != null && !sleepTarget.cloaked && Near(sleepTarget.transform.position, dr)) { Wake(); return; }
        }

        /// <summary>PlayerFighter+0x144 while asleep: the TARGETING (§5.3) keeps running in state 5. The first enemy in the
        /// box; a non-hostile ship's pick of the player moves on to index 1, and any pick but the player becomes the first
        /// race-hostile ship at any range; with none (the sleeper is inactive, so the route branch fails Player::isActive)
        /// enemy 0, the player. The 5 s re-roll's random picks are left out.</summary>
        Target SleepTarget(float dr, Vector3 self, int frame)
        {
            int n = enemies.Count, idx = -1;
            bool anyRange = TakesAtAnyRange(Race, turnedEnemy);
            float r = dr * M;
            if (!anyRange && ScanHits(self, r, out int at))
            {
                for (int i = 0; i < n; i++) if (NpcScan.Hit(at + i) && Valid(enemies[i])) { idx = i; break; }
            }
            else
                for (int i = 0; i < n; i++)
                {
                    var e = enemies[i];
                    if (!Valid(e)) continue;
                    if (anyRange || InBox(e, self, r, frame)) { idx = i; break; }
                }
            if (!Target.hostileToPlayer && idx == 0) idx = 1;
            if (idx > 0)
            {
                idx = -1;
                for (int i = 1; i < n; i++)
                    if (Valid(enemies[i]) && Standing.RacesHostile(Race, enemies[i].race)) { idx = i; break; }
            }
            return idx >= 0 ? enemies[idx] : n > 0 ? enemies[0] : null;
        }

        /// <summary>KIPlayer vtable +0x0c: awake (visible, flying, attacking).</summary>
        public void Wake()
        {
            if (Asleep && Spec.guard) traffic?.PirateStationAction(true);   // a pirate base's guard woke
            Asleep = inactive = false;
            Target.untargetable = false;
            if (modelGo != null && Current == State.Fly) modelGo.SetActive(!forcedHidden);
        }

        /// <summary>Remake option (Settings.CloakLosesPursuers, off = the original, which keeps chasing a cloaked target
        /// and only holds its fire): a cloaked target is lost. The ship flies to where it was last seen, then back to its
        /// route.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool LostToCloak(Target t) => t != null && t.cloaked && Settings.CloakLosesPursuers;   // a session: the host's (NetRules)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool Pursuable(Target t) => Valid(t) && !LostToCloak(t) && Detects(t);

        /// <summary>PlayerFighter::update 0xf131e / 0xf1444: a turned ship (Player::turnedEnemy, +0xe0) of any race but the
        /// pirates' (8) takes a target outside its detection box too, when it picks one (not attacking, or the 5 s re-roll's
        /// random tries). The re-roll still drops a pick outside the box, so it flies its route until the next one.</summary>
        internal static bool TakesAtAnyRange(int race, bool turned) => turned && race != Standing.Pirate;

        /// <summary>§5.3 target selection.</summary>
        void UpdateTargeting()
        {
            // remake mods: a pursuer (Chorus's Guilt) always has the player (BTService_SelectTarget: bPreferPlayer)
            if (Role == NpcRoles.Role.Pursuer && traffic != null && traffic.Player != null && traffic.Player.Alive && Detects(traffic.Player))
            {
                target = traffic.Player; targetPos = target.transform.position; attacking = true; followingWaypoint = false;
                return;
            }
            if (attacking && target != null && LostToCloak(target)) { lastSeen = target.transform.position; searchMs = SearchMs; }
            if (attacking && target != null && !Detects(target))
            {
                attacking = false;
                targetIdx = -1;
                remoteTarget = null;
                target = null;
            }
            if (attacking && target != null) lastSeen = target.transform.position;
            if (searchMs > 0f)
            {
                searchMs -= Time.deltaTime * 1000f;
                if ((lastSeen - transform.position).sqrMagnitude < SearchReach * M * SearchReach * M) searchMs = 0f;
            }
            // Multiplayer: another player it is hostile to, kept while valid, hostile and in the box.
            if (remoteTarget != null)
            {
                if (Pursuable(remoteTarget) && HostileToRemote != null && HostileToRemote(this, remoteTarget) && InBox(remoteTarget))
                {
                    target = remoteTarget;
                    targetPos = target.transform.position;
                    attacking = true;
                    followingWaypoint = false;
                    return;
                }
                remoteTarget = null;
            }
            // SMEP prefers a hostile desktop remote when acquiring a new target.
            // Existing valid engagements, including mobile players, remain untouched.
            if (smepFighterAi && TrySmepDesktopRemoteTarget()) return;
            UpdateTargetingLocal();
            if (attacking && target != null) return;
            var remote = RemotePlayers;
            if (remote == null || HostileToRemote == null) return;
            foreach (var r in remote)
            {
                if (!Pursuable(r) || !HostileToRemote(this, r) || !InBox(r)) continue;
                remoteTarget = r;
                target = r;
                targetPos = r.transform.position;
                attacking = true;
                followingWaypoint = false;
                return;
            }
        }

        void UpdateTargetingLocal()
        {
            int n = enemies.Count;
            int idx = attacking && target != null ? enemies.IndexOf(target) : -1;
            if (idx < 0 || !Pursuable(enemies[idx])) { attacking = false; idx = -1; }
            targetIdx = idx;
            if (SmartTargeting && UpdateSmartTargeting(n, idx)) return;
            bool anyRange = TakesAtAnyRange(Race, turnedEnemy);
            if (reselectTimer < 5001f)
            {
                if (!attacking)
                {
                    var self = transform.position;
                    float reach = BoxReach;
                    int frame = Time.frameCount;
                    if (!anyRange && ScanHits(self, reach, out int at))
                    {
                        for (int i = 0; i < n; i++) if (NpcScan.Hit(at + i) && Pursuable(enemies[i])) { idx = i; attacking = true; break; }
                    }
                    else
                        for (int i = 0; i < n; i++)
                            if (Pursuable(enemies[i]) && (anyRange || InBox(enemies[i], self, reach, frame))) { idx = i; attacking = true; break; }
                }
            }
            else
            {
                drift = !drift && Random.Range(0, 100) < 20;
                reselectTimer = 0f;
                if (Random.Range(0, 100) < 30 && n > 1)
                {
                    attacking = false;
                    for (int k = 0; k < 5; k++)
                    {
                        int i = Random.Range(0, n);
                        if (Pursuable(enemies[i]) && (anyRange || InBox(enemies[i]))) { idx = i; attacking = true; break; }
                    }
                    if (!attacking) idx = 0;
                }
                else idx = 0;
                // The 5 s re-roll: a target outside the box is dropped (a turned ship too: it flies its route until the next one).
                if (n > 0 && Pursuable(enemies[idx])) { if (!InBox(enemies[idx])) idx = -1; }
                else { idx = -1; attacking = false; }
            }
            if (ScriptEnemy == null && !Target.hostileToPlayer && idx == 0) { idx = 1; attacking = false; }
            if (idx > 0)
            {
                idx = -1;
                // Remake (CapitalShips): a fleet battle's fighter takes the nearest race-hostile ship (its hull's nearest
                // point), not the first of the list: in a Terran system the local patrols come first, so the Vossk side's
                // fighters flew off to them and never touched the enemy capital ship.
                // Remake (Data.RandomEvents): a random event's ships likewise, within the event's area (Traffic.RandomEventArea),
                // so they fight each other there and don't fly off to the station's patrols.
                bool eventShip = Spec.randomEvent != 0 && Spec.eventTag == 0 && traffic != null;
                bool nearest = (Spec.capitalPart && Spec.capitalHost != null && Spec.capitalHost.fleetBattle) || eventShip;
                // ... and only within the battle's area, so the fighters stay between and around the capital ships.
                Vector3 centre = Vector3.zero;
                float reach = 0f;
                bool leash = nearest && (eventShip ? traffic.RandomEventArea(out centre, out reach) : CapitalShip.BattleArea(Spec.capitalHost, out centre, out reach));
                // Remake (performance, 2026-10-22): the nearest pick is held for NearestHoldMs while it can still be taken,
                // then made again: every fighter of a fleet battle scanned every enemy's hull every frame (20 fleet battles,
                // ~600 fighters: 20 ms of an 80 ms frame).
                nearestHoldMs -= Time.deltaTime * 1000f;
                int held = targetIdx;
                if (nearest && nearestHoldMs > 0f && held > 0 && held < n && (object)enemies[held] == heldNearest && Pursuable(heldNearest)
                    && Standing.RacesHostile(Race, heldNearest.race)
                    && (!leash || (heldNearest.transform.position - centre).sqrMagnitude <= reach * reach))
                { idx = held; attacking = true; }
                else
                {
                    float best = float.MaxValue;
                    var at = transform.position;
                    int frame = Time.frameCount;
                    for (int i = 1; i < n; i++)
                    {
                        var e = enemies[i];
                        if ((object)e == null || !Standing.RacesHostile(Race, e.race)) continue;
                        if (!nearest) { if (!Pursuable(e)) continue; idx = i; attacking = true; break; }
                        // The cheap tests first, from the target's sphere (Target.BroadSphere, measured once a frame): the
                        // leash on its centre, and none of it is nearer than its centre less its reach, so a ship that can't
                        // beat the best so far needs neither the engine's checks (Pursuable) nor its hull's nearest point.
                        float r = e.BroadSphere(frame, out var c);
                        if (r < 0f) continue;   // destroyed
                        if (leash && (c - centre).sqrMagnitude > reach * reach) continue;
                        float bound = Mathf.Max(0f, (c - at).magnitude - r);
                        if (bound * bound >= best || !Pursuable(e)) continue;
                        float d = (e.NearestPoint(at) - at).sqrMagnitude;
                        if (d < best) { best = d; idx = i; attacking = true; }
                    }
                    if (nearest) { heldNearest = idx > 0 ? enemies[idx] : null; nearestHoldMs = Random.Range(NearestHoldMs * 0.5f, NearestHoldMs); }
                }
            }
            targetIdx = idx;
            followingWaypoint = false;
            target = null;
            if (idx < 0 || idx >= n)
            {
                attacking = false;
                if (searchMs > 0f) { attacking = false; targetPos = lastSeen; followingWaypoint = true; return; }   // the option
                var wp = route.Waypoint;
                // A finished route: the target is the player (PlayerFighter+0x144), so the break-off circle applies, but it isn't
                // an attack: no firing.
                if (wp == null && (LostToCloak(traffic.Player) || !Detects(traffic.Player)))   // the option: no circling a cloaked player, straight on
                { attacking = false; targetPos = transform.position + transform.forward * (20000f * M); followingWaypoint = true; }
                else if (wp == null) { target = traffic.Player; attacking = false; targetPos = traffic.Player != null ? traffic.Player.transform.position : transform.position; }
                else { route.Update(ToGame(transform.position)); wp = route.Waypoint; targetPos = wp.HasValue ? ToUnity(wp.Value) : transform.position; followingWaypoint = true; }
            }
            else { target = enemies[idx]; targetPos = target.transform.position; }
        }

        /// <summary>A target the smart pick may take: pursuable, and the player's side (the player, its sentry guns) only while
        /// this ship is hostile to the player, any other ship only when its race is hostile to this one's.</summary>
        bool SmartEligible(Target e)
        {
            if (!Pursuable(e)) return false;
            return PlayerSide(e) ? Target.hostileToPlayer : Standing.RacesHostile(Race, e.race);
        }

        static bool PlayerSide(Target e) => e.isPlayer || (e.friendToPlayer && e.GetComponent<SentryGun>() != null);

        /// <summary>The smart pick; false = nothing in the box, the original's rules then (its routes, its far pick).</summary>
        bool UpdateSmartTargeting(int n, int idx)
        {
            bool reroll = reselectTimer >= 5001f;
            // Between the 5 s re-rolls a target is kept while it can still be taken (the original keeps its pick too).
            int pick = !reroll && attacking && idx >= 0 && SmartEligible(enemies[idx]) ? idx : SmartPick(n);
            if (pick < 0) return false;
            if (reroll) { drift = !drift && Random.Range(0, 100) < 20; reselectTimer = 0f; }
            targetIdx = pick;
            attacking = true;
            followingWaypoint = false;
            target = enemies[pick];
            targetPos = target.transform.position;
            return true;
        }

        int SmartPick(int n)
        {
            smartCandidates.Clear();
            smartIndices.Clear();
            var at = transform.position;
            float reach = BoxReach;
            int frame = Time.frameCount;
            bool batched = ScanHits(at, reach, out int slot);
            for (int i = 0; i < n; i++)
            {
                var e = enemies[i];
                if (batched ? !NpcScan.Hit(slot + i) || !SmartEligible(e) : !SmartEligible(e) || !InBox(e, at, reach, frame)) continue;
                smartCandidates.Add(new NpcTargetRules.Candidate
                {
                    sqrDistance = (e.NearestPoint(at) - at).sqrMagnitude,
                    player = PlayerSide(e),
                });
                smartIndices.Add(i);
            }
            if (smartCandidates.Count == 0) return -1;
            if (smartCandidates.Count > 1)   // how many others attack each (one candidate is the pick anyway)
                for (int c = 0; c < smartCandidates.Count; c++)
                {
                    var e = enemies[smartIndices[c]];
                    int count = 0;
                    foreach (var s in traffic.Ships)
                        if (s != this && s.attacking && s.target == e && s.Current == State.Fly) count++;
                    var cand = smartCandidates[c];
                    cand.attackers = count;
                    smartCandidates[c] = cand;
                }
            int k = NpcTargetRules.Pick(smartCandidates, NpcTargetRules.AttackerCap(Session.Difficulty));
            return k >= 0 ? smartIndices[k] : -1;
        }
    }
}
