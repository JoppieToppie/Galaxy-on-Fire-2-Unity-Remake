// NpcShipCues.cs
// Part of NpcShip (the fields are in NpcShip.cs): what a ship does on cue, whatever its AI is doing (asked for 2026-12-02,
// Movie mode: "make any ship use any weapon/equipment etc on cue"; the /npc orders fire, missile, cloak and boost,
// Events.EventShipOrders; docs/notes/event-graphs.md "Ship orders"). The ship's order and target stay as they are.
// A cue's shots hit the ship's enemies, as all its shots do, and the ship the cue aimed them at ("at"), whoever it is
// (HitTargets: 'cueHit', the last one named).

using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.World
{
    public partial class NpcShip
    {
        /// <summary>A cue's cloak holds until "cloak off" (ms; NpcCloak adds its fades).</summary>
        const float CueCloakMs = 3600000f;

        /// <summary>Its gun fires for 'seconds' as fast as it reloads: at 'at' (from where the ship is, not led), else
        /// straight ahead. 'item': a gun item mounted in its place first (its look and sound; the damage stays the
        /// ship's), below 0 the gun it has.</summary>
        public void CueFire(float seconds, Target at, int item = -1)
        {
            if (item >= 0 && item != GunItem) SetGun(item, 1f);
            cueFireMs = Mathf.Max(0f, seconds) * 1000f;
            cueFireAt = at;
            if (at != null) cueHit = at;
        }

        void UpdateCueFire(float dtMs)
        {
            if (cueFireMs <= 0f) return;
            cueFireMs -= dtMs;
            if (gun == null || Hp.empDisabled) return;
            var pos = transform.position;
            var to = cueFireAt != null && cueFireAt.Alive ? cueFireAt.transform.position - pos : Vector3.zero;
            if (gun.TryFire(pos, to.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(to, transform.up) : transform.rotation) < 0) return;
            int shot = NpcTables.ShotSound(Race);
            var clip = assets != null && assets.shots != null && shot < assets.shots.Length ? assets.shots[shot] : null;
            if (clip != null) ShotVoices.PlayAt(clip, pos, 0.8f);
        }

        /// <summary>Its second weapon fires now, loaded or not: 'item' (an item's number, mounted in place of what it had),
        /// below 0 its own rocket / missile, a plain one when it has none. 'at': what a homing one goes for (null: the
        /// ship's own target, else straight on). False: this ship can't (a freighter, a turret, an unknown item).</summary>
        public bool CueMissile(int item, Target at)
        {
            if (item < 0 && (secondGun == null || !secondGun.IsMissile)) item = NpcMissileItem(db, NpcTables.NpcRank, 0.5f);
            if (item >= 0 && item != SecondGunItem)
            {
                // Mounted by the cue: the item's own damage, as from a player's launcher (an NPC's own rockets do its gun's).
                float own = db.Item(item)?.Attr(9) ?? 0f;
                SetSecondaryGun(item, own > 0f && gunBase > 0f ? own / gunBase : 1f);
            }
            if (secondGun == null) return false;
            secondGun.reloadAcc = secondGun.WaitMs + 1f;
            int i = secondGun.TryFire(transform);
            if (i < 0) return false;
            if (at != null) { secondGun.SetTarget(i, at); cueHit = at; }
            var clip = (secondRig?.fx ?? WeaponFx.Load(secondGun.itemIndex))?.Shot;
            if (clip != null) ShotVoices.PlayAt(clip, transform.position, 0.8f);
            return true;
        }

        /// <summary>Cloaks until told otherwise (a ship without a cloak gets the Specters'), or fades back in.</summary>
        public void CueCloak(bool on)
        {
            if (!on) { cloak?.FadeOut(); return; }
            if (cloak == null)
            {
                if (model == null) return;
                cloak = new NpcCloak(model) { Possible = false };   // (never on its own)
                cueCloak = true;
            }
            cloak.Cloak(CueCloakMs);
        }

        /// <summary>Boosts now for six seconds (UpdateBoost's own boost without its dice): in free flight and in a fight;
        /// a ship flying a goto / follow order or a fixed speed keeps that speed.</summary>
        public void CueBoost()
        {
            if (Spec.speed > 0f || evasionOff) return;
            boosting = true;
            targetSpeed = NpcTables.BoostSpeed;
            boostTimer = 0f;
            boostDuration = 6000f;
        }
    }
}
