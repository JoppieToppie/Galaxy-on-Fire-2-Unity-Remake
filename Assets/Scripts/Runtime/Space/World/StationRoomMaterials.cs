// StationRoomMaterials.cs
// Materials cloned for one room belong to that room, including when the Mod Builder replaces it in the same scene.
using System.Collections.Generic;
using UnityEngine;

namespace GoF2Remake.World
{
    [DisallowMultipleComponent]
    public sealed class StationRoomMaterials : MonoBehaviour
    {
        readonly List<Material> owned = new List<Material>();

        public static void Own(GameObject room, Material material)
        {
            var owner = room.GetComponent<StationRoomMaterials>();
            if (owner == null) owner = room.AddComponent<StationRoomMaterials>();
            owner.owned.Add(material);
        }

        void OnDestroy()
        {
            foreach (var material in owned) if (material != null) Destroy(material);
            owned.Clear();
        }
    }
}
