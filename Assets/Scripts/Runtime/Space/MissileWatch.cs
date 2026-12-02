// MissileWatch.cs
// Remake (Movie mode, asked for 2026-12-02: "following/looking at items like missiles"): the newest rocket or missile in
// flight, of any ship or of one, as a Transform a camera can ride or look at ("missile" / "missile of <ship>" in a camera
// key's Moves with / Looks at; docs/notes/event-graphs.md "Movie mode"). A missile is a slot of its Gun's pool and its
// model one of the GunRig's pooled objects, used again by a later shot: a shot is known by its slot's shotGeneration.

using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class MissileWatch
    {
        struct Shot
        {
            public GunRig rig;
            public int index;
            public uint generation;
            public Transform Model => rig != null && rig.gun.IsActive(index) && rig.gun.bullets[index].shotGeneration == generation ? rig.Projectile(index) : null;
        }

        static Shot newest;
        static readonly Dictionary<Target, Shot> byOwner = new Dictionary<Target, Shot>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { newest = default; byOwner.Clear(); }

        /// <summary>A rocket / missile weapon's rig (GunRig's constructor): its shots are the newest from now on.</summary>
        internal static void Watch(GunRig rig)
        {
            rig.gun.Fired += (gun, i) =>
            {
                var shot = new Shot { rig = rig, index = i, generation = gun.bullets[i].shotGeneration };
                newest = shot;
                if (gun.owner == null) return;
                if (byOwner.Count > 256) byOwner.Clear();   // (ships long gone: a session's worth of owners)
                byOwner[gun.owner] = shot;
            };
        }

        /// <summary>The model of the newest missile still in flight: 'owner''s, or anyone's (null). Null: none flies.</summary>
        public static Transform Newest(Target owner = null)
        {
            if (owner == null) return newest.Model;
            return byOwner.TryGetValue(owner, out var shot) ? shot.Model : null;
        }
    }
}
