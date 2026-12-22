#if !NETCODE_NO_OBSOLETE_HELPER
using System;
using System.ComponentModel;
using Unity.Entities;

namespace Unity.Netcode
{
    /// <summary>
    /// Deprecated. Use <see cref="NetcodeFullTickSmoothLocalToWorld"/> instead, the same component now covers hosts and client predicted ghosts.
    /// Hosts still add this tag next to the new component, so existing queries keep matching until it's removed.
    /// </summary>
    // Warning (not error) first, per team agreement: the API updater rewrites references, this keeps un-updated projects working meanwhile
    [EditorBrowsable(EditorBrowsableState.Never)]
    [Obsolete("Renamed to NetcodeFullTickSmoothLocalToWorld, the same component now covers hosts and client predicted ghosts. (RemovedAfter 7.2) (UnityUpgradable) -> NetcodeFullTickSmoothLocalToWorld", false)]
    public struct NetcodeSmoothHostLocalToWorld : IComponentData
    {
    }
}
#endif
