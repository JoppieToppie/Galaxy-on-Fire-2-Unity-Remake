using UnityEngine;
using System;
using System.Collections.Generic;
using Unity.Assertions;
using Unity.Collections;
using Unity.Entities;

namespace Unity.Netcode
{
    /// <summary>
    /// Context passed to <see cref="GhostBehaviour.PredictionUpdate"/> for each predicted tick.
    /// </summary>
    public struct PredictionUpdateContext
    {
        /// <summary>
        /// The delta time, in seconds, of the predicted tick being simulated.
        /// </summary>
        public float TickedDeltaTime;
    }

    /// <summary>
    /// Context passed to <see cref="GhostBehaviour.PredictionGatherInput"/> when gathering inputs.
    /// </summary>
    public struct PredictionGatherInputContext
    {
        /// <summary>
        /// The delta time, in seconds, of the tick for which inputs are gathered.
        /// </summary>
        public float TickedDeltaTime;
    }

    /// <summary>
    /// Context passed to <see cref="GhostBehaviour.PredictionPhysicsUpdate"/> for each predicted physics step.
    /// </summary>
    public struct PredictionPhysicsUpdateContext
    {
        /// <summary>
        /// The delta time, in seconds, of the predicted physics step being simulated.
        /// </summary>
        public float TickedDeltaTime;
    }
    /// <summary>
    /// The base class for all Monobehaviours in need to access Ghost features.
    /// </summary>
    // TODO-release@CodeUXOptim We could potentially have code analyzers warning about missing partial on a GhostBehaviour, similar to partial on systems in entities. If we don't it might not be too bad, since users would still get compile errors telling them they need to add the partial keyword
    // TODO-release come back to this, we might not need this
    // [MultiplayerRoleRestricted]
    public abstract class GhostBehaviour : MonoBehaviour
    {
        /// <summary>
        /// Per ghost component, tracking all GhostBehaviours attached to this ghost
        /// This is here for performance reasons, to batch operations before updating PredictionUpdate
        /// </summary>
        internal struct GhostBehaviourTracking : IComponentData // using an IComponentData so we can do a batch get on all GhostBehaviourTracking (there's no query.ToBufferArray :( )
        {
            public NativeArray<GhostBehaviourTypeInfo> allBehaviourTypeInfo;
        }

        internal struct GhostBehaviourHasUpdate : IComponentData
        {
        }

        /*
        // TODO-next@prediction when working for new design for prediction: move this to an ADR
        Design notes on how to expose N4E's deltaTime. Note: this is where I'm at so far and don't need to solve this with this PR. We can come back to this in a second PR once we have backported things. We should also discuss potential breaking changes to NetworkTime when folks are back from vacation.

        // Context: as a GO user, I have
        Update()
        {
            Time.deltaTime;
            Time.time;
            // etc.
        }
        FixedUpdate()
        {
            Time.fixedDeltaTime;
            Time.fixedTime;
            // etc.
        }
        N4E side:
        Prediction needs its own deltaTime for each tick. It'll usually be 1/tickRate but will be adjusted by netcode depending on various conditions, so not constant and will change at runtime.
        We push and pop World.Time when in the prediction loop. So a user calling World.Time.deltaTime in a system in the prediction group would see a different deltaTime than a system in the normal SimulationSystemGroup.
        Other tick info is accessible from a singleton SystemAPI.GetSingleton<NetworkTime>();
        // Options:
        // 1. Netcode.Time.TickedDeltaTime. Accessed statically, but can be harder to discover? For binary world setup, NetcodeWorld could also have wrappers for those singletons. So you could call something like this.Ghost.World.TickedDeltaTime? As a user, since you're using binary world setup, you're already familiar with worlds and so know you should use the respective world versions of APIs instead of the static one?
        // 2. this.NetworkTime.deltaTime as a GhostBehaviour property (can't be accessed from non-GhostBehaviour).
        // 3. NetworkTime as a parameter to PredictionUpdate(NetworkTime time) (can't access it from Awake or Start)
        // 4. A combination of 1 and 3
        // 5. change the engine and allow setting Time.deltaTime. For the Prediction scope, this deltaTime would be overriden and reset back outside of this scope. This is close to N4E's flow, where entities allow "pushing and popping" time in a world (they don't use UnityEngine.Time.time, it's World.Time). This would be a big change in behaviour though. And is different from normal GameObject flow. Normal flow is to have a second deltaTime depending on context (FixedUpdate has Time.fixedDeltaTime)
        // 6. change the engine and create a new Time.tickedDeltaTime or Time.networkedDeltaTime (too bad we can't do static extension methods :( --> should be available with C# 14 ). If Netcode is an optional package, then offline users would have fields in their Time class that are useless. --> you could argue that's already the case for users not using physics and fixedDeltaTime.

         Should we just be engine side for 6.7? Why wait. --> being a core package already brings nice things like being able to have "InternalVisibleTo". Adding a core module is more finicky, according to Joel, we need to be careful about increasing build sizes if we introduce too much new unstrippable code. Entities are still adding module things piece by piece.
         */


        /// <summary>
        /// Override this to implement your own prediction logic.
        /// To access current predicted deltaTime, use <paramref name="context"/>.
        /// To access other time related information, use <see cref="Netcode.Time"/>.
        /// See "Introduction to Prediction" and other various articles in the manual for more details on prediction.
        /// </summary>
        /// <param name="context">Context for the predicted tick being simulated.</param>
        /// <remarks>
        /// With <see cref="NetcodeConfig.PartialTickMode.FullTicksOnly"/> this is only called on full ticks, like the rest of the <see cref="PredictedSimulationSystemGroup"/>.
        /// Visual smoothness between ticks is then handled by <see cref="BaseGhostSettings.FullTickSmoothing"/>, the same smoothing a single-world host uses.
        /// Enabling partial ticks project wide (<see cref="NetcodeConfig.PartialTickModeSelection"/>) also calls this on partial ticks (<see cref="NetworkTime.IsPartialTick"/>),
        /// with a <see cref="PredictionUpdateContext.TickedDeltaTime"/> that is a fraction of the tick.
        /// Full ticks only does not mean <see cref="PredictionUpdateContext.TickedDeltaTime"/> is constant: with prediction step batching
        /// (<see cref="ClientTickRate.MaxPredictionStepBatchSizeRepeatedTick"/>), rollback resimulation can batch multiple ticks
        /// into a single call, with a delta time that is a multiple of the simulation tick delta time.
        /// </remarks>
        // Internal Note: if we change the signature of this method, don't forget to update GhostBehaviourSortOrder, it has reflection logic that includes number of parameters and their types
        public virtual void PredictionUpdate(PredictionUpdateContext context) { } // TODO-next@domino after backport PRs: name could be TickedUpdate --> not consistent with PredictionSystemGroup for users that want to switch to ECS flows? Also not great for physics. TickedFixedUpdate? TickedPhysicsUpdate?

        /// <summary>
        /// Override this to implement predicted logic that interacts with predicted physics.
        /// </summary>
        /// <param name="context">Context for predicted physics.</param>
        // Internal Note: if we change the signature of this method, don't forget to update GhostBehaviourSortOrder, it has reflection logic that includes number of parameters and their types
        // TODO-next@domino like above, should update the name for this.
        public virtual void PredictionPhysicsUpdate(PredictionPhysicsUpdateContext context) { }

        /// <summary>
        /// Override this method to gather your inputs for prediction.
        /// </summary>
        /// <remarks>
        /// This runs in your frame from the <see cref="GhostInputSystemGroup"/> group.
        ///
        /// Declare your input as a <see cref="GhostInput{TInput}"/> field and follow its <see cref="GhostInput{TInput}.PrepareToCapture"/> /
        /// <see cref="GhostInput{TInput}.Capture"/> flow. See <see cref="GhostInput{TInput}"/> for the details.
        ///
        /// Here are some reasons why gathering inputs from this method is recommended:
        /// - This method will only get called on clients and on the ghosts the client owns, before the prediction loop. This ensures there's minimal latency between
        /// when an input is detected and the associated network command is sent to the server. It also helps reduce the potential for mispredictions.
        /// - Prediction will modify your inputs to adapt to the current tick it's simulating when rolling back and replaying. You can't gather inputs from prediction.
        /// - If your owner switches, that owner switch gets applied in a system executing before input gathering. If you try to update your inputs from Update()
        /// (which executes before all SimulationGroup systems), you'd get a value for GhostOwnerIsLocal that's not updated yet,
        /// but will be for prediction when it runs. Same for new spawns.
        /// - With forced input latency (<see cref="ClientTickRate.ForcedInputLatencyTicks"/>) or without partial ticks (<see cref="NetcodeConfig.PartialTickMode.FullTicksOnly"/>, the default),
        /// Netcode writes the latest input stored in the command buffer back into your input struct right before this method, so changes made outside of this method are overwritten.
        /// </remarks>
        /// <param name="context">Context for the input gathering of the current frame.</param>
        public virtual void PredictionGatherInput(PredictionGatherInputContext context) { }

        /// <summary>
        /// Access to the <see cref="Ghost"/> for this GhostBehaviour. Only valid after the object is fully spawned and initialized.
        /// This is the "bridge" between GameObject and entities and the main point of access for Netcode features.
        /// </summary>
        // GhostInstance isn't great, since there's a component named like this :(.
        // this way, from a GhostBehaviour, I would call this.Ghost.GhostId for example. "Adapter" doesn't sound "unified", it sounds like it's a "helper" class
        // and not a first class citizen. For GO users, that'll be their main point of access to Netcode features.
        [field: HideInInspector]
        [field: SerializeField]
        public GhostObject Ghost { get; private set; }

        private bool m_IsPrefab;

        /// <summary>
        /// Unity message that registers this behaviour with its <see cref="GhostObject"/>. Overrides must call the base implementation.
        /// </summary>
        public virtual void Awake()
        {
            // Components added by script will have Awake called before the prefab has a chance to register
            // This means components added in tests will run Awake before their Ghost is registered.
            // We need access to the Ghost to check if we're a Prefab or not.
            if (Ghost == null)
            {
                Ghost = GetComponentInParent<GhostObject>();

                if (Ghost == null || !Ghost.IsPrefab())
                {
                    // Log an error if there is no GhostObject attached to this GhostBehaviour or if Ghost was null on a non-prefab object (means it was never registered)
                    Debug.LogError($"Detected {nameof(GhostBehaviour)} that is not registered to a {nameof(GhostObject)}! Ensure this {nameof(GhostBehaviour)} has a root {nameof(GhostObject)} and that your GameObject is spawned from a prefab. {this.GetType().Name}", this);
                    return;
                }
            }

            m_IsPrefab = Ghost.IsPrefab();
            if (m_IsPrefab || Ghost.DelaySpawning)
            {
                return;
            }
            // TODO-release with entities integration, this shouldn't be needed anymore, the lifecycle would be controlled by the engine
            // Increments the ref-counter for the underlying entity, needs to be matched by a release in OnDestroy
            // This ensures the underlying entity isn't removed while this ghostBehaviour is active.
            AcquireEntityReference();
        }

        private bool m_EntityLinkInitialized;

        public virtual void OnDestroy()
        {
            if (m_IsPrefab || Ghost == null)
            {
                return;
            }
            if (Ghost.gameObject != gameObject && !Ghost.IsDestroying)
            {
                // TODO-MTT-15689 figure out how we want to handle this situation.
                Debug.LogWarning("Child object is being destroyed before related parent object. This might cause issues.", Ghost);
            }

            // Ensure the entity link is dropped.
            if (m_EntityLinkInitialized)
            {
                // TODO-release with entities integration, this shouldn't be needed anymore, the lifecycle would be controlled by the engine
                // Release this reference to the entity to decrement the underlying ref-counter.
                ReleaseEntityReference();
            }
        }

        private void AcquireEntityReference()
        {
            // TODO-release with entities integration, this shouldn't be needed anymore, the lifecycle would be controlled by the engine
            // Increments the ref-counter for the underlying entity, needs to be matched by a call to release the reference
            // This ensures the underlying entity isn't removed while this ghostBehaviour is active.
            m_EntityLinkInitialized = true;
            Ghost.InternalAcquireEntityReference();
        }

        private void ReleaseEntityReference()
        {
            TearDownRuntimeGameObject();
            Ghost.InternalReleaseEntityReference();
            m_EntityLinkInitialized = false;
        }

        /// <summary>
        /// Whether this ghost lives in a server world.
        /// </summary>
        public bool IsServer => Ghost.IsServer;

        /// <summary>
        /// Whether this ghost lives in a client world.
        /// </summary>
        public bool IsClient => Ghost.IsClient;

        // /// <summary>
        // /// Whether this ghost is on the client which owns it. False on server and on other clients.
        // /// </summary>
        // /// <returns></returns>
        // // TODO-next@inputImprovements after domino: switch to "CanWriteInput" and "CanReadInput" instead
        // public bool IsOnClientOwner => Ghost.HasOwner && IsClient && Ghost.OwnerNetworkId.Value == Netcode.Client.Connection.NetworkId.Value;
        // // TODO-next@inputImprovements why not just GhostOwnerIsLocal?? for the above ^^^

        /// <summary>
        /// Check to make sure you can write to your ghost's data. Should be true when on the authority (server) or when predicting on any client. This can be on your local owner client or on other clients predicting you.
        /// </summary>
        // this would be more dynamic if/when we have distributed authority
        // Note: if you update this logic, make sure to also update GhostField's Setter logic as well
        public bool CanWriteState => Ghost.CanWriteState;

        internal void InitializePrefabWithEntityComponents(GhostEntityMapping.EntityLink link, GhostObject ghost)
        {
            Ghost = ghost;

            var prefabEntity = link.Entity;
            var world = link.World;

            var typesFixedList = new FixedList128Bytes<ComponentType>();

            // ComponentTypeSet only supports 15 components, so we need to slice this up if we have more than this
            void AddBatchToPrefab()
            {
                if (typesFixedList.Length == 0) return;

                var compSet = new ComponentTypeSet(typesFixedList);
                world.EntityManager.AddComponent(prefabEntity, compSet);
            }

            foreach (var generatedType in GetComponentTypes())
            {
                if (generatedType == default) continue;
                typesFixedList.Add(generatedType);
                if (typesFixedList.Length == 15)
                {
                    AddBatchToPrefab();
                    typesFixedList.Clear();
                }
            }

            // add the last batch of components
            AddBatchToPrefab();
        }

        #region source generated

        /// <summary>
        /// Returns the ECS component types backing this behaviour's ghost data. Overridden by source generators.
        /// </summary>
        /// <returns>The component types to add to the ghost entity.</returns>
        protected virtual IEnumerable<ComponentType> GetComponentTypes()
        {
            return Array.Empty<ComponentType>();
        }

        /// <summary>
        /// Links this behaviour's ghost data to the runtime entity. Overridden by source generators.
        /// </summary>
        /// <param name="withInitialValue">Whether to apply the serialized initial values to the entity components.</param>
        protected virtual void InitializeRuntimeGameObject(bool withInitialValue) { }

        /// <summary>
        /// Unlinks this behaviour's ghost data from the runtime entity. Overridden by source generators.
        /// </summary>
        protected virtual void TearDownRuntimeGameObject() { }

        #endregion // source generated

        internal void InitializeRuntime(bool withInitialValue) // needed since "protected internal" is weird with source gen and InternalVisibleTo
        {
            InitializeRuntimeGameObject(withInitialValue);
        }

        internal IEnumerable<ComponentType> GetComponentTypesInternal()
        {
            return GetComponentTypes();
        }

        #region spawning
        /// <summary>
        /// Invoked when the <see cref="GhostObject"/> gets spawned, the related <see cref="Entity"/> is linked, and the Network has finished being set-up.
        /// </summary>
        /// <remarks>
        /// Invoked before this <see cref="GhostBehaviour"/>'s <see cref="Awake"/>: the <see cref="GhostObject"/> spawns the ghost from its own Awake, which runs first.
        /// When <see cref="GhostObject.DelaySpawning"/> is set to true, <see cref="OnGhostSpawn"/> will be invoked when <see cref="GhostObject.Spawn"/> is called.
        /// <see cref="GhostObject.GhostId"/> is already assigned here, except for client predicted spawns.
        /// </remarks>
        public virtual void OnGhostSpawn() { }

        /// <summary>
        /// Invoked when the <see cref="GhostObject"/> gets despawned or destroyed. This method runs both client and server side.
        /// </summary>
        public virtual void OnGhostDespawn() { }

        /// <summary>
        /// Internal version of <see cref="OnGhostSpawn"/>. Ensures user code doesn't block execution of internal code.
        /// </summary>
        internal virtual void InternalOnGhostSpawn() { }

        /// <summary>
        /// Internal version of <see cref="OnGhostDespawn"/>. Ensures user code doesn't block execution of internal code.
        /// </summary>
        internal virtual void InternalOnGhostDespawn() { }

        /// <summary>
        /// Official place where this GhostBehaviour is initialized.
        /// Runs internal initialization (incrementing the ref-counter to the underlying entity)
        /// Also handles invoking <see cref="OnGhostSpawn"/>.
        /// </summary>
        internal void InternalSpawn()
        {
            if (Ghost.DelaySpawning)
            {
                AcquireEntityReference();
            }

            InternalOnGhostSpawn();
            try
            {
                OnGhostSpawn();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// <summary>
        /// Runs internal teardown (decrementing the ref-counter to the underlying entity)
        /// Also handles invoking <see cref="OnGhostDespawn"/>.
        /// </summary>
        internal void InternalDespawn()
        {
            InternalOnGhostDespawn();
            try
            {
                OnGhostDespawn();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            // If we're delayed spawning, drop the entity link here.
            // Without delayed spawning, we want the GhostFields to still be accessible in OnDestroy, so drop the reference there.
            if (Ghost.DelaySpawning)
            {
                // TODO-release with entities integration, this shouldn't be needed anymore, the lifecycle would be controlled by the engine
                // Release this reference to the entity to decrement the underlying ref-counter.
                ReleaseEntityReference();
            }
        }
        #endregion // spawning

        #region source generation call through functions
        /// <summary>
        /// Initializes the given GhostField. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The unmanaged value type of the field.</typeparam>
        /// <param name="field">The field to initialize.</param>
        /// <param name="type">The generated component type backing the field.</param>
        /// <param name="withInitialValue">determines if Initialization should use the serialized InitialValue</param>
        protected void InitializeGhostField<T>(ref GhostField<T> field, ComponentType type, bool withInitialValue)
            where T : unmanaged => field.Initialize(Ghost.World, Ghost.Entity, type, withInitialValue);
        /// <summary>
        /// Initializes the given GhostComponentRef. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The component type referenced.</typeparam>
        /// <param name="field">The component reference to initialize.</param>
        /// <param name="withInitialValue">determines if Initialization should use the serialized InitialValue</param>
        protected void InitializeComponentRef<T>(ref GhostComponentRef<T> field, bool withInitialValue)
            where T : unmanaged, IComponentData => field.Initialize(Ghost.World, Ghost.Entity, withInitialValue);
        /// <summary>
        /// Initializes the given GhostInput. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The input component type.</typeparam>
        /// <param name="field">The input to initialize.</param>
        /// <param name="withInitialValue">determines if Initialization should use the serialized InitialValue</param>
        protected void InitializeGhostInput<T>(ref GhostInput<T> field, bool withInitialValue)
            where T : unmanaged, IInputComponentData => field.Initialize(Ghost.World, Ghost.Entity, withInitialValue);
        /// <summary>
        /// Tears down the given GhostField. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The unmanaged value type of the field.</typeparam>
        /// <param name="field">The field to tear down.</param>
        protected void TearDownGhostField<T>(ref GhostField<T> field)
            where T : unmanaged => field.TearDown();
        /// <summary>
        /// Tears down the given GhostComponentRef. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The component type referenced.</typeparam>
        /// <param name="field">The component reference to tear down.</param>
        protected void TearDownComponentRef<T>(ref GhostComponentRef<T> field)
            where T : unmanaged, IComponentData => field.TearDown();
        /// <summary>
        /// Tears down the given GhostInput. This is called by source generators and shouldn't be called manually
        /// </summary>
        /// <typeparam name="T">The input component type.</typeparam>
        /// <param name="field">The input to tear down.</param>
        protected void TearDownGhostInput<T>(ref GhostInput<T> field)
            where T : unmanaged, IInputComponentData => field.TearDown();
        #endregion // source generator call-through functions
    }
}
