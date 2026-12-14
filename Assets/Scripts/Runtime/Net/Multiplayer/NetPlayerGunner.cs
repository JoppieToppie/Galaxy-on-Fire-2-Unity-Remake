// NetPlayerGunner.cs
// NetPlayer's part of the gunner seat (NetGunner, docs/notes/multiplayer-social.md "Gunner seat"): the server's seat
// (gunnerOf, in NetPlayer.cs), the request, the server's check every frame, and the aim relay from the gunner's game
// through the server to the pilot's. Part of the partial NetPlayer (its fields and Unity messages are in NetPlayer.cs).

using Unity.Netcode;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public sealed partial class NetPlayer
    {
        /// <summary>The pilot whose turret this player mans (client id), NetGunner.None = none. The server's.</summary>
        public ulong GunnerOf => gunnerOf.Value;
        /// <summary>The pilot's turret mount (slot-2 mount index) this player mans, -1 = none. The server's.</summary>
        public int GunnerTurret => gunnerTurret.Value;

        internal void RequestGunnerSeat(ulong pilot, int mount) => GunnerSeatUpRpc(pilot, mount);

        /// <summary>This (other) player's ship model here, null before it is built: the gunner's turret view goes on it.</summary>
        internal Transform SeatModel => model != null ? model.transform : null;

        /// <summary>The still turret (BuildStatic) on 'mount' of this player's model here, null = none.</summary>
        internal GameObject StillTurretAt(GoF2Remake.Data.WeaponMount mount)
        {
            if (turretModel == null) return null;
            var at = GoF2Remake.Flight.WeaponSystem.MountToLocal(mount);
            Transform best = null;
            foreach (Transform t in turretModel.transform)
                if (best == null || (t.localPosition - at).sqrMagnitude < (best.localPosition - at).sqrMagnitude) best = t;
            return best != null && (best.localPosition - at).sqrMagnitude <= 0.01f ? best.gameObject : null;
        }
        internal void SendGunnerAim(Vector3 direction, bool fire) => GunnerAimUpRpc(direction, fire);

        /// <summary>Take the seat at 'pilot''s turret on 'mount' (NetGunner.Check: both docked at one station, that turret
        /// free), or leave the seat (NetGunner.None: only while docked).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void GunnerSeatUpRpc(ulong pilot, int mount, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Squad)) return;
            if (pilot == NetGunner.None)
            {
                if (InHangar) { gunnerOf.Value = NetGunner.None; gunnerTurret.Value = -1; }   // left only in a hangar
                return;
            }
            if (NetGunner.Check(this, NetSquad.Find(pilot), mount, true) != NetGunner.Seat.Ok) return;
            gunnerTurret.Value = mount;
            gunnerOf.Value = pilot;
        }

        /// <summary>Server, every frame while seated: the seat ends when it no longer passes NetGunner.Check (the pilot jumped
        /// elsewhere, was destroyed, left the squad or the game; the gunner left that station's orbit).</summary>
        void CheckGunnerSeat()
        {
            if (NetGunner.Check(this, NetSquad.Find(gunnerOf.Value), gunnerTurret.Value, false) == NetGunner.Seat.Ok) return;
            gunnerOf.Value = NetGunner.None;
            gunnerTurret.Value = -1;
        }

        /// <summary>The gunner's aim and trigger (~15 a second), passed to the pilot's game: only from a seated gunner, a
        /// finite direction (normalized here), at its rate.</summary>
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        void GunnerAimUpRpc(Vector3 direction, bool fire, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Gunner)) return;
            var pilot = gunnerOf.Value != NetGunner.None ? NetSquad.Find(gunnerOf.Value) : null;
            if (pilot == null) return;   // a late one after the seat ended
            if (!NetGunner.ValidAim(direction)) { NetRateLimit.Reject(OwnerClientId, "a gunner's aim"); return; }
            pilot.GunnerAimRpc(OwnerClientId, gunnerTurret.Value, direction.normalized, fire);
        }

        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        void GunnerAimRpc(ulong gunner, int mount, Vector3 direction, bool fire) => NetGunner.OnAim(gunner, mount, direction, fire);
    }
}
