using Unity.Entities;

namespace Unity.Netcode
{
    struct GhostTypeStreamingRequest : IRpcCommand
    {
        public uint GhostTypeGuid0;
        public uint GhostTypeGuid1;
        public uint GhostTypeGuid2;
        public uint GhostTypeGuid3;
        public bool Loaded;

        public static GhostTypeStreamingRequest Create(in GhostType ghostType, bool loaded) => new GhostTypeStreamingRequest
        {
            GhostTypeGuid0 = ghostType.guid0,
            GhostTypeGuid1 = ghostType.guid1,
            GhostTypeGuid2 = ghostType.guid2,
            GhostTypeGuid3 = ghostType.guid3,
            Loaded = loaded
        };

        public readonly GhostType GetGhostType() => new GhostType
        {
            guid0 = GhostTypeGuid0,
            guid1 = GhostTypeGuid1,
            guid2 = GhostTypeGuid2,
            guid3 = GhostTypeGuid3,
        };
    }

    /// <summary>
    /// Tracking for which ghost types a client connection has loaded and is ready to be streamed by the server in
    /// the ghost snapshot system.
    /// </summary>
    /// <remarks>
    /// This is only present on connection entities in the server world.
    /// </remarks>
    [InternalBufferCapacity(0)]
    struct GhostTypeAck : IBufferElementData
    {
        public GhostType GhostType;
    }

    static class GhostTypeAckExtensions
    {
        public static int IndexOf(this DynamicBuffer<GhostTypeAck> ghostTypeAcks, GhostType ghostType)
        {
            for (int i = 0; i < ghostTypeAcks.Length; ++i)
            {
                if (ghostTypeAcks[i].GhostType == ghostType)
                    return i;
            }
            return -1;
        }
    }
}
