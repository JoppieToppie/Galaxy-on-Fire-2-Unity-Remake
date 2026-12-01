// FxLightsRunner.cs
// Remake (Settings.FxLights): places FxLights' pooled point lights on the frame's kept offers, after every script has
// offered (execution order 10000: its LateUpdate runs last); the lights past this frame's count go dark.

using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Flight
{
    [DefaultExecutionOrder(10000)]
    public class FxLightsRunner : MonoBehaviour
    {
        readonly Light[] lights = new Light[FxLights.Max];

        void LateUpdate()
        {
            int n = FxLights.Count(Settings.FxLights);
            for (int i = 0; i < lights.Length; i++)
            {
                if (i >= n) { if (lights[i] != null && lights[i].enabled) lights[i].enabled = false; continue; }
                if (lights[i] == null)
                {
                    var go = new GameObject("Fx light " + i);
                    go.transform.SetParent(transform, false);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.shadows = LightShadows.None;
                    lights[i] = l;
                }
                FxLights.Get(i, out var position, out var colour, out float range, out float intensity);
                lights[i].transform.position = position;
                lights[i].color = colour;
                lights[i].range = range;
                lights[i].intensity = intensity;
                if (!lights[i].enabled) lights[i].enabled = true;
            }
        }
    }
}
