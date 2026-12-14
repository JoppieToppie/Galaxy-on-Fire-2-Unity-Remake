// PlayerDevicesRites.cs
// PlayerDevices: the other Rites' effects, their upgrades, the Carom Deflector and the overcharger beam (part of the partial PlayerDevices; its fields are in PlayerDevicesEffects.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    public partial class PlayerDevices
    {
        void ApplyModelShare()
        {
            float share = Mathf.Min(huntShare, starShare);
            if (share >= 1f)
            {
                if (hiddenModel != null) hiddenModel.localScale = hiddenScale;
                hiddenModel = null;
                return;
            }
            if (hiddenModel == null)
            {
                var ship = GetComponent<ShipController>();
                hiddenModel = ship != null ? ship.visualModel : null;
                if (hiddenModel == null) return;
                hiddenScale = hiddenModel.localScale;
            }
            hiddenModel.localScale = hiddenScale * Mathf.Max(0.001f, share);
        }
        /// <summary>The Hunt fired at 't': the ship vanishes (its model shrinking away over Blink_Disappear, faster for a short
        /// leap: BlinkPlayRateCurve), then leaps and comes back (UpdateHunt).</summary>
        void StartHunt(Entry e, Target t)
        {
            EndHunt();
            huntEntry = e; huntTarget = t; huntPhase = 1; huntMs = 0f;
            huntRate = Device.HuntPlayRate(Vector3.Distance(t.transform.position, transform.position) / Mathf.Max(1f, RiteRange(e)));
            var look = LookOf(e);
            if (look != null)
            {
                look.Play(look.spec.vanish, transform.position, transform.rotation, ShipVelocity());
                Play(RiteLook.Pick(look.vanish));
            }
        }
        void UpdateHunt(float dtMs)
        {
            if (huntPhase == 0) return;
            huntMs += dtMs * huntRate;
            if (huntPhase == 1)
            {
                ShowModel(1f - Device.HuntVanish(huntMs / Device.HuntVanishMs));
                if (huntMs < Device.HuntVanishMs) return;
                if (!Huntable(huntTarget) || !Hunt(huntEntry, huntTarget)) { EndHunt(); return; }   // gone meanwhile: it stays put
                if (huntEntry.A) VoidPool?.AddBonus(Device.HuntBonusPips);   // (Blink A: a bonus pip for 10 s)
                if (huntEntry.B) StartFury(huntEntry);                         // (Blink B: x1.5 for 5 s)
                var look = LookOf(huntEntry);
                if (look != null)
                {
                    look.Play(look.spec.appear, transform.position, transform.rotation, ShipVelocity());
                    Play(RiteLook.Pick(look.appear));
                }
                huntPhase = 2;
                huntMs = 0f;
            }
            ShowModel(1f - Device.HuntAppear(huntMs / Device.HuntAppearMs));
            if (huntMs >= Device.HuntAppearMs) EndHunt();
        }
        void ShowModel(float share) { huntShare = share; ApplyModelShare(); }
        /// <summary>The Hunt over (or stopped by a death, a cutscene, a jump): the model as it was.</summary>
        void EndHunt()
        {
            huntPhase = 0; huntEntry = null; huntTarget = null;
            ShowModel(1f);
        }
        /// <summary>The leap (ABlinkActivePower): onto 't''s tail, facing its way, at the ship's own speed (RestorePlayerSpeed),
        /// the camera gliding over from where it was (ChaseCamera.Glide, the 1 s camera timeline). False = no room.</summary>
        bool Hunt(Entry e, Target t)
        {
            float room = HuntRoom(e, t);
            if (room <= 0f) return false;
            var tt = t.transform;
            var ship = GetComponent<ShipController>();
            var chase = Camera.main != null ? Camera.main.GetComponent<ChaseCamera>() : null;
            var camPos = chase != null ? chase.transform.position : Vector3.zero;
            var camRot = chase != null ? chase.transform.rotation : Quaternion.identity;
            transform.SetPositionAndRotation(Device.HuntSpot(tt.position, tt.forward, room), Quaternion.LookRotation(tt.forward, tt.up));
            if (ship != null && ship.Model.FreeFlight) ship.Model.FreeVelocity = tt.forward * ship.Model.FreeVelocity.magnitude;
            if (chase != null && chase.isActiveAndEnabled) { chase.Snap(); chase.Glide(camPos, camRot, 1000f); }
            return true;
        }
        void StartStar(Entry e)
        {
            starEntry = e;
            starTickMs = 0f; starTailMs = 0f; starShowMs = 0f;
            starWasInvulnerable = self.invulnerable;   // (the Supernova Challenge's end sets it too)
            self.invulnerable = true;
            var ship = GetComponent<ShipController>();
            if (ship != null) { ship.DriveMs = Device.StarSpeedTops * TopSpeedMs(); ship.DriveTurnDegS = Device.StarTurnDegS; }
            var look = LookOf(e);
            if (look != null)
            {
                starLoopFx = look.Play(look.spec.loop, transform.position, transform.rotation, Vector3.zero, transform);
                var clip = RiteLook.Pick(look.loop);
                if (clip != null)
                {
                    starLoopSound ??= gameObject.AddComponent<AudioSource>();
                    starLoopSound.playOnAwake = false; starLoopSound.spatialBlend = 0f; starLoopSound.loop = true;
                    starLoopSound.clip = Modding.ModSounds.Get(clip);
                    starLoopSound.volume = Settings.SfxVolume;
                    starLoopSound.Play();
                }
            }
        }
        /// <summary>The Star's end (its time out, a second press, a death): the drive off, the ship back, its burn on for 0.3 s.</summary>
        void EndStar(bool burnOn = true)
        {
            if (starEntry == null) return;
            var ship = GetComponent<ShipController>();
            if (ship != null) ship.DriveMs = 0f;
            if (self != null) self.invulnerable = starWasInvulnerable;
            if (starLoopFx != null) Destroy(starLoopFx);
            starLoopFx = null;
            if (starLoopSound != null) starLoopSound.Stop();
            var look = LookOf(starEntry);
            if (look != null && burnOn)
            {
                look.Play(look.spec.end, transform.position, transform.rotation, ShipVelocity());
                Play(RiteLook.Pick(look.end));
            }
            starTailMs = burnOn ? Device.StarTailMs : 0f;
            if (!burnOn) starEntry = null;
        }
        void UpdateStar(float dtMs)
        {
            if (starEntry == null) { if (starShare < 1f) { starShare = 1f; ApplyModelShare(); } return; }
            bool running = starEntry.rules.Active;
            // the ship shrinks away as it starts and comes back as it ends
            starShowMs = running ? Mathf.Min(StarFadeMs, starShowMs + dtMs) : Mathf.Max(0f, starShowMs - dtMs);
            starShare = 1f - starShowMs / StarFadeMs;
            ApplyModelShare();
            if (!running)
            {
                starTailMs -= dtMs;
                if (starTailMs <= 0f && starShowMs <= 0f) { starEntry = null; return; }
                if (starTailMs <= 0f) return;
            }
            starTickMs += dtMs;
            if (starTickMs < Mathf.Max(50f, starEntry.growMs)) return;
            starTickMs = 0f;
            float top = TopSpeedMs();
            float ahead = Device.StarAheadTops * top, radius = starEntry.range2 > 0 ? starEntry.range2 * M : Device.StarRadiusTops * top;
            // the spheres: the one ahead, and with upgrade A four more turning about the nose (Drill A's side stars)
            starCentres.Clear();
            starCentres.Add(transform.position + transform.forward * ahead);
            if (starEntry.A)
                for (int k = 0; k < 4; k++) starCentres.Add(transform.TransformPoint(Device.StarSide(k, starEntry.rules.Timer) * top));
            var look = LookOf(starEntry);
            var all = Target.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var t = all[i];
                if (!Affects(t)) continue;
                bool inside = false;
                foreach (var c in starCentres)
                    if ((t.transform.position - c).sqrMagnitude <= (radius + t.radius) * (radius + t.radius)) { inside = true; break; }
                if (!inside) continue;
                weapons?.DeviceHit(t, starEntry.damage * RiteFury, starEntry.emp, transform.forward, starEntry.item.index);
                if (starEntry.B && !t.Alive)   // (Drill B: a quarter of the hull a kill)
                {
                    HealShare(Device.StarHealShare);
                    PlayOnShip(starEntry, l => l.spec.heal, l => l.heal);
                }
                if (look != null && t != null)
                {
                    look.Play(look.spec.hit, t.transform.position, t.transform.rotation, Vector3.zero, t.transform);
                    Play(RiteLook.Pick(look.hit));
                }
            }
        }
        /// <summary>A ship the Rite of Control may take: as the Hunt's (no capital ship, weak spot, unharmable one or the pursuer;
        /// Telekinesis's blacklist has the Fortress, the bat swarms and the Phantom), and one this game moves.</summary>
        bool Controllable(Target t) => Huntable(t) && t.isShip && t.RemoteDamage == null;
        /// <summary>Where the held ship is kept: Telekinesis's first OffsetLocation, beside the nose (seconds of the top speed).</summary>
        Vector3 HoldPoint() => transform.TransformPoint(Device.ControlHoldTops * TopSpeedMs());
        void Grab(Entry e, Target t)
        {
            controlEntry = e;
            held = t;
            heldBeamMs = 0f;
            Jam(t, e.rules.durationMs + 100f);
            var look = LookOf(e);
            if (look != null) { look.Play(look.spec.hit, t.transform.position, t.transform.rotation, Vector3.zero, t.transform); Play(RiteLook.Pick(look.hit)); }
        }
        /// <summary>BP_Telekinesis_Debuff's JamBrains: no fire, no flight of its own, no turning.</summary>
        static void Jam(Target t, float ms)
        {
            t.controlUntil = Time.time + ms / 1000f;
        }
        static void Unjam(Target t)
        {
            if (t != null) t.controlUntil = -1f;
        }
        /// <summary>The second press: the held ship thrown at the ship in the sights within the toss's reach (the lock first),
        /// else straight ahead (ActivateToss, CollectTossToTarget).</summary>
        void Toss(Entry e)
        {
            if (held == null || !Controllable(held)) { held = null; return; }
            float reach = Device.ControlTossTops * TopSpeedMs();
            var from = held;
            tossAt = RiteTarget(e, t => Affects(t) && t != from && (t.transform.position - from.transform.position).sqrMagnitude <= reach * reach);
            thrown = held; held = null;
            thrownEntry = e;
            thrownDir = tossAt != null ? (tossAt.transform.position - thrown.transform.position).normalized : transform.forward;
            thrownSpeed = Device.ControlSpeedTops * TopSpeedMs();
            thrownMs = 0f;
            Jam(thrown, Device.ControlFlightMs + 100f);
            var look = LookOf(e);
            if (look != null) { look.Play(look.spec.vanish, thrown.transform.position, thrown.transform.rotation, Vector3.zero, thrown.transform); Play(RiteLook.Pick(look.vanish)); }
        }
        /// <summary>The held ship pulled to its place beside the nose; the thrown one flying at its target, dying on what it hits.</summary>
        void UpdateControl(float dtMs)
        {
            float dt = dtMs / 1000f;
            if (held != null)
            {
                if (!Controllable(held)) { held = null; if (controlEntry != null && controlEntry.rules.Cancel()) End(controlEntry); }
                else
                {
                    var p = held.transform.position;
                    held.transform.position = Vector3.Lerp(p, HoldPoint(), 1f - Mathf.Exp(-6f * dt));
                    heldBeamMs -= dtMs;
                    if (heldBeamMs <= 0f) { ShowBeam(held); heldBeamMs = BeamShowMs * 0.75f; }
                }
            }
            if (thrown == null) return;
            if (thrown == null || !thrown.Alive) { thrown = null; return; }
            thrownMs += dtMs;
            if (tossAt != null && tossAt.Alive) thrownDir = (tossAt.transform.position - thrown.transform.position).normalized;   // (homing)
            var from = thrown.transform.position;
            float step = thrownSpeed * dt;
            float nearest = BlinkContact(from, thrownDir, step, thrown, out var blocker);
            // a ship in the way: it takes the Rite's damage and the thrown one dies (CollisionDamageOtherTargets / FromOtherTarget)
            Target hitShip = nearest < step && Affects(blocker) ? blocker : null;
            foreach (var t in Target.All)
            {
                if (t == thrown || !Affects(t)) continue;
                var c = t.transform.position - from;
                float along = Vector3.Dot(c, thrownDir);
                float radius = t.radius + thrown.radius;
                float chord = radius * radius - (c - thrownDir * along).sqrMagnitude;
                if (chord < 0f) continue;
                float half = Mathf.Sqrt(chord);
                if (along + half < 0f) continue;
                float contact = Mathf.Max(0f, along - half);
                if (contact > nearest) continue;
                nearest = contact;
                hitShip = t;
            }
            bool geometry = hitShip == null && nearest < step;
            thrown.transform.position = from + thrownDir * Mathf.Clamp(nearest, 0f, step);
            if (thrownDir.sqrMagnitude > 1e-6f) thrown.transform.rotation = Quaternion.LookRotation(thrownDir, thrown.transform.up);
            if (hitShip != null || geometry)
            {
                if (hitShip != null) weapons?.DeviceHit(hitShip, thrownEntry.damage * RiteFury, thrownEntry.emp, thrownDir, thrownEntry.item.index);
                var look = LookOf(thrownEntry);
                if (look != null) { look.Play(look.spec.end, thrown.transform.position, thrown.transform.rotation, Vector3.zero); Play(RiteLook.Pick(look.end)); }
                weapons?.DeviceHit(thrown, 1e7f, 0, thrownDir, thrownEntry.item.index, 0f);   // (its death: 500000 in Chorus)
                thrown = null;
                return;
            }
            if (thrownMs >= Device.ControlFlightMs) { Unjam(thrown); thrown = null; }   // nothing hit: let go where it is
        }
        void StartSenses(Entry e, bool longRange)
        {
            sensesEntry = e;
            sensesMs = 0f;
            sensesFound = 0;
            float top = TopSpeedMs();
            sensesReach = longRange ? Device.SensesLongTops * top : e.radius > 0 ? e.radius * M : Device.SensesTops * top;
            sensesWaveMs = longRange ? Device.SensesLongWaveMs : Device.SensesWaveMs;
            RiteSenses.Until = Mathf.Max(RiteSenses.Until, Time.time + e.jamMs / 1000f);   // (its jamMs: how long the senses last)
            Message?.Invoke(string.Format(Localization.Extra("riteSensesOn", "{0}: the class-A asteroids and the cargo of locked ships show"), e.name));
        }
        /// <summary>The wave: every cloaked hostile ship and cloaked container its front reaches is uncovered (a container's
        /// marker and lock come on, as when the ship comes near it: LootContainer.Reveal).</summary>
        void UpdateSenses(float dtMs)
        {
            if (sensesEntry == null) return;
            sensesMs += dtMs;
            float r = Device.WaveRadius(sensesMs, sensesWaveMs, sensesReach / M) * M;
            var look0 = LookOf(sensesEntry);
            foreach (var c in GoF2Remake.World.LootContainer.All)
            {
                if (c == null || !c.Cloaked || c.Revealed || c.Opened || (c.transform.position - transform.position).sqrMagnitude > r * r) continue;
                c.Reveal();
                sensesFound++;
                if (look0 != null) { look0.Play(look0.spec.hit, c.transform.position, c.transform.rotation, Vector3.zero, c.transform); Play(RiteLook.Pick(look0.hit)); }
            }
            var all = Target.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var t = all[i];
                if (!Affects(t) || (t.transform.position - transform.position).sqrMagnitude > r * r) continue;
                var npc = t.GetComponent<GoF2Remake.World.NpcShip>();
                if (npc == null || !npc.RadarHidden) continue;
                npc.Uncloak();
                if (npc.RadarHidden) continue;   // (hidden by a script, not a cloak: left so)
                var look = LookOf(sensesEntry);   // (Chorus's ping as the wave finds something)
                if (look != null) { look.Play(look.spec.hit, t.transform.position, t.transform.rotation, Vector3.zero, t.transform); Play(RiteLook.Pick(look.hit)); }
            }
            if (sensesMs < sensesWaveMs) return;
            if (sensesFound > 0)
                Message?.Invoke(string.Format(Localization.Extra("riteSensesFound", "{0}: {1} hidden container(s) found"), sensesEntry.name, sensesFound));
            sensesEntry = null;
        }
        /// <summary>The Rites' damage factor: x1.5 while the Hunt's fury lasts (BP_Player_Buff_Blink_UpgradeB).</summary>
        float RiteFury => furyMs > 0f ? Device.FuryFactor : 1f;
        void StartFury(Entry e)
        {
            furyMs = Device.FuryMs;
            if (weapons != null) weapons.DamageBoost = Mathf.Max(weapons.DamageBoost, Device.FuryFactor);
            // its look on the ship while it lasts (Blink B's buff: P_Muzzle_Blink_upgrade_B, its Damage_Buff loop)
            var look = LookOf(e);
            if (look == null) return;
            if (furyFx != null) Destroy(furyFx);
            furyFx = look.Play(look.spec.fury, transform.position, transform.rotation, Vector3.zero, transform);
            var clip = RiteLook.Pick(look.fury);
            if (clip == null) return;
            furySound ??= gameObject.AddComponent<AudioSource>();
            furySound.playOnAwake = false; furySound.spatialBlend = 0f; furySound.loop = true;
            furySound.clip = Modding.ModSounds.Get(clip);
            furySound.volume = Settings.SfxVolume;
            furySound.Play();
        }
        void EndFuryLook()
        {
            if (furyFx != null) Destroy(furyFx);
            furyFx = null;
            if (furySound != null) furySound.Stop();
        }
        /// <summary>One of a Rite's one-off upgrade looks on the ship ('absorb', 'heal') with its sound.</summary>
        void PlayOnShip(Entry e, System.Func<RiteLook, Data.CustomFx> part, System.Func<RiteLook, AudioClip[]> sound)
        {
            var look = LookOf(e);
            if (look == null) return;
            look.Play(part(look), transform.position, transform.rotation, Vector3.zero, transform);
            Play(RiteLook.Pick(sound(look)));
        }
        void UpdateFury(float dtMs)
        {
            if (furyMs <= 0f) return;
            furyMs -= dtMs;
            if (furyMs > 0f) return;
            EndFuryLook();
            if (weapons == null) return;
            // over: back to 1 unless the strike charge runs (it set its own)
            foreach (var o in devices) if (o.rules.type == Device.Type.StrikeCharge && o.rules.Active) return;
            weapons.DamageBoost = 1f;
        }
        /// <summary>Points onto the ship's own shield (the Storm's B: ShieldComponent.IncreaseShield), up to its maximum.</summary>
        void GainShield(float points)
        {
            var hp = self.hitpoints;
            if (hp == null || hp.maxShield <= 0 || points <= 0f) return;
            hp.shield = Mathf.Min(hp.maxShield, hp.shield + points);
        }
        /// <summary>A share of the hull's maximum repaired (the Star's B: HealthComponent.AddHealth).</summary>
        void HealShare(float share)
        {
            var hp = self.hitpoints;
            if (hp == null || hp.hull <= 0) return;
            hp.hull = Mathf.Min(hp.maxHull, hp.hull + Mathf.CeilToInt(hp.maxHull * share));   // (not Repair: the nanobots count theirs)
            self.hp = hp.hull;
        }
        // ---- the Carom Deflector -------------------------------------------------------------------------------------
        /// <summary>Target.Deflects while the deflector runs: an enemy shot about to hit the ship flies back at its shooter,
        /// homing, at deviceDamagePercent of its damage (GoF3: x2); a beam is stopped (GoF3: "deflect just about everything").</summary>
        bool Deflect(Gun g, int i)
        {
            var e = deflector;
            if (e == null || g == null || g.Mirror) return false;   // another game's shot: a picture only (NetShotMirror)
            var shooter = g.owner;
            if ((object)shooter == null || shooter == self || shooter.isPlayer) return false;
            if (g.isBeam) return true;
            if (!deflected.TryGetValue(g.itemIndex, out var s))
            {
                var look = db.Item(g.itemIndex) ?? db.Item(g.lookIndex);
                if (look == null) return false;
                s = new Shot { e = e, gun = new Gun(look, 0f, 1f, 12, DeflectLifetimeMs, Mathf.Max(g.speedUnitsPerMs, ShotSpeedUnits), true) { owner = self } };
                s.damage = new float[s.gun.bullets.Length];
                s.emp = new float[s.gun.bullets.Length];
                s.rig = new GunRig(s.gun, WeaponFx.Load(g.itemIndex), fxRoot, null);
                s.gun.Hit += (b, t, p) => OnShotHit(s, b, t, p);
                deflected[g.itemIndex] = s;
            }
            s.e = e;
            var from = g.bullets[i].position;
            bool back = shooter != null && shooter.Alive;
            var dir = back ? shooter.transform.position - from : -g.bullets[i].velocity;
            if (dir.sqrMagnitude < 1e-8f) return true;
            s.gun.reloadAcc = s.gun.reloadMs + 1f;   // several in one frame
            int n = s.gun.TryFire(from, Quaternion.LookRotation(dir.normalized), false);
            if (n < 0) return true;   // the pool is full: the shot is gone all the same
            s.gun.SetTarget(n, back ? shooter : null);
            s.damage[n] = g.damage * e.damagePercent / 100f;
            s.emp[n] = g.emp * e.damagePercent / 100f;
            return true;
        }
        // ---- the overcharger beam's look (the transfusion beam, RepairBeam) -----------------------------------------
        void ShowBeam(Target t, Target from = null)
        {
            Transform beam = null;
            foreach (var b in beamPool) if (b != null && !b.gameObject.activeSelf) { beam = b; break; }
            if (beam == null)
            {
                var prefab = assets != null ? assets.transfusionBeam : null;
                if (prefab == null) return;
                var go = Instantiate(prefab);
                go.name = "Overcharger beam";
                GunRig.StripForFx(go);
                beam = go.transform;
                beamPool.Add(beam);
            }
            beam.gameObject.SetActive(true);
            PlaceBeam(beam, from, t);
            beams.Add((beam, from, t, BeamShowMs));
        }
        /// <summary>A beam from 'from' (null: the ship) to 't'.</summary>
        void PlaceBeam(Transform beam, Target from, Target t)
        {
            var start = (object)from != null ? from.transform.position : transform.position;
            var d = t.transform.position - start;
            if (d.sqrMagnitude < 1e-6f) return;
            beam.SetPositionAndRotation(start, Quaternion.LookRotation(d, transform.up));
            beam.localScale = new Vector3(1f, 1f, d.magnitude / M);
        }
    }
}
