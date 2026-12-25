using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

namespace Unity.Netcode
{
    /// <summary>
    /// Component used to enable predicted physics automatic world changing(<see cref="PredictedPhysicsNonGhostWorld"/>) and lag compensation (<see cref="EnableLagCompensation"/>) and
    /// tweak their settings.
    /// At conversion time, a singleton entity is added to the scene/subscene if either one of, or both of the features are enabled, and
    /// the <see cref="PredictedPhysicsNonGhostWorld"/>, <see cref="EnableLagCompensation"/> components are automatically added to it based on these settings.
    /// </summary>
    [DisallowMultipleComponent]
    [HelpURL(Authoring.HelpURLs.NetCodePhysicsConfig)]
    [AddComponentMenu("Multiplayer/Netcode Physics Config", 4)]
    public sealed class NetcodePhysicsConfig : MonoBehaviour
    {
        /// <summary>
        /// Configure how the PhysicsSystemGroup should update inside the <see cref="PredictedFixedStepSimulationSystemGroup"/>, for both Unity Physics and GameObject physics.
        /// By default, this option is set to <see cref="PhysicGroupRunMode.InheritOrAuto"/>, which doesn't override the project-wide <see cref="NetcodeConfig.PhysicsRunMode"/>.
        /// Any other value overrides it for the scene this config is baked into.
        /// </summary>
        /// <remarks>
        /// For the client, in particular, physics can update only if the prediction loop runs. The prediction loop runs once the client has a valid server tick,
        /// unless the deprecated <see cref="ClientTickRate.PredictionLoopUpdateMode"/> is set to <see cref="PredictionLoopUpdateMode.RequirePredictedGhost"/>, which also requires predicted ghosts to be present.
        /// Use <see cref="PhysicGroupRunMode.UserControlled"/> to stop netcode from stepping physics (and from changing <c>Physics.simulationMode</c>) altogether.
        /// </remarks>
        [Tooltip("Configure how the PhysicsSystemGroup should update inside the <b>PredictedFixedStepSimulationSystemGroup</b>, for both Unity Physics and GameObject physics.\nBy default, this option is set to <b>PhysicGroupRunMode.InheritOrAuto</b>, which doesn't override the project-wide <b>NetcodeConfig.PhysicsRunMode</b>. Any other value overrides it for this scene.\n\n<b>For the client, in particular, physics can update only if the prediction loop runs.</b> The prediction loop runs once the client has a valid server tick, unless the deprecated <b>ClientTickRate.PredictionLoopUpdateMode</b> is set to <b>RequirePredictedGhost</b>, which also requires predicted ghosts to be present.\n\nUse <b>PhysicGroupRunMode.UserControlled</b> to stop netcode from stepping physics (and from changing Physics.simulationMode) altogether.")]
        public PhysicGroupRunMode PhysicGroupRunMode = PhysicGroupRunMode.InheritOrAuto;
        /// <summary>
        /// Set to true to enable the use of the LagCompensation system. Server and Client will start recording the physics world state in the PhysicsWorldHistory buffer,
        /// which size can be further configured for by changing the ServerHistorySize and ClientHistorySize properties.
        /// </summary>
        [Tooltip("Enable/Disable the LagCompensation system. Server and Client will start recording the physics world state in the PhysicsWorldHistory buffer")]
        public bool EnableLagCompensation;
        /// <inheritdoc cref="LagCompensationConfig.ServerHistorySize"/>
        [Tooltip("The number of physics world states that are backed up on the server. This cannot be more than the maximum capacity (32), and must be a power of two.\n\nLeaving it at zero will give you the default value (16).")]
        public int ServerHistorySize;
        /// <inheritdoc cref="LagCompensationConfig.ClientHistorySize"/>
        [Tooltip("The number of physics world states that are backed up on the client. This cannot be more than the maximum capacity (32), and must be a power of two.\n\nThe default value is 1, but setting it to 0 will disable recording the physics history on the client, reducing CPU and memory consumption.")]
        public int ClientHistorySize = 1;

        /// <summary>
        /// When using predicted physics all dynamic physics objects in the main physics world on the client
        /// must be ghosts. Setting this will move any non-ghost in the default physics world to another world.
        /// </summary>
        [Tooltip("The physics world index to use for all dynamic physics objects which are not ghosts.")]
        public uint ClientNonGhostWorldIndex = 0;

        /// <inheritdoc cref="LagCompensationConfig.DeepCopyDynamicColliders"/>
        [Tooltip("Denotes whether or not Netcode will deep copy dynamic colliders into the Lag Compensation CollisionWorld ring buffer used for Lag Compensation.\n\nRecommendation & Default: True.\n\nEnable this if you get exceptions when querying since-destroyed entities.")]
        public bool DeepCopyDynamicColliders = true;

        /// <inheritdoc cref="LagCompensationConfig.DeepCopyStaticColliders"/>
        [Tooltip("Denotes whether or not Netcode will deep copy static colliders into the Lag Compensation CollisionWorld ring buffer used for Lag Compensation.\n\nEnable if you need perfectly accurate lag compensation query results with static colliders, which is typically only necessary if they occasionally change.\n\nRecommendation & Default: False.\n\nInstead: Run two queries - one against static geometry - then another against the dynamic entities in the historic buffer.")]
        public bool DeepCopyStaticColliders;
    }

    class NetCodePhysicsConfigBaker : Baker<NetcodePhysicsConfig>
    {
        public override void Bake(NetcodePhysicsConfig authoring)
        {
            var entity = GetEntity(TransformUsageFlags.Dynamic);
            if (authoring.EnableLagCompensation)
            {
                AddComponent(entity, new LagCompensationConfig
                {
                    ServerHistorySize = authoring.ServerHistorySize,
                    ClientHistorySize = authoring.ClientHistorySize,
                    DeepCopyStaticColliders = authoring.DeepCopyStaticColliders,
                    DeepCopyDynamicColliders = authoring.DeepCopyDynamicColliders,
                });
            }
#pragma warning disable CS0618
            var overridesProjectRunMode = authoring.PhysicGroupRunMode is not (PhysicGroupRunMode.InheritOrAuto or PhysicGroupRunMode.LagCompensationEnabledOrKinematicGhosts);
#pragma warning restore CS0618
            if (overridesProjectRunMode)
            {
                AddComponent(entity, new PhysicsGroupConfig()
                {
                    PhysicsRunMode = authoring.PhysicGroupRunMode
                });
            }
            if (authoring.ClientNonGhostWorldIndex != 0)
                AddComponent(entity, new PredictedPhysicsNonGhostWorld{Value = authoring.ClientNonGhostWorldIndex});
        }
    }
}
