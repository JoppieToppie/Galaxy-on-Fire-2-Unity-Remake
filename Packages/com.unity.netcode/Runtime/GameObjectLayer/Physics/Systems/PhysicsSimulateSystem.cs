#if UNITY_EDITOR && !NETCODE_NDEBUG
#define NETCODE_DEBUG
#endif

using System.IO;
using Unity.Collections;
using Unity.Entities;
using Unity.Netcode.PhysicsInternalAccess;
using Unity.Netcode.NetcodeTime;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using Unity.Transforms;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace Unity.Netcode
{
    /// <summary>
    /// Decides each frame whether netcode steps GameObject physics, per <see cref="PhysicGroupRunMode"/>, and holds <see cref="Physics.simulationMode"/> while it does.
    /// Updates outside the prediction loop, so that the mode is handed back even when the prediction loop stops running.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(GhostSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(GhostGameObjectSystemGroup))]
    [CreateAfter(typeof(NetDebugSystem))]
    internal partial class GameObjectPhysicsRunModeSystem : SystemBase
    {
        /// <summary>Number of worlds holding the project-wide <see cref="Physics.simulationMode"/> override.</summary>
        [NoAutoStaticsCleanup]
        static int s_SimulationModeOwnerCount;
        /// <summary>The <see cref="Physics.simulationMode"/> to hand back once the last owning world releases it.</summary>
        [NoAutoStaticsCleanup]
        static SimulationMode s_SimulationModeBeforeTakeover;

        /// <summary>Whether netcode steps GameObject physics this frame.</summary>
        internal bool ShouldRun { get; private set; }

        bool m_OwnsSimulationMode;
#if NETCODE_DEBUG
        bool m_DidValidateNonGhostRigidbodies;
        /// <summary>Whether the <see cref="PhysicGroupRunMode.UserControlled"/> check below already fired for this world.</summary>
        bool m_DidValidateUserControlledRigidbodies;
        /// <summary>A query for the <c>GhostRigidbody</c> ghosts in this world.</summary>
        EntityQuery m_RigidbodyQuery;
#endif
        EntityQuery m_PhysicsGroupConfigQuery;

        protected override void OnCreate()
        {
            m_PhysicsGroupConfigQuery = World.EntityManager.CreateEntityQuery(typeof(PhysicsGroupConfig));
#if NETCODE_DEBUG
            m_RigidbodyQuery = World.EntityManager.CreateEntityQuery(typeof(GhostRigidbodyGameObjectTracker));
#endif
        }

        protected override void OnUpdate()
        {
            ShouldRun = PhysicsGroupConfig.ResolveRunMode(m_PhysicsGroupConfigQuery) != PhysicGroupRunMode.UserControlled;

            if (ShouldRun && GameObjectPhysicsSimulateSystem.GetPhysicsSceneCallback == null)
                AcquireSimulationMode();
            else
                ReleaseSimulationMode();

#if NETCODE_DEBUG
            // Once the first GhostRigidbody ghost exists: at world creation the scenes it shares the default physics scene with usually haven't loaded yet.
            if (ShouldRun && !m_DidValidateNonGhostRigidbodies && World.IsClient() && !World.IsHost() && !m_RigidbodyQuery.IsEmptyIgnoreFilter)
            {
                m_DidValidateNonGhostRigidbodies = true;
                ValidateNoNonGhostDynamicRigidbodies();
            }

            // Mirror of the above for UserControlled: a GhostRigidbody only predicts if physics steps inside the prediction loop, which the engine's auto-simulation never does.
            if (!ShouldRun && !m_DidValidateUserControlledRigidbodies && !m_RigidbodyQuery.IsEmptyIgnoreFilter && Physics.simulationMode != SimulationMode.Script)
            {
                m_DidValidateUserControlledRigidbodies = true;
                SystemAPI.GetSingleton<NetDebug>().LogError($"[{World.Name}] [Predicted GameObject Physics] PhysicGroupRunMode.UserControlled is set, but GhostRigidbody ghosts exist and Physics.simulationMode is {Physics.simulationMode}. Nothing steps physics inside the prediction loop, so they're stepped out of sync with the ticks and never re-simulated on rollback. Set NetcodeConfig.PhysicsRunMode to AlwaysRun, or set Physics.simulationMode to Script and step the physics scene yourself from GhostBehaviour.PredictionUpdate.");
            }
#endif
        }

        protected override void OnDestroy()
        {
            ReleaseSimulationMode();
        }

        /// <summary>
        /// Switches <see cref="Physics.simulationMode"/> to <see cref="SimulationMode.Script"/>, as Unity can't manually step a physics scene that it also auto-simulates.
        /// </summary>
        void AcquireSimulationMode()
        {
            if (m_OwnsSimulationMode)
                return;
            m_OwnsSimulationMode = true;
            if (s_SimulationModeOwnerCount++ > 0)
                return;

            s_SimulationModeBeforeTakeover = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
        }

        /// <summary>
        /// Hands <see cref="Physics.simulationMode"/> back once no world runs GameObject physics anymore.
        /// </summary>
        void ReleaseSimulationMode()
        {
            if (!m_OwnsSimulationMode)
                return;
            m_OwnsSimulationMode = false;
            Debug.Assert(s_SimulationModeOwnerCount > 0, "Physics.simulationMode released by more worlds than acquired it");
            if (--s_SimulationModeOwnerCount > 0)
                return;
            // Leave it alone if user code changed it while we owned it.
            if (Physics.simulationMode == SimulationMode.Script)
                Physics.simulationMode = s_SimulationModeBeforeTakeover;
        }

#if NETCODE_DEBUG
        /// <summary>
        /// Clients re-simulate the default physics scene on every prediction rollback, which non-ghost dynamic rigidbodies can't be rolled back for.
        /// GameObject equivalent of the Unity Physics PredictedPhysicsValidationSystem.
        /// </summary>
        void ValidateNoNonGhostDynamicRigidbodies()
        {
            var offenders = new System.Collections.Generic.List<string>();
            foreach (var rigidbody in Object.FindObjectsByType<Rigidbody>())
            {
                if (!rigidbody.isKinematic && rigidbody.gameObject.scene.GetPhysicsScene() == Physics.defaultPhysicsScene && !rigidbody.TryGetComponent<GhostRigidbody>(out _))
                    offenders.Add(rigidbody.name);
            }

            if (offenders.Count == 0)
                return;

            FixedString4096Bytes error = $"[{World.Name}] [Predicted GameObject Physics] The default physics scene contains {offenders.Count} dynamic Rigidbodies without a GhostRigidbody, which is not supported: prediction rollback re-simulates them multiple times per tick. Move client-only physics to a scene created with LocalPhysicsMode.Physics3D:";
            foreach (var offender in offenders)
            {
                var line = new FixedString512Bytes();
                FixedStringMethods.CopyFromTruncated(ref line, $"\n- {offender}");
                if (error.Append(line) == FormatError.Overflow)
                    break;
            }
            SystemAPI.GetSingleton<NetDebug>().LogError(error);
        }
#endif
    }

    /// <summary>
    /// System in charge of doing the main netcode tick driven physics step.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup))]
    [CreateAfter(typeof(NetDebugSystem))]
    [CreateAfter(typeof(GameObjectPhysicsRunModeSystem))]
    internal partial class GameObjectPhysicsSimulateSystem : SystemBase
    {
        ProfilerMarker m_PredictMarker = new ProfilerMarker($"{nameof(GameObjectPhysicsSimulateSystem)}.Predict");

        internal delegate PhysicsScene GetPhysicsSceneToSimulateDelegate(World forWorld);
        [AutoStaticsCleanup]
        internal static GetPhysicsSceneToSimulateDelegate GetPhysicsSceneCallback;

        GameObjectPhysicsRunModeSystem m_RunModeSystem;
        EntityQuery m_RigidbodyQuery;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_RunModeSystem = World.GetExistingSystemManaged<GameObjectPhysicsRunModeSystem>();
            m_RigidbodyQuery = World.EntityManager.CreateEntityQuery(typeof(GhostRigidbodyData), typeof(GhostRigidbodyGameObjectTracker));
#if UNITY_EDITOR
            var netDebug = SystemAPI.GetSingleton<NetDebug>();
            // Those logs should only appear if log level is set to max noise level (debug). These are useful warnings/guidance when debugging issues with netcode.
            if (GetSolverType() != 0 && netDebug.LogLevel <= NetDebug.LogLevelType.Debug)
                netDebug.LogWarning("[Netcode Debug] [Predicted GameObject Physics] The solver type Temporal Gauss Seidel usually doesn't produce deterministic enough results for prediction. Please update your solver type in your project settings.");
            if (!GetIsDeterminism() && netDebug.LogLevel <= NetDebug.LogLevelType.Debug)
                netDebug.LogWarning("[Netcode Debug] [Predicted GameObject Physics] Enhanced Determinism is set to false in your physics settings. It's recommended to set it to true in a predicted netcode context.");
#endif
        }

        protected override void OnUpdate()
        {
            if (!m_RunModeSystem.ShouldRun)
                return;
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;

            using var _ = m_PredictMarker.Auto();

            var deltaTime = SystemAPI.Time.DeltaTime;

            // SetAutoWakeInternal is set to false client side in PredictedGhostPrepareRigidbodySystem, but we need to set it server side too because the SyncTransform below can wake things up.
            // However, we want server side moved transforms to wake up as normal.
            // The transform move must affect sleep status, but only if the transform was changed by user code.

            // This needs to happen before we reenable AutoWake on each rigidbody
            // GO to RB
            {
                // TODO-next@physicsPerf there's some jobs overhead here... would be great if we had some APIs engine side to force schedule those jobs, there's idle time right now
                // TODO-next@physicsPerf we should check if a Rigidbody is active and just skip applying changes to it if there's no need for it.

                // Now apply transform changes from PredictionPhysicsUpdate to the RB. Any changes coming from the network have already been applied in PredictedGhostPrepareRigidbodySystem.
                using var rbTrackers = m_RigidbodyQuery.ToComponentDataArray<GhostRigidbodyGameObjectTracker>(Allocator.Temp);
                for (int i = 0; i < rbTrackers.Length; i++)
                {
                    Rigidbody rb = rbTrackers[i].Rigidbody.Value;
                    rb.gameObject.transform.GetPositionAndRotation(out var transformPos, out var transformRot);
                    // Need to use Quaternion's != operator as it has an epsilon. Transform's rotation setters are not idempotent (it normalizes on set).
                    // If you do this.transform.rotation = this.transform.rotation a few times with any initial value that's not the default, you'll get drift
                    // TransformRef will have an API to set rotation without normalizing, but for now using a small epsilon to counter this.
                    // position should be fine without epsilon so using Equals instead.
                    rb.SetAutoWakeInternal(!rb.position.Equals(transformPos) || rb.rotation != (transformRot));
                    // zero moves still need to be applied client/server side the same way for determinism purposes.
                    rb.Move(transformPos, transformRot);
                }

                // TODO-next@physicsPerf, looks like doing this is different from SyncTransform. That's why tests keep passing when they shouldn't. Using this for now and will use Physics.SyncTransform once it's fixed. Make sure to come back to tests with multiple worlds, they will need to be adapted to sync individual worlds
                // Physics.SyncTransforms(); // assumes auto sync transform is set to false (set in prefixedupdate)

                //TODO-next@physicsPerf since we control inputs, we could detect if there's zero inputs and zero user side logic that could influence the sim and then just skip transform syncing in those ticks?
            }


            // SetAutoWakeInternal needs to be true for the remainder of the frame so that objects are woken appropriately when they're moved server side in the editor scene view.
            foreach (var (data, goTracker, ghostTransformData) in SystemAPI.Query<GhostRigidbodyData, GhostRigidbodyGameObjectTracker, LocalTransform>())
            {
                Rigidbody rigidbody = goTracker.Rigidbody.Value;
                rigidbody.SetAutoWakeInternal(true);
            }

            StepScene(World, deltaTime);
        }

        /// <summary>
        /// Steps the physics scene of <paramref name="world"/> once.
        /// </summary>
        /// <param name="world">The world to step the physics scene for.</param>
        /// <param name="deltaTime">The step duration, in seconds.</param>
        internal static void StepScene(World world, float deltaTime)
        {
            PhysicsScene currentScene;
            if (GetPhysicsSceneCallback == null)
            {
                currentScene = Physics.defaultPhysicsScene;
            }
            else
            {
                // useful for tests when running with binary world (so one scene per world). Internal right now, but could be useful for binary world setup for users in the future as well
                currentScene = GetPhysicsSceneCallback(world);
            }

            currentScene.RunSimulationStages(deltaTime, SimulationStage.PrepareSimulation, SimulationOption.None); // TODO-release@physics this could be skipped if users can tell us "I'm not touching anything this tick"
            currentScene.RunSimulationStages(deltaTime, SimulationStage.RunSimulation, SimulationOption.None);
            currentScene.RunSimulationStages(deltaTime, SimulationStage.PublishSimulationResults, SimulationOption.None); // TODO-release@physics can skip this? or at least the publishing of contact events? If we make this optional, this could help skip some of the sim cost.
        }

#if UNITY_EDITOR
        const string k_SolverTypePropertyKey = "m_SolverType";
        const string k_DeterminismPropertyKey = "m_EnableEnhancedDeterminism";

        static SerializedObject GetPhysicsSettings()
        {
            var found = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
            if (found == null || found.Length == 0)
                return null;

            return new SerializedObject(found[0]);
        }
        /// <summary>
        /// Since there's no API to get this, reading it ourselves to validate at the recommendation of @Alexandru
        /// </summary>
        /// <returns>0 for Projected Gauss Seidel and 1 for Temporal Gauss Seidel</returns>
        internal static int GetSolverType()
        {
            var serializedObject = GetPhysicsSettings();
            if (serializedObject == null)
            {
                Debug.LogWarning("couldn't find physics settings, defaulting to 0 for solver type check.");
                return 0;
            }
            var solverType = serializedObject.FindProperty(k_SolverTypePropertyKey);
            return solverType.intValue;
        }

        /// <summary>
        /// Gets the setting for physics determinism. Note that this only gets the setting, not whether any active Physics World (scene) had it enabled when they themselves were created. A discrepancy can happen if you set that setting after scene creation.
        /// </summary>
        /// <returns></returns>
        internal static bool GetIsDeterminism()
        {
            var serializedObject = GetPhysicsSettings();
            if (serializedObject == null)
            {
                Debug.LogWarning("couldn't find physics settings, defaulting to false for determinism check.");
                return false;
            }

            var determinismEnabled = serializedObject.FindProperty(k_DeterminismPropertyKey);
            return determinismEnabled.boolValue;
        }

        /// <summary>
        /// Saves on disk the determinism setting in physics. This needs to happen before the target Physics World is created (so before scene creation)
        /// </summary>
        /// <param name="value"></param>
        /// <exception cref="FileNotFoundException"></exception>
        internal static void SetDeterminism(bool value)
        {
            var serializedObject = GetPhysicsSettings();
            if (serializedObject == null)
            {
                throw new FileNotFoundException("Couldn't find physics settings to set determinism checkbox");
            }
            var determinismEnabled = serializedObject.FindProperty(k_DeterminismPropertyKey);
            determinismEnabled.boolValue = value;
            serializedObject.ApplyModifiedProperties();
        }
#endif
    }

    /// <summary>
    /// Steps GameObject physics at the simulation tick rate on frames where the client prediction loop doesn't (for example, while connecting), so that PhysX keeps ticking while netcode controls it.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(PredictedSimulationSystemGroup))]
    [CreateAfter(typeof(GameObjectPhysicsRunModeSystem))]
    internal partial class GameObjectPhysicsOutsidePredictionStepSystem : SystemBase
    {
        /// <summary>The system deciding whether netcode steps GameObject physics.</summary>
        GameObjectPhysicsRunModeSystem m_RunModeSystem;
        /// <summary>Time not yet stepped, in seconds.</summary>
        float m_AccumulatedTime;

        /// <inheritdoc/>
        protected override void OnCreate()
        {
            m_RunModeSystem = World.GetExistingSystemManaged<GameObjectPhysicsRunModeSystem>();
        }

        /// <inheritdoc/>
        protected override void OnUpdate()
        {
            // PredictedTickIndex is zeroed when the prediction loop is evaluated and counts its iterations, so it's non-zero exactly on frames where the loop ran.
            var predictionLoopRan = SystemAPI.GetSingleton<NetworkTime>().PredictedTickIndex > 0;
            if (!m_RunModeSystem.ShouldRun || predictionLoopRan)
            {
                m_AccumulatedTime = 0;
                return;
            }

            SystemAPI.TryGetSingleton<ClientServerTickRate>(out var tickRate);
            tickRate.ResolveDefaults();
            var timeStep = tickRate.SimulationFixedTimeStep;
            m_AccumulatedTime += SystemAPI.Time.DeltaTime;
            while (m_AccumulatedTime >= timeStep)
            {
                GameObjectPhysicsSimulateSystem.StepScene(World, timeStep);
                m_AccumulatedTime -= timeStep;
            }
        }
    }
}
