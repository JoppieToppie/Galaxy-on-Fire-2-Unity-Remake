#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode.NetcodeTime;
using Unity.Profiling;
using Unity.U2D.Physics;
using UnityEngine;

namespace Unity.Netcode
{
    /// <summary>
    /// Steps the PhysicsCore2D worlds that hold this netcode world's ghost bodies, once per full prediction tick.
    /// </summary>
    /// <remarks>
    /// The PhysicsCore2D counterpart of <see cref="GameObjectPhysicsSimulateSystem"/>. Each tick it:
    ///
    /// 1. Moves each ghost's PhysicsBody to match its GameObject transform, so gameplay moves take effect. On the
    ///    server this applies to every body; on the client only to kinematic and static bodies, because the rollback
    ///    restore owns the pose of predicted dynamic bodies.
    /// 2. Steps each of those physics worlds, switching it to script simulation if it isn't already.
    /// 3. Writes each body's stepped pose back to its ghost's GameObject transform.
    /// </remarks>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(PredictedFixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(GhostBehaviourFixedPredictionUpdate))]
    [CreateAfter(typeof(NetDebugSystem))]
    internal partial class GameObjectPhysicsCore2DSimulateSystem : SystemBase
    {
        ProfilerMarker m_PredictMarker = new ProfilerMarker($"{nameof(GameObjectPhysicsCore2DSimulateSystem)}.Predict");

        readonly HashSet<PhysicsWorld> m_WorldsToSimulate = new HashSet<PhysicsWorld>();
        readonly Dictionary<PhysicsWorld, PhysicsWorld.SimulationType> m_OriginalSimulationTypes = new Dictionary<PhysicsWorld, PhysicsWorld.SimulationType>();

        protected override void OnCreate()
        {
            base.OnCreate();
            RequireForUpdate<GhostPhysicsCore2DBodyData>();
        }

        protected override void OnUpdate()
        {
            using var _ = m_PredictMarker.Auto();
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick)
                return;

            var deltaTime = SystemAPI.Time.DeltaTime;

            // Apply transform changes (gameplay moves from PredictionPhysicsUpdate) to each ghost's PhysicsBody. The
            // server applies them to every ghost body; on the client the rollback restore owns dynamic (predicted)
            // bodies and presentation transform writes (partial-tick advance, smoothing) must not leak into them, while
            // kinematic bodies (interpolated ghosts, and predicted ghosts frozen while not simulating) and static bodies
            // have no other driver, so they still follow the GameObject pose.
            m_WorldsToSimulate.Clear();
            var isServer = World.IsServer();
            foreach (var (tracker, link) in SystemAPI.Query<GhostPhysicsCore2DBodyTracker, RefRO<GhostGameObjectLink>>().WithAll<GhostPhysicsCore2DBodyData>())
            {
                var body = tracker.Body;
                if (!body.isValid)
                    continue;
                m_WorldsToSimulate.Add(body.world);
                if (!isServer && body.type == PhysicsBody.BodyType.Dynamic)
                    continue;

                var transform = Resources.EntityIdToObject(link.ValueRO.AssociatedTransform) as Transform;
                if (!transform)
                    continue;
                transform.GetPositionAndRotation(out var transformPos, out var transformRot);
                var position = new Vector2(transformPos.x, transformPos.y);
                var rotation = PhysicsRotate.FromRadians(math.radians(transformRot.eulerAngles.z));
                var current = body.transform;
                // Only write the pose when it really changed (see Physics2DMath.PoseDiffers): writing it resets the
                // body's sleep timer, so an unconditional write would keep every ghost awake forever.
                if (Physics2DMath.PoseDiffers(current.position, current.rotation.degrees, position, rotation.degrees))
                {
                    body.transform = new PhysicsTransform(position, rotation);
                    if (!body.awake)
                        body.awake = true;
                }
            }

            foreach (var world in m_WorldsToSimulate)
            {
                if (!world.isValid)
                    continue;
                if (world.simulationType != PhysicsWorld.SimulationType.Script)
                {
                    // A user-owned world (e.g. the default world) found holding ghost bodies: netcode owns its
                    // stepping from now on. Restored in OnDestroy when the last netcode world goes away.
                    if (!m_OriginalSimulationTypes.ContainsKey(world))
                        m_OriginalSimulationTypes[world] = world.simulationType;
                    world.simulationType = PhysicsWorld.SimulationType.Script;
                }
                world.Simulate(deltaTime);
            }

            // Write the simulated poses back to the GameObject transforms, so the GO -> entity transform save systems
            // pick up this tick's results. PhysicsCore2D's own transform writing stays unused for ghost bodies.
            foreach (var (tracker, link) in SystemAPI.Query<GhostPhysicsCore2DBodyTracker, RefRO<GhostGameObjectLink>>().WithAll<GhostPhysicsCore2DBodyData>())
            {
                var body = tracker.Body;
                if (!body.isValid)
                    continue;
                var transform = Resources.EntityIdToObject(link.ValueRO.AssociatedTransform) as Transform;
                if (!transform)
                    continue;
                var pose = body.transform;
                var position = transform.position;
                transform.SetPositionAndRotation(
                    new Vector3(pose.position.x, pose.position.y, position.z),
                    Quaternion.Euler(0f, 0f, pose.rotation.degrees));
            }
        }

        protected override void OnDestroy()
        {
            GhostPhysicsCore2DWorlds.DestroyWorldFor(World);

            int netcodeWorldCount = 0;
            foreach (var netWorld in Netcode.GetNetcodeWorlds())
            {
                netcodeWorldCount++;
            }

            if (netcodeWorldCount == 1)
            {
                foreach (var (world, simulationType) in m_OriginalSimulationTypes)
                {
                    if (world.isValid)
                        world.simulationType = simulationType;
                }
            }
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
