#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using Unity.Entities;
using Unity.Netcode.NetcodeTime;
using Unity.U2D.Physics;

namespace Unity.Netcode
{
    // Shared by the server and client sync systems below. After each predicted tick, copies every simulating body's
    // velocities, body type and awake state into GhostPhysicsCore2DBodyData, applying the velocity thresholds on the
    // server. On the client, after the frame's last full prediction tick, also returns every body to its gameplay body
    // type.
    internal abstract partial class GhostPhysicsCore2DBodyGameObjectToEntitySyncSystemBase : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<GhostPhysicsCore2DBodyData>();
        }

        protected override void OnUpdate()
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick)
                return;

            // Only what is sent is rounded: the server's bodies keep their real velocities.
            var isServer = World.IsServer();

            // Save the simulation results all at once, as late as possible, without writing to the bodies.
            foreach (var (dataRef, tracker) in SystemAPI.Query<RefRW<GhostPhysicsCore2DBodyData>, GhostPhysicsCore2DBodyTracker>().WithAll<Simulate, PredictedGhost>())
            {
                var body = tracker.Body;
                if (!body.isValid)
                    continue;

                var linearThreshold = isServer ? tracker.ReplicatedLinearVelocityThreshold : 0f;
                var angularThreshold = isServer ? tracker.ReplicatedAngularVelocityThreshold : 0f;
                dataRef.ValueRW = GhostPhysicsCore2DBody.ReadBodyState(body, linearThreshold, angularThreshold);
            }

            if (!World.IsServer())
            {
                if (time.IsFinalFullPredictionTick)
                {
                    // After the frame's last full prediction tick, every ghost's PhysicsBody goes back to its gameplay body
                    // type. This covers non-simulated ghosts frozen by PredictedGhostPreparePhysicsCore2DBodySystem
                    // too. Only write the body type when it differs: same-value writes can reset the body's sleep state
                    // every frame.
                    foreach (var (data, tracker) in SystemAPI.Query<GhostPhysicsCore2DBodyData, GhostPhysicsCore2DBodyTracker>())
                    {
                        var body = tracker.Body;
                        var gameplayBodyType = data.BodyType;
                        if (body.isValid && body.type != gameplayBodyType)
                            body.type = gameplayBodyType;
                    }
                }
            }
        }
    }

    // Copies each ghost's PhysicsBody state to its entity on the server, so it's sent in snapshots.
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup), OrderLast = true)] // as close to the send as possible, to give time for the GO to update its transform
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    internal partial class ServerGhostObjectGameObjectToEntityPhysicsCore2DBodySystem : GhostPhysicsCore2DBodyGameObjectToEntitySyncSystemBase
    {
    }

    // Copies this client's predicted body state to entities after each predicted tick, so prediction backups and the
    // next rollback start from it. Disabled on a host, where the server system does the copy.
    [UpdateInGroup(typeof(PredictedSimulationSystemGroup))]
    [UpdateAfter(typeof(GhostBehaviourPredictionSystem))]
    [UpdateBefore(typeof(PredictedGhostObjectGameObjectToEntityTransformSystem))]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    internal partial class ClientPredictedGhostObjectGameObjectToEntityPhysicsCore2DBodySystem : GhostPhysicsCore2DBodyGameObjectToEntitySyncSystemBase
    {
        protected override void OnCreate()
        {
            base.OnCreate();
            if (World.IsHost())
            {
                Enabled = false;
            }
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
