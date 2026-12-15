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
            public Target owner;
            public GunRig rig;
            public int index;
            public uint generation;
            public Transform Model => rig != null && rig.gun.IsActive(index) && rig.gun.bullets[index].shotGeneration == generation ? rig.Projectile(index) : null;
        }

        static readonly List<Shot> shots = new List<Shot>();
        static int pruneAt = 256;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { shots.Clear(); pruneAt = 256; }

        /// <summary>A rocket / missile weapon's rig (GunRig's constructor): its shots are the newest from now on.</summary>
        internal static void Watch(GunRig rig)
        {
            rig.gun.Fired += (gun, i) =>
            {
                if (shots.Count >= pruneAt)
                {
                    shots.RemoveAll(s => s.Model == null);
                    pruneAt = shots.Count + 256;
                }
                shots.Add(new Shot { owner = gun.owner, rig = rig, index = i, generation = gun.bullets[i].shotGeneration });
            };
        }

        /// <summary>The model of the newest missile still in flight: 'owner''s, or anyone's (null). Null: none flies.</summary>
        public static Transform Newest(Target owner = null)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var shot = shots[i];
                if (owner != null && shot.owner != owner) continue;
                var model = shot.Model;
                if (model != null) return model;
                shots.RemoveAt(i);
            }
            return null;
        }
    }
}
