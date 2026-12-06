// ModAnimatedTextureDriver.cs
// Remake mods: steps the mods' animated textures every frame (ModAnimatedTextures.Tick), on the hidden object that also
// holds their video players.

using UnityEngine;

namespace GoF2Remake.Modding
{
    public class ModAnimatedTextureDriver : MonoBehaviour
    {
        void Update() => ModAnimatedTextures.Tick(Time.time);
    }
}
