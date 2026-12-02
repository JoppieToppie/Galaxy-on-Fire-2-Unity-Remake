// NetProxyStatus.cs
// What changes about an orbit object while it flies (NetProxy's one owner-written status value instead of a dozen
// NetworkVariables: a delta carries one change flag per variable, ~35 bytes of flags for the old NetProxy): race,
// standing toward the owner's player, hull, hit radius, hidden / always hostile / EMP-disabled / asleep / inactive /
// turned, its life, cloak, the cargo another player may steal, its mission role, who destroyed it, its route's waypoint
// and the EMP recovery left. A handover rebuilds the ship from it (NetOrbit.AdoptHandedOver).

using System;
using Unity.Netcode;

namespace GoF2Remake.Multiplayer
{
    public struct NetProxyStatus : INetworkSerializable, IEquatable<NetProxyStatus>
    {
        public const byte Hidden = 1, AlwaysHostile = 2, EmpDisabled = 4, Asleep = 8, Inactive = 16, Turned = 32,
                          Hackable = 64;   // a derelict freighter nobody has hacked yet (NetProxy.OpenDerelict)

        public short race;
        public byte relation;      // NetProxy.Hostile / Friend / Neutral toward the owner's player
        public ushort hull;        // 0..65535 = the hull fraction
        public ushort shield;      // 0..65534 = shield fraction; 65535 = no shield
        public ushort shieldCooldown; // remaining recharge delay, units of 100 ms
        public float radius;
        public byte flags;
        public byte life;          // NetProxy.Flying / Dying / Dead
        public byte cloak;         // 0..100 %
        public short stealItem;    // -1 = none
        public int stealAmount;
        public int roleFlags;
        public ulong killer;
        public byte routeIndex;
        public ushort miningAsteroid; // seeded asteroid index + 1, or zero when the beam is off
        public ushort empMs;       // the EMP recovery left (x 10 ms)

        public bool Has(byte flag) => (flags & flag) != 0;
        public float HullFraction => hull / 65535f;
        public float ShieldFraction => shield == 65535 ? -1f : shield / 65534f;
        public static ushort Hull(float fraction) => (ushort)UnityEngine.Mathf.Clamp(UnityEngine.Mathf.CeilToInt(fraction * 65535f), 0, 65535);
        public static ushort Shield(float fraction) => fraction < 0f ? (ushort)65535 : (ushort)UnityEngine.Mathf.Clamp(UnityEngine.Mathf.CeilToInt(fraction * 65534f), 0, 65534);

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref race);
            s.SerializeValue(ref relation);
            s.SerializeValue(ref hull);
            s.SerializeValue(ref shield);
            s.SerializeValue(ref shieldCooldown);
            s.SerializeValue(ref radius);
            s.SerializeValue(ref flags);
            s.SerializeValue(ref life);
            s.SerializeValue(ref cloak);
            s.SerializeValue(ref stealItem);
            s.SerializeValue(ref stealAmount);
            s.SerializeValue(ref roleFlags);
            s.SerializeValue(ref killer);
            s.SerializeValue(ref routeIndex);
            s.SerializeValue(ref empMs);
            s.SerializeValue(ref miningAsteroid);
        }

        public bool Equals(NetProxyStatus o) => race == o.race && relation == o.relation && hull == o.hull && shield == o.shield && shieldCooldown == o.shieldCooldown && radius == o.radius
            && flags == o.flags && life == o.life && cloak == o.cloak && stealItem == o.stealItem && stealAmount == o.stealAmount
            && roleFlags == o.roleFlags && killer == o.killer && routeIndex == o.routeIndex && empMs == o.empMs && miningAsteroid == o.miningAsteroid;

        public override bool Equals(object obj) => obj is NetProxyStatus o && Equals(o);
        public override int GetHashCode() => race ^ hull << 8 ^ flags << 24 ^ life << 28;
    }
}
