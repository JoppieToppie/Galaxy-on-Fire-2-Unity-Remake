using Unity.Entities;

namespace Unity.Netcode
{
    /// <summary>
    /// Declares the input of a ghost and guides how to capture it. Each <see cref="GhostBehaviour.PredictionGatherInput"/>, start from
    /// <see cref="PrepareToCapture"/>, fill the returned struct with what is active this frame, then hand it over with <see cref="Capture"/>.
    /// Netcode sends the captured input at regular intervals to the server and replays it during prediction, where <see cref="GetForCurrentTick"/> returns the input for the simulated tick.
    /// </summary>
    /// <remarks>
    /// Never build on top of <see cref="GetForCurrentTick"/> when capturing: <see cref="InputEvent"/> counters would be counted twice and one frame
    /// inputs would stick. For values that must sum over several frames, keep a field on your <see cref="GhostBehaviour"/>.
    /// A <see cref="GhostComponentRef{TComponentType}"/> on the same input type gives raw access to the same ECS component.
    /// </remarks>
    /// <typeparam name="TInput">Your <see cref="IInputComponentData"/> struct.</typeparam>
    // Design note: a long term user facing primitive like GhostField, not an escape hatch like GhostComponentRef (which entities' own primitives should eventually replace).
    // Not serialized: an input has no initial value to author, so it stays out of the inspector.
    public struct GhostInput<TInput>
        where TInput : unmanaged, IInputComponentData
    {
        GhostComponentRef<TInput> m_Ref;

        /// <summary>
        /// A fresh input to fill for this frame. Always start capturing from this, not from <see cref="GetForCurrentTick"/>.
        /// </summary>
        /// <returns>A default <typeparamref name="TInput"/>.</returns>
        public TInput PrepareToCapture() => default;

        /// <summary>
        /// Hands over the input for this frame. Only call this from <see cref="GhostBehaviour.PredictionGatherInput"/>.
        /// </summary>
        /// <param name="input">The input filled from <see cref="PrepareToCapture"/>.</param>
        public void Capture(in TInput input) => m_Ref.Write(input);

        /// <summary>
        /// The input for the tick being simulated. Read it from <see cref="GhostBehaviour.PredictionUpdate"/>.
        /// During <see cref="GhostBehaviour.PredictionGatherInput"/> this holds a previous capture, don't capture on top of it.
        /// </summary>
        /// <returns>A copy of the input component.</returns>
        public TInput GetForCurrentTick() => m_Ref.Read();

        /// <summary>
        /// Retrieve the input captured for the tick before the one being simulated. Can be used inside the prediction
        /// loop, to calculate deltas or detect changes (i.e triggers up/down).
        /// </summary>
        /// <param name="input">The value of the input at that tick or default if the input data is not present.</param>
        /// <returns>True if a input for the previous tick is present. False, otherwise.</returns>
        public bool TryGetCapturedAtPreviousTick(out TInput input)
        {
            input = default;
            if (!m_Ref.m_EntitiesLinkInitialized)
                return false;
            var networkTime = ((NetcodeWorld)m_Ref.m_World.EntityManager.World).NetworkTime;
            if (!networkTime.ServerTick.IsValid)
                return false;

            var previousTick = networkTime.ServerTick;
            previousTick.Subtract((uint)networkTime.SimulationStepBatchSize);
            return TryGetFromBuffer(previousTick, out input);
        }

        /// <summary>
        /// Retrieve the input captured for the given <see cref="NetworkTick"/>.
        /// </summary>
        /// <param name="tick">The tick to retrieve the input for.</param>
        /// <param name="input">The value of the input at that tick or default if the input data is not present.</param>
        /// <returns>False if the buffer is empty or the tick is invalid. Otherwise returns the input for the requested tick, or the closest one before it.</returns>
        public bool TryGetCapturedAtTick(in NetworkTick tick, out TInput input)
        {
            input = default;
            // Checking the tick here, even if GetDataAtTick does it too, saves the GetBuffer lookup.
            if (!m_Ref.m_EntitiesLinkInitialized || !tick.IsValid)
                return false;
            return TryGetFromBuffer(tick, out input);
        }

        bool TryGetFromBuffer(in NetworkTick tick, out TInput input)
        {
            var found = m_Ref.m_World.EntityManager.GetBuffer<InputBufferData<TInput>>(m_Ref.m_Entity, true).GetDataAtTick(tick, out var inputBufferData);
            input = inputBufferData.InternalInput;
            return found;
        }

        internal void Initialize(World world, Entity entity, bool withInitialValue) => m_Ref.Initialize(world, entity, withInitialValue);

        // We're not calling m_Ref.Teardown since a respawn (delayed spawning) would otherwise write the last input back as an initial value. Inputs are ephemeral, so it makes sense to reset them when despawning.
        internal void TearDown() => m_Ref = default;
    }
}
