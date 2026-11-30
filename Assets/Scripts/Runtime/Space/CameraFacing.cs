// CameraFacing.cs
// A pivot that takes the camera's rotation every frame (AEGeometry::setDirection(camera dir, camera up), like
// Explosion::render does for an explosion's alpha billboard); the part inside keeps animating in its own local space.
// Also on GunRig's camera-facing projectiles and impacts, so they keep facing it while the world is frozen (Action Freeze).
// Those (ForRig) stay disabled: GunRig.UpdateVisuals faces them itself, and one driver instance faces only the ones whose
// rig stopped updating (a frozen world, a paused game), instead of a LateUpdate each (hundreds in a fleet battle).

using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class CameraFacing : MonoBehaviour
    {
        static readonly List<CameraFacing> rigOwned = new List<CameraFacing>();
        static CameraFacing driver;
        static Camera cam;
        static int camFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { rigOwned.Clear(); driver = null; cam = null; camFrame = -1; }

        GunRig rig;     // set: GunRig faces this one while it updates (ForRig)
        bool isDriver;  // the one instance that faces the rig-owned ones whose rig stopped

        /// <summary>Camera.main, looked up once a frame.</summary>
        static Camera Main()
        {
            if (camFrame != Time.frameCount || cam == null) { cam = Camera.main; camFrame = Time.frameCount; }
            return cam;
        }

        /// <summary>Puts 'part' in a new camera-facing pivot at its place (same parent, same local transform inside).</summary>
        public static CameraFacing Wrap(Transform part)
        {
            if (part == null) return null;
            var pivot = new GameObject(part.name + " (faces camera)").transform;
            pivot.SetParent(part.parent, false);
            pivot.localPosition = part.localPosition;
            pivot.localScale = Vector3.one;
            part.SetParent(pivot, false);
            part.localPosition = Vector3.zero;
            var f = pivot.gameObject.AddComponent<CameraFacing>();
            f.LateUpdate();
            return f;
        }

        /// <summary>GunRig's projectiles and impacts: faced by 'rig' while it updates, by the driver once it stops.</summary>
        internal static void ForRig(GameObject go, GunRig rig)
        {
            var f = go.AddComponent<CameraFacing>();
            if (!Application.isPlaying) return;   // no LateUpdate outside Play mode; DontDestroyOnLoad would throw
            f.rig = rig;
            f.enabled = false;
            rigOwned.Add(f);
            if (driver != null) return;
            var d = new GameObject("CameraFacing driver");
            DontDestroyOnLoad(d);
            driver = d.AddComponent<CameraFacing>();
            driver.isDriver = true;
        }

        void LateUpdate()
        {
            var c = Main();
            if (c == null) return;
            if (!isDriver) { transform.rotation = c.transform.rotation; return; }
            var rot = c.transform.rotation;
            // Faced by its rig this frame (every caller of UpdateVisuals runs in Update): left to the rig.
            int frame = Time.frameCount;
            for (int i = rigOwned.Count - 1; i >= 0; i--)
            {
                var f = rigOwned[i];
                if (f == null) { rigOwned[i] = rigOwned[rigOwned.Count - 1]; rigOwned.RemoveAt(rigOwned.Count - 1); continue; }
                if (f.rig.visualsFrame == frame || !f.gameObject.activeInHierarchy) continue;
                f.transform.rotation = rot;
            }
        }
    }
}
