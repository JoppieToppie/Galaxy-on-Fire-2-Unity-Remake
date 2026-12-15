// CameraFacing.cs
// A pivot that takes the camera's rotation every frame (AEGeometry::setDirection(camera dir, camera up), like
// Explosion::render does for an explosion's alpha billboard); the part inside keeps animating in its own local space.
// Also on GunRig's camera-facing projectiles and impacts, so they keep facing it while the world is frozen (Action Freeze).
// One driver faces all active rig billboards after camera placement, including during Action Freeze.

using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [DefaultExecutionOrder(9000)]
    public class CameraFacing : MonoBehaviour
    {
        static readonly List<CameraFacing> rigOwned = new List<CameraFacing>();
        static CameraFacing driver;
        static Camera cam;
        static int camFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { rigOwned.Clear(); driver = null; cam = null; camFrame = -1; }

        bool isDriver;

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

        /// <summary>GunRig's projectiles and impacts: faced after camera placement.</summary>
        internal static void ForRig(GameObject go)
        {
            var f = go.AddComponent<CameraFacing>();
            if (!Application.isPlaying) return;   // no LateUpdate outside Play mode; DontDestroyOnLoad would throw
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
            for (int i = rigOwned.Count - 1; i >= 0; i--)
            {
                var f = rigOwned[i];
                if (f == null) { rigOwned[i] = rigOwned[rigOwned.Count - 1]; rigOwned.RemoveAt(rigOwned.Count - 1); continue; }
                if (!f.gameObject.activeInHierarchy) continue;
                f.transform.rotation = rot;
            }
        }
    }
}
