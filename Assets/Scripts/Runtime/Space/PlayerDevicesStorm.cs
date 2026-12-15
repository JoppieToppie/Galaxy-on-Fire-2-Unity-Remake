// PlayerDevicesStorm.cs
// PlayerDevices: Rite of the Storm: Pulse Zap's strike, its jam and its chain (part of the partial PlayerDevices; its fields are in PlayerDevicesEffects.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class PlayerDevices
    {
        void StartStorm(Entry e, Target t)
        {
            stormEntry = e;
            stormZapped.Clear();
            stormLeft = Mathf.Max(0, e.chain);
            stormMs = 0f;
            Zap(e, t, null);
        }
        /// <summary>One strike on 't' (from 'from', null: the ship): its shield hit, jammed for the jam's length (no fire,
        /// slowed, no turning), the beam and its look.</summary>
        void Zap(Entry e, Target t, Target from)
        {
            var origin = (object)from != null && from != null ? from.transform.position : transform.position;
            var dir = (t.transform.position - origin).normalized;
            float dealt = ShieldHit(e, t, dir, RiteFury);
            if (e.B && dealt > 0f)   // (Pulse B: a quarter of it onto the ship's own shield)
            {
                GainShield(dealt * Device.StealShare);
                PlayOnShip(e, l => l.spec.absorb, l => l.absorb);
            }
            t.SlowBy?.Invoke(e.jamMs, Device.SlowFactor(e.slowPercent), true);
            t.jammedUntil = Mathf.Max(t.jammedUntil, Time.time + e.jamMs / 1000f);
            ShowBeam(t, from);
            var look = LookOf(e);
            if (look != null && t != null)
            {
                look.Play(look.spec.hit, t.transform.position, t.transform.rotation, Vector3.zero, t.transform);
                Play(RiteLook.Pick(look.hit));
            }
            stormZapped.Add(t);
            stormLast = t;
            stormLastAt = t.transform.position;
        }
        /// <summary>The chain: every deviceGrowMs the nearest other ship the Storm may strike within its jump of the last one.</summary>
        static bool StrikeDue(ref float elapsed, float interval)
        {
            if (elapsed < interval) return false;
            elapsed -= interval;
            return true;
        }

        void UpdateStorm(float dtMs)
        {
            if (stormEntry == null || stormLeft <= 0) return;
            stormMs += dtMs;
            float interval = Mathf.Max(50f, stormEntry.growMs);
            while (stormLeft > 0 && stormEntry != null && StrikeDue(ref stormMs, interval)) JumpStorm();
        }
        void JumpStorm()
        {
            var at = stormLast != null ? stormLast.transform.position : stormLastAt;
            float r = StormReach(stormEntry), best = r * r;
            Target next = null;
            foreach (var t in Target.All)
            {
                if (!Stormable(t) || stormZapped.Contains(t)) continue;
                float d = (t.transform.position - at).sqrMagnitude;
                if (d <= best) { best = d; next = t; }
            }
            if (next == null) { stormLeft = 0; return; }
            stormLeft--;
            Zap(stormEntry, next, stormLast);
        }
        /// <summary>Remake: the points a repair device restores, 'percent' of the layer's maximum (rounded up, at least 1).</summary>
        public static int RepairPoints(int max, int percent) => max <= 0 ? 0 : Mathf.Max(1, Mathf.CeilToInt(max * Mathf.Clamp(percent, 0, 100) / 100f));
        void Fire(Entry e)
        {
            var fx = WeaponFx.Load(e.item.index) ?? (e.rules.type <= Device.Type.ShieldDisruptor ? WeaponFx.Load(EmpLookItem) : null);
            Play(fx != null ? fx.Shot : null);
            var pos = transform.position;
            switch (e.rules.type)
            {
                case Device.Type.AreaEmp:
                    waves.Add(new Wave { e = e, centre = pos });
                    Explosion.Spawn(11, pos, transform.forward, e.radius / ShockScaleUnits, null, false);
                    break;
                case Device.Type.EmpShot:
                case Device.Type.ShieldDisruptor:
                    if (shots.TryGetValue(e, out var s))
                    {
                        int b = s.gun.TryFire(transform);
                        if (b >= 0) s.gun.SetTarget(b, weapons != null && weapons.LockTarget != null && weapons.LockTarget.Alive ? weapons.LockTarget : null);
                    }
                    break;
                case Device.Type.OverchargeArea:
                case Device.Type.OverchargeBeam:
                {
                    var hp = self.hitpoints;
                    int cost = Device.OverchargeCost(hp.maxShield, e.shieldCost);
                    hp.shield = Mathf.Max(0f, hp.shield - cost);
                    float dmg = Device.OverchargeDamage(cost, e.damagePercent);
                    bool beam = e.rules.type == Device.Type.OverchargeBeam;
                    float range = e.radius * M;
                    using var snapshot = UnityEngine.Pool.ListPool<Target>.Get(out var all);
                    all.AddRange(Target.All);
                    for (int i = all.Count - 1; i >= 0; i--)
                    {
                        var t = all[i];
                        if (!Affects(t)) continue;
                        var to = t.transform.position - pos;
                        if (!Device.InCone(transform.forward, to, range, beam ? e.coneDeg : 180f)) continue;
                        if (beam) ShowBeam(t);
                        weapons?.DeviceHit(t, dmg, e.emp, to.normalized, e.item.index);
                    }
                    if (!beam) Explosion.Spawn(11, pos, transform.forward, e.radius / ShockScaleUnits, null, false);
                    break;
                }
                case Device.Type.StrikeCharge:
                    if (weapons != null) weapons.DamageBoost = Mathf.Max(1f, e.damagePercent / 100f);
                    break;
                case Device.Type.Deflector:
                    deflector = e;
                    self.Deflects = deflect;
                    break;
                case Device.Type.SensorCloud:
                    cloud = e;
                    cloudCentre = pos;
                    Explosion.Spawn(11, pos, transform.forward, e.radius / ShockScaleUnits, null, false);   // (the burst; the cloud itself isn't drawn yet)
                    break;
                case Device.Type.HullRepair:
                {
                    var hp = self.hitpoints;
                    if (hp == null) break;
                    if (e.rules.durationMs > 0f)   // (over its duration: UpdateRunning)
                    {
                        repairEntry = e; repairTotal = RepairPoints(hp.maxHull, e.damagePercent); repairDone = 0;
                        break;
                    }
                    hp.hull = Mathf.Min(hp.maxHull, hp.hull + RepairPoints(hp.maxHull, e.damagePercent));
                    self.hp = hp.hull;
                    break;
                }
                case Device.Type.RepairKit:
                    Overheat.CoolRandom(Random.value);
                    break;
                case Device.Type.ShieldOvercharge:
                {
                    if (self.hitpoints == null) break;
                    self.hitpoints.shield = self.hitpoints.maxShield;
                    self.hitpoints.shieldLocked = true;
                    var hull = GetComponent<ShipController>();
                    var model = hull != null ? hull.visualModel : null;
                    overchargeBubble?.Hide(); overchargeShell?.Hide(); overchargeBubble = null;
                    overchargeShell = model != null ? ShieldShell.Show(Session.ShipIndex, model.Find("hull") ?? model) : null;
                    if (overchargeShell == null)
                        overchargeBubble = assets != null ? EmergencyBubble.Show(assets, model != null ? model : transform,
                                                                                  model != null ? model.GetComponentInChildren<Renderer>() : null) : null;
                    overchargeEntry = e;
                    break;
                }
                case Device.Type.Recovery:
                    PlayerDebuffs.Lift();
                    break;
                case Device.Type.Virus:
                {
                    var t = LockWithin(e);
                    infected.Clear();
                    if (t == null) break;
                    infected.Add(t);
                    virusEntry = e; virusSpreadMs = 0f;
                    ShowBeam(t);
                    break;
                }
                case Device.Type.ArmorRepair:
                {
                    var hp = self.hitpoints;
                    if (hp == null) break;
                    hp.armor = Mathf.Min(hp.maxArmor, hp.armor + RepairPoints(hp.maxArmor, e.damagePercent));
                    break;
                }
                case Device.Type.Restock:
                    weapons?.Restock(e.ammo);
                    break;
                case Device.Type.DeviceCharger:
                    foreach (var o in devices) if (o != e) o.rules.ResetCooldown();
                    break;
                case Device.Type.Corrosion:
                    corroding = LockWithin(e);
                    corrosionEntry = e;
                    corrosionTickMs = 0f;
                    if (corroding != null) ShowBeam(corroding);
                    break;
                case Device.Type.Teleport:
                case Device.Type.SpectralShift:
                {
                    float want = e.radius * M;
                    float d = BlinkDistance(want);
                    if (d <= 0f) break;
                    var from = pos;
                    var dir = transform.forward;
                    transform.position = from + dir * d;
                    if (e.rules.type == Device.Type.SpectralShift)
                    {
                        // every hostile ship within deviceRange2 of the way flown takes the device's damage (ES2's sphere trace)
                        float r2 = e.range2 * M;
                        using var snapshot = UnityEngine.Pool.ListPool<Target>.Get(out var all);
                        all.AddRange(Target.All);
                        for (int i = all.Count - 1; i >= 0; i--)
                        {
                            var t = all[i];
                            if (!Affects(t)) continue;
                            var c = t.transform.position - from;
                            float along = Mathf.Clamp(Vector3.Dot(c, dir), 0f, d);
                            if ((c - dir * along).sqrMagnitude > r2 * r2) continue;
                            weapons?.DeviceHit(t, e.damage, e.emp, dir, e.item.index);
                        }
                    }
                    break;
                }
                case Device.Type.RiteSenses:
                {
                    var look = LookOf(e);
                    look?.Play(look.spec.start, pos, transform.rotation, Vector3.zero, transform);
                    StartSenses(e, senseLong);
                    break;
                }
                case Device.Type.RiteControl:
                {
                    var t = RiteTarget(e, Controllable);
                    if (t == null) { if (e.rules.Cancel()) End(e); break; }
                    var look = LookOf(e);
                    look?.Play(look.spec.start, pos, transform.rotation, Vector3.zero, transform);
                    Grab(e, t);
                    break;
                }
                case Device.Type.RiteStar:
                {
                    var look = LookOf(e);
                    look?.Play(look.spec.start, pos, transform.rotation, Vector3.zero, transform);
                    StartStar(e);
                    break;
                }
                case Device.Type.RiteHunt:
                case Device.Type.RiteStorm:
                {
                    var t = e.rules.type == Device.Type.RiteHunt ? HuntTarget(e) : StormTarget(e);
                    if (t == null) break;
                    var look = LookOf(e);
                    look?.Play(look.spec.start, pos, transform.rotation, Vector3.zero, transform);
                    if (e.rules.type == Device.Type.RiteHunt) StartHunt(e, t);
                    else StartStorm(e, t);
                    break;
                }
                case Device.Type.FusionHook:
                    hooked = HookTarget(e);
                    hookEntry = e;
                    hookMs = hookPullSpeed = hookTargetSpeed = hookBeamMs = 0f;
                    break;
                case Device.Type.QuantumTether:
                    Tether(e, LockWithin(e));
                    break;
                case Device.Type.Entangler:
                    entangled = LockWithin(e);
                    entanglerEntry = e;
                    entangledDamage = 0f;
                    if (entangled != null) { self.Damaged += OnSelfDamaged; ShowBeam(entangled); }
                    break;
            }
        }
        void Tether(Entry e, Target t)
        {
            if (tethered != null) { tethered.Damaged -= OnTetheredDamaged; tethered.Died -= OnTetheredDied; }
            tethered = t;
            tetherEntry = e;
            if (t == null) return;
            t.Damaged += OnTetheredDamaged;
            t.Died += OnTetheredDied;
            ShowBeam(t);
        }
        /// <summary>The tethered ship took 'dmg': every hostile ship within deviceRadius of it takes it too (ES2's chain reaction
        /// damage, which isn't shared again).</summary>
        void OnTetheredDamaged(Target t, int dmg, bool byNpc)
        {
            if (sharing || tetherEntry == null || dmg <= 0) return;
            sharing = true;
            try
            {
                float r = tetherEntry.radius * M;
                using var snapshot = UnityEngine.Pool.ListPool<Target>.Get(out var all);
                all.AddRange(Target.All);
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    var o = all[i];
                    if (o == t || !Affects(o)) continue;
                    var d = o.transform.position - t.transform.position;
                    if (d.sqrMagnitude > r * r) continue;
                    weapons?.DeviceHit(o, dmg, 0, d.normalized, tetherEntry.item.index);
                }
            }
            finally { sharing = false; }
        }
        /// <summary>The tethered ship died: the tether jumps to a random hostile ship within its reach (ES2's JumpToRandomSurroundingEnemy).</summary>
        void OnTetheredDied(Target t)
        {
            var e = tetherEntry;
            if (e == null) return;
            float r = e.radius * M;
            var near = new List<Target>();
            foreach (var o in Target.All)
                if (o != t && Affects(o) && (o.transform.position - t.transform.position).sqrMagnitude <= r * r) near.Add(o);
            Tether(e, near.Count > 0 ? near[Random.Range(0, near.Count)] : null);
        }
        void OnSelfDamaged(Target t, int dmg, bool byNpc) { if (dmg > 0) entangledDamage += dmg; }
        /// <summary>A run's end (its time or Cancel).</summary>
        void End(Entry e)
        {
            switch (e.rules.type)
            {
                case Device.Type.RiteStar:
                    EndStar();
                    break;
                case Device.Type.RiteControl:
                    if (held != null) { Unjam(held); held = null; }   // its hold over unthrown: let go where it is
                    controlEntry = null;
                    break;
                case Device.Type.StrikeCharge:
                    if (weapons != null) weapons.DamageBoost = 1f;
                    break;
                case Device.Type.Deflector:
                    if ((object)self.Deflects == (object)deflect) self.Deflects = null;
                    deflector = null;
                    break;
                case Device.Type.ShieldOvercharge:
                    if (self.hitpoints != null) self.hitpoints.shieldLocked = false;
                    overchargeBubble?.Hide(); overchargeBubble = null; overchargeEntry = null;
                    overchargeShell?.Hide(); overchargeShell = null;
                    break;
                case Device.Type.SensorCloud:
                    if (cloud == e) { cloud = null; Unhide(); }
                    break;
                case Device.Type.Corrosion:
                    corroding = null; corrosionEntry = null;
                    break;
                case Device.Type.HullRepair:
                    if (repairEntry == e) { Repair(repairTotal - repairDone); repairEntry = null; }   // (what is left, at its end)
                    break;
                case Device.Type.Virus:
                    if (virusEntry != e) break;
                    // every infected ship takes the virus's damage (ES2's 95 + 60 against its raider's 310 hull points)
                    float dmg = NpcTables.Hull(0, 0) * e.damagePercent / 100f;
                    foreach (var t in infected)
                    {
                        if (!Affects(t)) continue;
                        Explosion.Spawn(t.transform.position, 0.5f, false);
                        weapons?.DeviceHit(t, dmg, 0, (t.transform.position - transform.position).normalized, e.item.index);
                    }
                    infected.Clear(); virusEntry = null;
                    break;
                case Device.Type.FusionHook:
                    hooked = null; hookEntry = null;
                    break;
                case Device.Type.QuantumTether:
                    Tether(e, null); tetherEntry = null;
                    break;
                case Device.Type.Entangler:
                    self.Damaged -= OnSelfDamaged;
                    if (entangled != null && entangled.Alive && entangledDamage > 0f)
                    {
                        var d = entangled.transform.position - transform.position;
                        weapons?.DeviceHit(entangled, entangledDamage * e.damagePercent / 100f, 0, d.normalized, e.item.index);
                    }
                    entangled = null; entanglerEntry = null; entangledDamage = 0f;
                    break;
            }
        }
        /// <summary>The corrosion's tick, the hook's pull, the entangler's and the tether's end when their ship dies.</summary>
        void UpdateRunning(float dtMs)
        {
            float dt = dtMs / 1000f;
            UpdateFury(dtMs);
            UpdateHunt(dtMs);
            UpdateStorm(dtMs);
            UpdateStar(dtMs);
            UpdateControl(dtMs);
            UpdateSenses(dtMs);
            if (overchargeBubble != null && overchargeEntry != null)   // (the bubble grows in and fades out with the overcharge)
                overchargeBubble.Update(overchargeEntry.rules.ActiveLeft * overchargeEntry.rules.durationMs, overchargeEntry.rules.durationMs);
            if (overchargeShell != null)   // (the shell plays its own life: Chorus's particle, 0.5 s in, 4.8 s)
            {
                overchargeShell.Step(dt);
                if (!overchargeShell.Alive) overchargeShell = null;
            }
            if (corrosionEntry != null && corrosionEntry.rules.Active)
            {
                if (!Affects(corroding)) { if (corrosionEntry.rules.Cancel()) End(corrosionEntry); }
                else
                {
                    corrosionTickMs += dtMs;
                    if (corrosionTickMs >= Device.CorrosionTickMs)
                    {
                        corrosionTickMs -= Device.CorrosionTickMs;
                        var d = corroding.transform.position - transform.position;
                        weapons?.DeviceHit(corroding, corrosionEntry.damage, 0, d.normalized, corrosionEntry.item.index, 0f);   // past the shield
                    }
                }
            }
            if (hookEntry != null && hookEntry.rules.Active)
            {
                var e = hookEntry;
                var d = hooked != null ? hooked.transform.position - transform.position : Vector3.zero;
                float dist = d.magnitude;
                bool over = !Affects(hooked) || dist < Device.HookMinDistance || (dist > 1e-4f && Vector3.Dot(transform.forward, d / dist) < Device.HookMaxAngleDot);
                if (over) { if (e.rules.Cancel()) End(e); }
                else
                {
                    hookMs += dtMs;
                    hookBeamMs -= dtMs;
                    if (hookBeamMs <= 0f) { ShowBeam(hooked); hookBeamMs = BeamShowMs * 0.75f; }
                    if (hookMs >= Device.HookPullDelayMs && dist > 1e-4f)
                    {
                        var dir = d / dist;
                        hookPullSpeed = Mathf.Min(Device.HookMaxSpeed, hookPullSpeed + Device.HookOwnerAccel * dt);
                        transform.position += dir * (hookPullSpeed * dt);
                        float share = Mathf.Clamp01(dist / Device.HookTargetAccelRange);
                        hookTargetSpeed = Mathf.Min(Device.HookMaxSpeed, hookTargetSpeed + Device.HookTargetAccel * share * dt);
                        if (hooked.RemoteDamage == null) hooked.transform.position -= dir * (hookTargetSpeed * dt);   // another game's ship isn't moved from here
                    }
                }
            }
            if (entanglerEntry != null && entanglerEntry.rules.Active && !Affects(entangled))
            {
                entangledDamage = 0f;   // the link broke with its ship: nothing is dealt
                if (entanglerEntry.rules.Cancel()) End(entanglerEntry);
            }
            if (tetherEntry != null && tetherEntry.rules.Active && tethered == null)
                if (tetherEntry.rules.Cancel()) End(tetherEntry);
            if (repairEntry != null && repairEntry.rules.Active)
                Repair(Mathf.FloorToInt(repairTotal * Mathf.Clamp01(repairEntry.rules.Timer / Mathf.Max(1f, repairEntry.rules.durationMs))) - repairDone);
            if (virusEntry != null && virusEntry.rules.Active && infected.Count < Device.VirusMaxTargets
                && (virusSpreadMs += dtMs) >= Mathf.Max(100f, virusEntry.growMs > 0 ? virusEntry.growMs : 1000f))
            {
                virusSpreadMs = 0f;
                // the nearest hostile ship within deviceRadius of an infected one catches it
                float r = virusEntry.radius * M, best = r * r;
                Target next = null;
                foreach (var o in Target.All)
                {
                    if (!Affects(o) || infected.Contains(o)) continue;
                    foreach (var i in infected)
                    {
                        if (!Affects(i)) continue;
                        float d = (o.transform.position - i.transform.position).sqrMagnitude;
                        if (d <= best) { best = d; next = o; }
                    }
                }
                if (next != null) { infected.Add(next); ShowBeam(next); }
            }
        }
        void Repair(int points)
        {
            var hp = self != null ? self.hitpoints : null;
            if (hp == null || points <= 0) return;
            repairDone += points;
            hp.hull = Mathf.Min(hp.maxHull, hp.hull + points);
            self.hp = hp.hull;
        }
        /// <summary>The ship's own cloak's state back on Target.cloaked once the cloud no longer hides it.</summary>
        void Unhide()
        {
            if (!hiddenByCloud) return;
            hiddenByCloud = false;
            var cloak = GetComponent<PlayerCloak>();
            self.cloaked = cloak != null && cloak.Rules != null && cloak.Rules.Cloaked;
        }
        /// <summary>EVERSPACE 2's smoke bomb field: grown over GrowDuration to its radius, the ship inside it hidden (IsHiddenByActor).</summary>
        void UpdateCloud()
        {
            if (cloud == null || !cloud.rules.Active) { Unhide(); return; }
            float reach = Device.WaveRadius(cloud.rules.Timer, cloud.growMs, cloud.radius) * M;
            bool inside = (transform.position - cloudCentre).sqrMagnitude <= reach * reach;
            if (inside) { hiddenByCloud = true; self.cloaked = true; }
            else Unhide();
        }
        void UpdateEffects(float dtMs)
        {
            UpdateCloud();
            UpdateRunning(dtMs);
            for (int w = waves.Count - 1; w >= 0; w--)
            {
                var wave = waves[w];
                wave.ms += dtMs;
                float r = Device.WaveRadius(wave.ms, wave.e.growMs, wave.e.radius) * M;
                Slow(wave.e, wave.centre, r, wave.reached);
                if (wave.ms >= wave.e.growMs) waves.RemoveAt(w);
            }
            var cam = Camera.main;
            foreach (var s in shots.Values) { s.gun.Update(dtMs, Target.All, null); s.rig.UpdateVisuals(dtMs, cam, transform.forward); }
            foreach (var s in deflected.Values) { s.gun.Update(dtMs, Target.All, null); s.rig.UpdateVisuals(dtMs, cam, transform.forward); }
            for (int i = beams.Count - 1; i >= 0; i--)
            {
                var (beam, from, to, ms) = beams[i];
                ms -= dtMs;
                if (ms <= 0f || to == null || beam == null || ((object)from != null && from == null))
                {
                    if (beam != null) beam.gameObject.SetActive(false);
                    beams.RemoveAt(i);
                    continue;
                }
                beams[i] = (beam, from, to, ms);
                PlaceBeam(beam, from, to);
            }
        }
        /// <summary>The EMP devices' slow on every hostile ship within 'radius' (metres) of 'centre' not yet in 'reached'.</summary>
        void Slow(Entry e, Vector3 centre, float radius, HashSet<Target> reached)
        {
            float factor = Device.SlowFactor(e.slowPercent);
            using var snapshot = UnityEngine.Pool.ListPool<Target>.Get(out var all);
            all.AddRange(Target.All);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var t = all[i];
                if (!Affects(t) || (reached != null && reached.Contains(t))) continue;
                var d = t.transform.position - centre;
                if (d.sqrMagnitude > radius * radius) continue;
                reached?.Add(t);
                t.lastPlayerWeapon = e.item.index;
                t.SlowBy?.Invoke(e.rules.durationMs, factor, true);
                if (e.emp > 0) weapons?.DeviceHit(t, 0f, e.emp, d.normalized, e.item.index);
            }
        }
        void OnShotHit(Shot s, int b, Target t, Vector3 p)
        {
            s.rig.ShowImpact(p);
            var e = s.e;
            var dir = s.gun.bullets[b].velocity.normalized;
            switch (e.rules.type)
            {
                case Device.Type.EmpShot:
                    Explosion.Spawn(11, p, dir, e.radius / ShockScaleUnits, null, false);
                    var reached = new HashSet<Target>();
                    Slow(e, p, e.radius * M, reached);
                    if (Affects(t) && !reached.Contains(t))
                    {
                        t.lastPlayerWeapon = e.item.index;
                        t.SlowBy?.Invoke(e.rules.durationMs, Device.SlowFactor(e.slowPercent), true);
                        if (e.emp > 0) weapons?.DeviceHit(t, 0f, e.emp, dir, e.item.index);
                    }
                    break;
                case Device.Type.ShieldDisruptor:
                    ShieldHit(e, t, dir);
                    break;
                default:   // a deflected shot
                    weapons?.DeviceHit(t, s.damage != null ? s.damage[b] : 0f, s.emp != null ? (int)s.emp[b] : 0, dir, e.item.index);
                    break;
            }
        }
        /// <summary>The shield disruptor's and the Rite of the Storm's hit: 'damage' off the shield (GoF3: the shield only); a
        /// ship without one (the NPCs) takes deviceDamagePercent of it as damage, another player's goes to its shield first.</summary>
        float ShieldHit(Entry e, Target t, Vector3 dir, float factor = 1f)
        {
            var hp = t.hitpoints;
            float amount = e.damage * factor;
            if (hp != null && hp.maxShield > 0 && t.RemoteDamage == null)
            {
                float was = hp.shield;
                hp.shield = Mathf.Max(0f, hp.shield - amount);
                t.lastPlayerWeapon = e.item.index;
                if (e.emp > 0) weapons?.DeviceHit(t, 0f, e.emp, dir, e.item.index);
                return was - hp.shield;
            }
            float dmg = t.netShield >= 0f ? amount : amount * e.damagePercent / 100f;
            weapons?.DeviceHit(t, dmg, e.emp, dir, e.item.index);
            return dmg;
        }
    }
}
