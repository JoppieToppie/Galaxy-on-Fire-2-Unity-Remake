#if !NETCODE_NO_OBSOLETE_HELPER
using System;
using System.ComponentModel;
using UnityEngine.Scripting.APIUpdating;

namespace Unity.Netcode
{
    /// <summary>Deprecated. Use <see cref="FullTickSmoothingMode"/> instead, same values.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Obsolete("Renamed to FullTickSmoothingMode, the same setting now also smooths client predicted ghosts when partial ticks are disabled. (RemovedAfter 7.2) (UnityUpgradable) -> FullTickSmoothingMode", false)]
    [MovedFrom(true, "Unity.NetCode")]
    public enum SingleWorldHostInterpolationMode
    {
        /// <inheritdoc cref="FullTickSmoothingMode.Disabled"/>
        Disabled = 0,
        /// <inheritdoc cref="FullTickSmoothingMode.Interpolate"/>
        Interpolate = 1,
    }
}
#endif
