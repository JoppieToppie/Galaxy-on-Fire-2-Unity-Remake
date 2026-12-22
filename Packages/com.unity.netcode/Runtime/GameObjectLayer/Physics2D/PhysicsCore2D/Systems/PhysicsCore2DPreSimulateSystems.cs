#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode.NetcodeTime;
using Unity.Transforms;
using Unity.U2D.Physics;
using UnityEngine;

namespace Unity.Netcode
{
    // Freezes non-simulated ghost bodies on the first prediction tick, so this client's resimulation can't move
    // them; their pose comes from snapshots. A Box2D kinematic body still integrates its velocity, so the
    // velocities are zeroed too. The gameplay-driven body type is restored from GhostPhysicsCore2DBodyData when the
    // ghost simulates again.
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup), OrderFirst = true)]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateBefore(typeof(PredictedGhostObjectEntityToGameObjectTransformSystem))]
    [UpdateAfter(typeof(GhostPredictionDisableSimulateSystem))] // needs this tick's Simulate flags to know what to freeze
    internal partial class PredictedGhostPreparePhysicsCore2DBodySystem : SystemBase
    {
        protected override void OnCreate()
        {
            if (World.IsHost())
            {
                Enabled = false;
                return;
            }
            RequireForUpdate<GhostPhysicsCore2DBodyData>();
        }

        protected override void OnUpdate()
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick || !time.IsFirstPredictionTick)
                return;

            foreach (var tracker in SystemAPI.Query<GhostPhysicsCore2DBodyTracker>().WithNone<Simulate>())
            {
                var body = tracker.Body;
                if (!body.isValid)
                    continue;
                // Only write the body type when it differs: same-value writes can reset the body's sleep state every
                // frame.
                if (body.type != PhysicsBody.BodyType.Kinematic)
                    body.type = PhysicsBody.BodyType.Kinematic;
                // Zero the velocities whatever the body type was, as a gameplay-kinematic body can be moving. The
                // setters wake the body, so only write velocities that aren't already zero.
                float2 linearVelocity = body.linearVelocity;
                if (!linearVelocity.Equals(float2.zero))
                    body.linearVelocity = Vector2.zero;
                if (body.angularVelocity != 0f)
                    body.angularVelocity = 0f;
            }
        }
    }

    // Applies rolled back or received state (pose, velocities, body type and awake state) to each simulating body
    // before the next simulation step, without waking bodies that should stay asleep: poses go through one batch
    // write, and sleep state is reconciled once at the end of the restore pass.
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(PredictedFixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PredictedGhostObjectEntityToGameObjectTransformSystem))]
    [RequireMatchingQueriesForUpdate]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    internal partial class ClientPredictedGhostObjectEntityToGameObjectPhysicsCore2DBodySystem : SystemBase
    {
        // Restored poses, applied in one batch per pass. The batch write is also the only pose write that doesn't wake
        // the bodies it moves: the PhysicsBody.transform setter wakes its body, which would wake every sleeping island
        // a rollback corrects by any amount and keep a resting pile awake and creeping on the client.
        PhysicsBody.BatchTransform[] m_PoseWrites = new PhysicsBody.BatchTransform[64];

        // How far a server-asleep body may sit from its replicated pose before a rollback corrects it: one
        // quantization step of the active LocalTransform variant, zero when it's unquantized. A quantized rest pose
        // isn't a rest pose (it can sink a body into its neighbour), so correcting a resting body to it makes the
        // client re-settle the pile on every rollback. Resolved from the project-wide default variant only; a
        // per-prefab variant override isn't detected.
        bool m_RestingSlackResolved;
        float m_RestingPositionSlack;
        float m_RestingAngleSlackDegrees;

        // The dynamic bodies restored in this pass, split by replicated sleep state, for the sleep sync after all
        // restores.
        struct AwakeRestore
        {
            public PhysicsBody Body;
            public float2 LinearVelocity;
            public float AngularVelocity;
        }

        readonly List<PhysicsBody> m_AsleepRestores = new List<PhysicsBody>();
        readonly List<AwakeRestore> m_AwakeRestores = new List<AwakeRestore>();

        protected override void OnCreate()
        {
            if (World.IsHost())
            {
                Enabled = false;
                return;
            }
            RequireForUpdate<GhostPhysicsCore2DBodyData>();
        }

        protected override void OnUpdate()
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick)
                return;
            if (!m_RestingSlackResolved)
                ResolveRestingSlack();

            var currentTickMinusOne = time.ServerTick;
            currentTickMinusOne.Decrement();
            var poseWriteCount = 0;
            m_AsleepRestores.Clear();
            m_AwakeRestores.Clear();
            foreach (var (data, tracker, predictedGhost, transform) in SystemAPI.Query<GhostPhysicsCore2DBodyData, GhostPhysicsCore2DBodyTracker, PredictedGhost, LocalTransform>().WithAll<Simulate>())
            {
                // Only write to the ghost's PhysicsBody when its state was just restored from a backup or snapshot,
                // same as the 3D path.
                if (predictedGhost.PredictionStartTick != currentTickMinusOne)
                    continue;

                var body = tracker.Body;
                if (!body.isValid)
                    continue;

                // Only write the body type when it differs: same-value writes can reset the body's sleep state every
                // rollback.
                var rolledBackBodyType = data.BodyType;
                if (body.type != rolledBackBodyType)
                    body.type = rolledBackBodyType;

                if (rolledBackBodyType == PhysicsBody.BodyType.Dynamic)
                {
                    if (data.IsAwake)
                    {
                        // Wake before the velocity writes: waking recreates the body's solver state zeroed.
                        if (!body.awake)
                            body.awake = true;

                        // The velocity setters wake the body, so only write velocities that changed.
                        float2 currentLinearVelocity = body.linearVelocity;
                        if (!data.LinearVelocity.Equals(currentLinearVelocity))
                            body.linearVelocity = data.LinearVelocity;

                        if (data.AngularVelocity != body.angularVelocity)
                            body.angularVelocity = data.AngularVelocity;

                        m_AwakeRestores.Add(new AwakeRestore { Body = body, LinearVelocity = data.LinearVelocity, AngularVelocity = data.AngularVelocity });
                    }
                    else
                    {
                        // The body is put to sleep after all restores (see the sleep sync below), not here: mid-pass, a
                        // sleep can pull in bodies whose restores haven't run yet.
                        float2 currentLinearVelocity = body.linearVelocity;
                        if (!currentLinearVelocity.Equals(float2.zero))
                            body.linearVelocity = Vector2.zero;

                        if (body.angularVelocity != 0f)
                            body.angularVelocity = 0f;

                        m_AsleepRestores.Add(body);
                    }

                    // Only write the pose on an exact change: an epsilon gate here lets each rollback inherit up to the
                    // epsilon of error, which contact branches then amplify, while a redundant write is a teleport that
                    // invalidates the body's contacts.
                    var angleDegrees = Physics2DMath.ToAngle2DDegrees(transform.Rotation);
                    var position = new Vector2(transform.Position.x, transform.Position.y);
                    var rotation = PhysicsRotate.FromRadians(math.radians(angleDegrees));
                    var currentPose = body.transform;
                    var withinRestingSlack = !data.IsAwake &&
                        math.abs(currentPose.position.x - position.x) <= m_RestingPositionSlack &&
                        math.abs(currentPose.position.y - position.y) <= m_RestingPositionSlack &&
                        math.abs(Mathf.DeltaAngle(currentPose.rotation.degrees, rotation.degrees)) <= m_RestingAngleSlackDegrees;
                    if (!withinRestingSlack &&
                        (currentPose.position.x != position.x || currentPose.position.y != position.y ||
                        currentPose.rotation.degrees != rotation.degrees))
                    {
                        if (poseWriteCount == m_PoseWrites.Length)
                            System.Array.Resize(ref m_PoseWrites, m_PoseWrites.Length * 2);
                        m_PoseWrites[poseWriteCount++] = new PhysicsBody.BatchTransform(body) { transform = new PhysicsTransform(position, rotation) };
                    }
                }
                else if (rolledBackBodyType == PhysicsBody.BodyType.Kinematic)
                {
                    // Kinematic bodies integrate their velocity, so restore it too. The pose follows the GameObject
                    // in GameObjectPhysicsCore2DSimulateSystem. The velocity setters wake the body, so only write
                    // velocities that changed.
                    float2 currentLinearVelocity = body.linearVelocity;
                    if (!data.LinearVelocity.Equals(currentLinearVelocity))
                        body.linearVelocity = data.LinearVelocity;

                    if (data.AngularVelocity != body.angularVelocity)
                        body.angularVelocity = data.AngularVelocity;
                }
            }

            if (poseWriteCount > 0)
                PhysicsBody.SetBatchTransform(new System.ReadOnlySpan<PhysicsBody.BatchTransform>(m_PoseWrites, 0, poseWriteCount));

            SyncSleepState();
        }

        // Sleep is server-authoritative like pose and velocity: the client's own sleep timer runs on a history the
        // rollbacks keep correcting, so left alone a resting pile can stay awake indefinitely and creep. Box2D sleeps
        // whole islands, and the island graph still reflects the pre-rollback contacts, so putting a server-asleep
        // body to sleep can also sleep a server-awake body in the same stale island, and sleeping discards
        // velocities. The server-awake bodies are therefore re-woken afterwards and their restored velocities
        // rewritten (waking recreates the solver state zeroed).
        void SyncSleepState()
        {
            foreach (var body in m_AsleepRestores)
            {
                if (body.awake)
                    body.awake = false;
            }

            foreach (var restore in m_AwakeRestores)
            {
                var body = restore.Body;
                if (body.awake)
                    continue;
                body.awake = true;
                body.linearVelocity = restore.LinearVelocity;
                body.angularVelocity = restore.AngularVelocity;
            }
        }

        void ResolveRestingSlack()
        {
            if (!SystemAPI.TryGetSingleton<GhostComponentSerializerCollectionData>(out var collectionData) ||
                collectionData.CollectionFinalized.Value != 2)
                return;
            m_RestingSlackResolved = true;

            var localTransform = ComponentType.ReadWrite<LocalTransform>();
            var activeHash = collectionData.GetCurrentSerializationStrategyForComponent(localTransform, 0, true).Hash;
            int quantization;
            if (activeHash == GhostVariantsUtility.UncheckedVariantHashNBC(typeof(TransformVariantMaxPrecision), localTransform))
                quantization = 0;
            else if (activeHash == GhostVariantsUtility.UncheckedVariantHashNBC(typeof(TransformVariantMediumPrecision), localTransform))
                quantization = 10_000;
            else
                quantization = 1000;

            if (quantization == 0)
            {
                m_RestingPositionSlack = 0f;
                m_RestingAngleSlackDegrees = 0f;
                return;
            }
            var step = 1f / quantization;
            m_RestingPositionSlack = step;
            // Each quaternion component is quantized to the same step; for a rotation about Z that bounds the
            // angle error at about two steps in radians.
            m_RestingAngleSlackDegrees = math.degrees(2f * step);
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
