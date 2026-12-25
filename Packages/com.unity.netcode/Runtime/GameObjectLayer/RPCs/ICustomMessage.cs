using Unity.Entities;

namespace Unity.Netcode
{
    /// <summary>
    /// Identifies an RPC handle method so a received RPC can be routed to it.
    /// </summary>
    public readonly struct RPCInvokeID
    {
        readonly private ulong Value;

        /// <summary>
        /// Creates an invoke id from a raw value.
        /// </summary>
        /// <param name="value">The raw id value. Zero is not a valid id.</param>
        public RPCInvokeID(ulong value)
        {
            Value = value;
        }

        /// <summary>
        /// Checks whether this id has been assigned.
        /// </summary>
        /// <returns>True if the id is non-zero.</returns>
        public bool IsValid() { return Value != 0; }

        public override string ToString() { return Value.ToString(); }
    }

    // Used to indentify an RPC as AutoInvoke so we can pick it up when we receive it and call the linked method
    internal struct RPCAutoInvoke : IComponentData
    {
        public RPCInvokeID invokeType;
    }

    /// <summary>
    /// An interface that can be used to declare a 'Custom Message' (RPC) struct.
    /// </summary>
    /// <remarks>
    /// Custom messages are backed by <see cref="IRpcCommand"/> and have all the same restrictions
    /// </remarks>
    public interface ICustomMessage : IRpcCommand
    {
    }
}
