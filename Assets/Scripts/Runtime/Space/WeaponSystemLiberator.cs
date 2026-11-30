// WeaponSystemLiberator.cs
// WeaponSystem: the Liberator: the steered rocket and its camera (PlayerEgo::setRocketControl, BombGun guided) (part of the partial WeaponSystem; its fields are in WeaponSystem.cs).

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoF2Remake.Flight
{
    public partial class WeaponSystem
    {
        // ---- the Liberator (PlayerEgo::setRocketControl, BombGun guided) ------------------------------------------
        void StartLiberator(Rig r)
        {
            liberator = r;
            Session.LiberatorAsteroids = 0;   // Gun::shootAt 0xb3: a new Liberator starts medal 44's count
            var ship = GetComponent<ShipController>();
            if (ship != null) { ship.steeringLocked = true; ship.CenterMouse(); }   // the rocket starts straight
            if (liberatorAnchor == null) liberatorAnchor = new GameObject("Liberator camera target").transform;
            PlaceLiberatorAnchor();
            var chase = Camera.main != null ? Camera.main.GetComponent<ChaseCamera>() : null;
            if (chase != null)
            {
                chase.follow = liberatorAnchor;
                chase.followOffset = new Vector3(0f, 450f, -1400f) * M;
                chase.followLookOffset = new Vector3(0f, 0f, 1700f) * M;
                chase.followRigid = false;
                chase.followUsesUp = false;
                chase.constantRumble = 0.2f;
            }
            if (r.fx != null && r.fx.engineLoop != null)
            {
                if (liberatorLoop == null)
                {
                    liberatorLoop = gameObject.AddComponent<AudioSource>();
                    liberatorLoop.loop = true;
                    liberatorLoop.playOnAwake = false;
                    liberatorLoop.spatialBlend = 0f;
                }
                liberatorLoop.clip = GoF2Remake.Modding.ModSounds.Get(r.fx.engineLoop);
                liberatorLoop.volume = LiberatorVolume;
                liberatorLoop.Play();
                if (liberatorExtra == null)
                {
                    liberatorExtra = gameObject.AddComponent<AudioSource>();
                    liberatorExtra.loop = true;
                    liberatorExtra.playOnAwake = false;
                    liberatorExtra.spatialBlend = 0f;
                }
                liberatorExtra.clip = GoF2Remake.Modding.ModSounds.Get(r.fx.engineLoopExtra);
                liberatorBank = 0f;   // PlayerEgo::setRocketControl: +0x198 = 0
                UpdateLiberatorSound(0f);
            }
        }
        void UpdateLiberator(float dtMs)
        {
            if (!liberator.gun.BombInFlight || (owner != null && !owner.Alive)) { EndLiberator(); return; }
            var ship = GetComponent<ShipController>();
            if (!Navigation.InputHalted && !Blocked)
            {
                // Remake: steered as seen through the camera, which follows the rocket upright (world up, like the
                // original's TargetFollowCamera::useTargetsUpVector(false)): stick right turns it right on screen, stick
                // up up, whatever the ship's roll at launch (turned about the rocket's own up and right, a Liberator fired
                // upside down steered mirrored); the flight's invert options apply.
                var stick = ship != null ? ship.SteerInput : Vector2.zero;
                if (ship != null) stick = new Vector2(ship.invertYaw ? -stick.x : stick.x, ship.invertPitch ? -stick.y : stick.y);
                var cam = Camera.main;
                if (cam != null) liberator.gun.SteerBullet(0, stick, dtMs, LiberatorTurnRadPerMs, cam.transform.up, cam.transform.right);
                else liberator.gun.SteerBullet(0, stick, dtMs, LiberatorTurnRadPerMs);
            }
            PlaceLiberatorAnchor();
            UpdateLiberatorSound(dtMs);
        }
        // 1116 (the FEV's LGCY data), event volume 0.121, "load" never set (gain 0.7).
        static float LiberatorVolume => 0.121f * 0.7f * Sfx.EventGain * Settings.SfxVolume;
        /// <summary>BombGun::update 0x17116c: parameter 0 "Vertical" = PlayerEgo::getRocketBanking * 0.2, the banking growing
        /// by dt * stick x * 0.01 (PlayerEgo::right / left, +0x198), clamped 0..1 by FMOD: it pitches the Liberator engine
        /// x0.891 -> x1.122 and adds EngineDLC_06 from 0.336.</summary>
        void UpdateLiberatorSound(float dtMs)
        {
            if (liberatorLoop == null) return;
            var ship = GetComponent<ShipController>();
            if (ship != null && !Navigation.InputHalted && !Blocked) liberatorBank += dtMs * ship.SteerInput.x * 0.01f;
            float v = Mathf.Clamp01(liberatorBank * 0.2f);
            liberatorLoop.pitch = Mathf.Pow(2f, 8f * Mathf.Lerp(0.479167f, 0.520833f, v) - 4f) * TimeExtender.SoundPitch;
            liberatorLoop.volume = LiberatorVolume;
            if (liberatorExtra == null || liberatorExtra.clip == null) return;
            liberatorExtra.volume = LiberatorVolume;
            bool on = liberatorLoop.isPlaying && v >= 0.336146f && v <= 0.99578f;
            if (on && !liberatorExtra.isPlaying) liberatorExtra.Play();
            else if (!on && liberatorExtra.isPlaying) liberatorExtra.Stop();
        }
        /// <summary>BombGun+0xe8: a helper at the missile + its direction * 350, carrying the missile's orientation.</summary>
        void PlaceLiberatorAnchor()
        {
            ref var b = ref liberator.gun.bullets[0];
            GuidedRocket = b.position;
            var dir = b.velocity.sqrMagnitude > 1e-9f ? b.velocity.normalized : transform.forward;
            liberatorAnchor.SetPositionAndRotation(b.position + dir * 350f * M, Quaternion.LookRotation(dir, b.up));
        }
        /// <summary>LevelScript: isInRocketControl -> setRocketControl(null) + PlayerEgo::killLiberator (a cutscene takes over).</summary>
        public void KillLiberator()
        {
            if (liberator == null) return;
            liberator.gun.RemoveAll();
            EndLiberator();
        }
        /// <summary>Detonation: LevelScript::resetCamera, setRocketControl(null), the loop stops.</summary>
        void EndLiberator()
        {
            liberator = null;
            GuidedRocket = null;
            var ship = GetComponent<ShipController>();
            if (ship != null) { ship.steeringLocked = false; ship.CenterMouse(); }   // the ship doesn't turn with the rocket's last steer
            var chase = Camera.main != null ? Camera.main.GetComponent<ChaseCamera>() : null;
            if (chase != null && chase.follow == liberatorAnchor)
            {
                chase.follow = null;
                chase.constantRumble = 0f;
                chase.Snap();
            }
            if (liberatorLoop != null) liberatorLoop.Stop();
            if (liberatorExtra != null) liberatorExtra.Stop();
        }
        void StopLoops()
        {
            foreach (var r in rigs) if (r.loop != null) r.loop.Stop();
            if (seekLoop != null) seekLoop.Stop();
        }
    }
}
