// VrAimReticle.cs
// The VR cockpit's ship-fixed aim marker. The ordinary HUD crosshair is still useful on a flat screen, but a marker on the
// 2 m canopy texture can converge against a distant rock and can be hidden by the crop. This marker is in the ship frame.

using GoF2Remake.Data;
using GoF2Remake.Flight;
using UnityEngine;

namespace GoF2Remake.Vr
{
    public sealed class VrAimReticle : MonoBehaviour
    {
        const float Distance = 25f, BarLength = 0.11f, BarWidth = 0.008f;

        VrRig rig;
        Transform marker;
        TextMesh state;
        Material material;

        public void Init(VrRig owner, Material template)
        {
            rig = owner;
            material = new Material(template) { name = "VR aim reticle" };
            material.SetColor("_BaseColor", new Color(0.25f, 0.95f, 1f, 0.95f));
            marker = new GameObject("VR ship aim reticle").transform;
            marker.SetParent(transform, false);
            marker.localPosition = Vector3.forward * Distance;
            marker.localRotation = Quaternion.identity;
            foreach (var offset in new[] { new Vector3(-BarLength, 0f, 0f), new Vector3(BarLength, 0f, 0f), new Vector3(0f, -BarLength, 0f), new Vector3(0f, BarLength, 0f) })
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(bar.GetComponent<Collider>());
                bar.transform.SetParent(marker, false);
                bar.transform.localPosition = offset;
                bar.transform.localScale = new Vector3(offset.y == 0f ? BarLength : BarWidth, offset.y == 0f ? BarWidth : BarLength, 0.002f);
                bar.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            var label = new GameObject("VR aim reticle state");
            label.transform.SetParent(marker, false);
            label.transform.localPosition = new Vector3(0f, -0.16f, 0f);
            label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            state = label.AddComponent<TextMesh>();
            state.anchor = TextAnchor.MiddleCenter;
            state.alignment = TextAlignment.Center;
            state.fontSize = 32;
            state.characterSize = 0.004f;
            state.color = new Color(0.25f, 0.95f, 1f, 0.95f);
            state.text = "AIM";
        }

        void LateUpdate()
        {
            bool show = Settings.VrAimReticle && VrMode.Enabled && rig != null && !rig.Cinematic;
            if (marker == null) return;
            marker.gameObject.SetActive(show);
            if (!show) return;
            var level = FindAnyObjectByType<World.SpaceLevel>();
            var ship = level != null ? level.Player : null;
            if (ship == null) return;
            bool eyeAim = Settings.VrAimWithEyes && VrEyeGaze.Current != null && VrEyeGaze.Current.IsTracked;
            marker.position = eyeAim ? VrEyeGaze.Current.GazeRay.GetPoint(Distance)
                                     : ShipForwardPoint(ship.transform.position, ship.transform.rotation, Distance);
            marker.rotation = eyeAim ? Quaternion.LookRotation(VrEyeGaze.Current.Direction, ship.transform.up) : ship.transform.rotation;
            var radar = level.Radar;
            var nav = level.Navigation;
            if (radar != null && radar.Locked != null) state.text = "LOCKED";
            else if (radar != null && radar.Candidate != null)
                state.text = $"SCANNING {Mathf.RoundToInt(Mathf.Clamp01(radar.LockFrame / 23f) * 100f)}%";
            else if (nav != null && nav.AutopilotTarget != null)
                state.text = "TRAVEL: " + nav.AutopilotTarget.name;
            else if (radar == null || !radar.HasScanner) state.text = "SCANNER OFF";
            else state.text = "NO TARGET IN CONE";
        }

        /// <summary>A testable point on the ship's forward axis, independent of the player's head pose.</summary>
        public static Vector3 ShipForwardPoint(Vector3 position, Quaternion rotation, float distance) => position + rotation * (Vector3.forward * distance);

        void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
