using System;
using Unity.Entities;
using Unity.Netcode.NetcodeTime;
using UnityEngine.Scripting.APIUpdating;

namespace Unity.Netcode
{
    /// <summary>
    /// When netcode steps physics, for both Unity Physics (the <c>PhysicsSystemGroup</c>) and GameObject physics (the default physics scene).
    /// </summary>
    /// <remarks>
    /// Unity Physics steps inside the <see cref="PredictedFixedStepSimulationSystemGroup"/>, on every prediction tick. On clients, the prediction loop runs once the client has a valid server tick.
    /// <br/>
    /// For GameObject physics, every value except <see cref="UserControlled"/> means that, while any client or server world exists, netcode sets <c>Physics.simulationMode</c> to <c>SimulationMode.Script</c> and steps the default physics scene every full tick, whether or not any rigidbodies exist. It steps inside the prediction loop, so that rollback re-simulates predicted <c>GhostRigidbody</c> ghosts. On clients, when the prediction loop doesn't run (for example, while connecting), netcode steps it at the simulation tick rate instead. Netcode restores the previous <c>Physics.simulationMode</c> once the last client or server world is destroyed.
    /// </remarks>
    [MovedFrom(true, "Unity.NetCode", "Unity.NetCode.Physics")]
    public enum PhysicGroupRunMode
    {
        /// <summary>
        /// Deprecated, now the same as <see cref="AlwaysRun"/>. Formerly the default: the <c>PhysicsSystemGroup</c> only ran while entities with
        /// <see cref="PredictedGhost"/> and <c>PhysicsVelocity</c> existed, or, with lag compensation enabled, only when <see cref="NetworkTime.IsFirstTimeFullyPredictingTick"/> was true.
        /// Once every predicted ghost had been destroyed, the collision world went stale, and the entity and collider blob references in its last broadphase could be invalidated.
        /// </summary>
        [Obsolete("Unity Physics now steps on every prediction tick, so this is the same as AlwaysRun. (UnityUpgradable) -> AlwaysRun", false)]
        LagCompensationEnabledOrKinematicGhosts = 0,
        /// <summary>
        /// Deprecated, now the same as <see cref="AlwaysRun"/>. Formerly a more relaxed option: the <c>PhysicsSystemGroup</c> only ran while entities with
        /// <c>PhysicsVelocity</c> or <c>PhysicsCollider</c> existed, or, with lag compensation enabled, only when <see cref="NetworkTime.IsFirstTimeFullyPredictingTick"/> was true.
        /// </summary>
        [Obsolete("Unity Physics now steps on every prediction tick, so this is the same as AlwaysRun. (UnityUpgradable) -> AlwaysRun", false)]
        LagCompensationEnabledOrAnyPhysicsEntities = 1,
        /// <summary>
        /// The default. Physics steps on every prediction tick, whether or not any physics entities exist.
        /// </summary>
        AlwaysRun = 2,
        /// <summary>
        /// On a <c>NetcodePhysicsConfig</c>, uses <see cref="NetcodeConfig.PhysicsRunMode"/>. On the <see cref="NetcodeConfig"/>, uses <see cref="AlwaysRun"/>.
        /// </summary>
        InheritOrAuto = 3,
        /// <summary>
        /// Netcode never steps physics. The Unity Physics systems stay in the <c>FixedStepSimulationSystemGroup</c>, and netcode never changes <c>Physics.simulationMode</c>.
        /// </summary>
        /// <remarks>
        /// Use this either to step physics inside the prediction loop yourself, or to leave physics to the engine because something else owns it (for example, Rigidbodies driven by another networking solution, which keep simulating on <c>FixedUpdate</c>).
        /// <br/>
        /// Predicted physics ghosts only work with the first: rollback can only re-simulate them if physics steps once per predicted tick (for example, by moving the <c>PhysicsSystemGroup</c> into the <see cref="PredictedFixedStepSimulationSystemGroup"/>, or by calling <c>PhysicsScene.Simulate</c> from a <c>GhostBehaviour.PredictionUpdate</c> with <c>Physics.simulationMode</c> set to <c>SimulationMode.Script</c>). A <c>GhostRigidbody</c> in a project that leaves <c>Physics.simulationMode</c> on <c>FixedUpdate</c> is stepped out of sync with the ticks, and never re-simulated on rollback. In the Editor, netcode logs an error when it detects this.
        /// <br/>
        /// For Unity Physics, switching to this mode is only supported before netcode moves the physics systems, which it does as soon as the run mode is anything else.
        /// </remarks>
        UserControlled = 4,
    }

    /// <summary>
    /// Singleton component that allows users to configure whether or not physics runs inside the prediction loop.
    /// Overrides <see cref="NetcodeConfig.PhysicsRunMode"/> when present.
    /// </summary>
    internal struct PhysicsGroupConfig : IComponentData
    {
        /// <summary>
        /// Denotes whether or not the physics group should run, even if predicted ghosts are not present in the world.
        /// </summary>
        public PhysicGroupRunMode PhysicsRunMode;

        /// <summary>
        /// Resolves the effective run mode: the <see cref="PhysicsGroupConfig"/> singleton if present, else <see cref="NetcodeConfig.PhysicsRunMode"/>.
        /// </summary>
        /// <param name="physicsGroupConfigQuery">A query for the <see cref="PhysicsGroupConfig"/> singleton.</param>
        /// <returns><see cref="PhysicGroupRunMode.UserControlled"/> or <see cref="PhysicGroupRunMode.AlwaysRun"/>.</returns>
        internal static PhysicGroupRunMode ResolveRunMode(EntityQuery physicsGroupConfigQuery)
        {
            if (!physicsGroupConfigQuery.TryGetSingleton(out PhysicsGroupConfig config) || config.PhysicsRunMode == PhysicGroupRunMode.InheritOrAuto)
            {
                var projectConfig = NetcodeConfig.Global;
                config.PhysicsRunMode = projectConfig ? projectConfig.PhysicsRunMode : PhysicGroupRunMode.AlwaysRun;
            }
            return config.PhysicsRunMode == PhysicGroupRunMode.UserControlled ? PhysicGroupRunMode.UserControlled : PhysicGroupRunMode.AlwaysRun;
        }

    }
}
