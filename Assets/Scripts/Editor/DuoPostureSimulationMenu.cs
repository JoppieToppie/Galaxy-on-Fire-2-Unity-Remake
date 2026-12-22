#if UNITY_EDITOR
using UnityEditor;
using GoF2Remake.Data;

namespace GoF2Remake.EditorTools
{
    static class DuoPostureSimulationMenu
    {
        [MenuItem("GoF2/Debug/iPhone Duo/Toggle half-fold simulation")]
        static void Toggle() => DuoPosture.SimulationEnabled = !DuoPosture.SimulationEnabled;
        [MenuItem("GoF2/Debug/iPhone Duo/Vertical crease")]
        static void Vertical() { DuoPosture.SimulationHorizontal = false; DuoPosture.SimulationEnabled = true; }
        [MenuItem("GoF2/Debug/iPhone Duo/Horizontal crease")]
        static void Horizontal() { DuoPosture.SimulationHorizontal = true; DuoPosture.SimulationEnabled = true; }
    }
}
#endif
