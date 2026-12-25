#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using Unity.Entities;
using Unity.Mathematics;
using Unity.U2D.Physics;
using UnityEngine;

namespace Unity.Netcode
{
    /// <summary>
    /// The replicated simulation state of a predicted PhysicsCore2D ghost body.
    /// </summary>
    /// <remarks>
    /// Netcode adds this component via <see cref="GhostPhysicsCore2DBody"/>, sends it only to clients that predict
    /// the ghost, and writes it back to the <see cref="PhysicsBody"/> attached with
    /// <see cref="GhostPhysicsCore2DBody.AttachBody"/> on every rollback. Position and rotation replicate through the
    /// ghost's transform. This is the default variant, with velocities quantized to 0.001. To replicate them at full
    /// precision, select the <see cref="GhostPhysicsCore2DBodyDataMaxPrecision"/> variant.
    /// </remarks>
    [GhostComponent(SendTypeOptimization = GhostSendType.OnlyPredictedClients)]
    public struct GhostPhysicsCore2DBodyData : IComponentData
    {
        /// <summary>
        /// The body's linear velocity, in meters per second, matching <see cref="PhysicsBody.linearVelocity"/>.
        /// </summary>
        [GhostField(Quantization = 1000)] public float2 LinearVelocity;

        /// <summary>
        /// The body's angular velocity, in degrees per second, matching <see cref="PhysicsBody.angularVelocity"/>.
        /// </summary>
        [GhostField(Quantization = 1000)] public float AngularVelocity;

        /// <summary>
        /// The gameplay-driven <see cref="PhysicsBody.BodyType"/>.
        /// </summary>
        /// <remarks>
        /// On the client, netcode makes ghosts that aren't simulating kinematic during prediction, this value
        /// is used to restore to the correct body type afterwards.
        /// </remarks>
        [GhostField] public PhysicsBody.BodyType BodyType;

        /// <summary>
        /// Whether the body is awake, matching <see cref="PhysicsBody.awake"/>.
        /// </summary>
        /// <remarks>
        /// Clients follow the server's sleep state, because a client's own sleep timing drifts across rollbacks.
        /// </remarks>
        [GhostField] public bool IsAwake;
    }

    /// <summary>
    /// A variant of <see cref="GhostPhysicsCore2DBodyData"/> that replicates velocities at full precision.
    /// </summary>
    /// <remarks>
    /// Rollbacks then restart from the server's exact velocities, so remaining corrections come from misprediction
    /// rather than quantization. Costs more bandwidth per body than the default variant.
    /// </remarks>
    [GhostComponentVariation(typeof(GhostPhysicsCore2DBodyData), "GameObject PhysicsCore2D Body - Unquantized")]
    [GhostComponent(SendTypeOptimization = GhostSendType.OnlyPredictedClients)]
    public struct GhostPhysicsCore2DBodyDataMaxPrecision
    {
        [GhostField(Quantization = 0)] public float2 LinearVelocity;
        [GhostField(Quantization = 0)] public float AngularVelocity;
        [GhostField] public PhysicsBody.BodyType BodyType;
        [GhostField] public bool IsAwake;
    }

    // Not replicated. Links the ghost's entity to the PhysicsBody handle passed to AttachBody, so the PhysicsCore2D
    // systems can reach the body from an entity query, along with the GhostPhysicsCore2DBody settings they need. The
    // ghost's transform comes from GhostGameObjectLink.
    internal struct GhostPhysicsCore2DBodyTracker : IComponentData
    {
        public PhysicsBody Body;
        public float ReplicatedLinearVelocityThreshold;
        public float ReplicatedAngularVelocityThreshold;
    }

    /// <summary>
    /// The ghost behaviour that predicts and replicates a PhysicsCore2D <see cref="PhysicsBody"/> for its ghost.
    /// </summary>
    /// <remarks>
    /// PhysicsCore2D bodies are created from code rather than authored as components. Add this behaviour to the ghost
    /// prefab, create the body from <see cref="GhostBehaviour.OnGhostSpawn"/> or later, and hand it to netcode with
    /// <see cref="AttachBody"/>.
    ///
    /// Create the body in the world that <see cref="GhostPhysicsCore2DWorlds.GetOrCreateWorld"/> returns for this
    /// ghost's <see cref="GhostObject.World"/>, so a client and server world in the same process each simulate their
    /// own copy.
    /// </remarks>
    public partial class GhostPhysicsCore2DBody : GhostBehaviour
    {
        GhostComponentRef<GhostPhysicsCore2DBodyData> m_Data;
        GhostComponentRef<GhostPhysicsCore2DBodyTracker> m_Tracker;

        // TODO: discuss with the team whether these thresholds should be project-wide (NetcodeConfig) instead, or
        // per prefab with a project-wide default.
        [SerializeField, Min(0f), Tooltip("Linear speed, in meters per second, below which the server replicates " +
            "this body's linear velocity as zero. A body at rest but kept awake by its island still changes its " +
            "velocity slightly every tick, so without this it counts as changed in every snapshot and crowds out " +
            "moving bodies. Keep it below the body sleep threshold (0.05 m/s by default). Set to 0 to disable.")]
        float m_ReplicatedLinearVelocityThreshold = 0.02f;

        [SerializeField, Min(0f), Tooltip("Angular speed, in degrees per second, below which the server replicates " +
            "this body's angular velocity as zero. Set to 0 to disable.")]
        float m_ReplicatedAngularVelocityThreshold = 1f;

        /// <summary>
        /// The body passed to <see cref="AttachBody"/>.
        /// </summary>
        /// <remarks>
        /// An invalid handle when no body is attached, or when the ghost isn't spawned.
        /// </remarks>
        public PhysicsBody Body => Ghost != null && Ghost.IsSpawned ? m_Tracker.Read().Body : default;

        /// <summary>
        /// Hands the ghost's body to netcode for prediction and replication.
        /// </summary>
        /// <remarks>
        /// Call it once the ghost has spawned, typically from <see cref="GhostBehaviour.OnGhostSpawn"/>, after
        /// creating the body. On the server, and for a ghost this client spawned predicted, the body's current
        /// velocities, type and sleep state become the initial replicated state. For a ghost the server spawned, the
        /// body takes the state received from the server instead.
        ///
        /// Turns off the body's <see cref="PhysicsBody.transformWriteMode"/>, because netcode writes the ghost's
        /// transform itself. Logs an error and doesn't attach the body if it was created in a different physics world.
        /// </remarks>
        /// <param name="body">Body that represents this ghost, created in this ghost's netcode-managed world.</param>
        public void AttachBody(PhysicsBody body)
        {
            if (body.isValid)
            {
                var expectedWorld = GhostPhysicsCore2DWorlds.GetOrCreateWorld(Ghost.World);
                if (body.world != expectedWorld)
                {
                    Debug.LogError($"{nameof(AttachBody)} was given a body from a different physics world. Create " +
                        $"the body in {nameof(GhostPhysicsCore2DWorlds)}." +
                        $"{nameof(GhostPhysicsCore2DWorlds.GetOrCreateWorld)}(Ghost.World), so netcode steps it with " +
                        "this ghost's netcode world.", this);
                    return;
                }

                // Netcode owns the ghost's transform: it writes the stepped pose to the GameObject itself, and rollback
                // and smoothing write it too. If PhysicsCore2D also wrote the transform after each step, it would
                // overwrite those poses, and the GameObject would no longer match what netcode replicates and restores.
                if (body.transformWriteMode != PhysicsBody.TransformWriteMode.Off)
                    body.transformWriteMode = PhysicsBody.TransformWriteMode.Off;
            }

            m_Tracker.Write(new GhostPhysicsCore2DBodyTracker
            {
                Body = body,
                ReplicatedLinearVelocityThreshold = m_ReplicatedLinearVelocityThreshold,
                ReplicatedAngularVelocityThreshold = m_ReplicatedAngularVelocityThreshold,
            });
            if (!body.isValid)
                return;

            // The body's state is the initial replicated state only where no server state exists yet: on the server,
            // or for a client-predicted spawn (ghostId 0 until the server confirms it). A ghost the server spawned
            // already holds the received state, which the body takes instead, since it may attach after this tick's
            // rollback restore has run.
            if (IsServer || Ghost.GhostInfo.ghostId == 0)
                m_Data.Write(ReadBodyState(body, 0f, 0f));
            else
                ApplyReceivedState(body, m_Data.Read());
        }

        static void ApplyReceivedState(PhysicsBody body, GhostPhysicsCore2DBodyData data)
        {
            var bodyType = data.BodyType;
            if (body.type != bodyType)
                body.type = bodyType;
            if (bodyType == PhysicsBody.BodyType.Static)
                return;

            // Wake before the velocity writes: waking recreates the body's solver state zeroed. Sleeping discards
            // velocities, so a server-asleep body is put to sleep after them.
            if (data.IsAwake && !body.awake)
                body.awake = true;
            body.linearVelocity = data.LinearVelocity;
            body.angularVelocity = data.AngularVelocity;
            if (!data.IsAwake && body.awake)
                body.awake = false;
        }

        // TODO before NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL is removed: move the simple netcode/body conversions
        // (this read, the freeze, the "write the body type only if it differs" restores, pose conversions) into one
        // internal static helper class for this backend. Keep the rollback restore pass in its system.
        // Velocities below the thresholds are replicated as zero; the body itself keeps its real velocities.
        internal static GhostPhysicsCore2DBodyData ReadBodyState(
            PhysicsBody body,
            float linearThreshold,
            float angularThreshold)
        {
            float2 linearVelocity = body.linearVelocity;
            var angularVelocity = body.angularVelocity;
            var linearBelowThreshold = math.lengthsq(linearVelocity) < linearThreshold * linearThreshold;
            return new GhostPhysicsCore2DBodyData
            {
                LinearVelocity = linearBelowThreshold ? float2.zero : linearVelocity,
                AngularVelocity = math.abs(angularVelocity) < angularThreshold ? 0f : angularVelocity,
                BodyType = body.type,
                IsAwake = body.awake,
            };
        }

        /// <summary>
        /// Stops netcode from predicting and replicating the attached body.
        /// </summary>
        /// <remarks>
        /// Call it before destroying the body, for example from <see cref="GhostBehaviour.OnGhostDespawn"/>. Netcode
        /// never destroys the body itself.
        /// </remarks>
        public void DetachBody()
        {
            m_Tracker.Write(default);
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
