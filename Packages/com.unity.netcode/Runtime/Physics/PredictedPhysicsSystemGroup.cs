#if UNITY_EDITOR && !NETCODE_NDEBUG
#define NETCODE_DEBUG
#endif

using Unity.Entities;
using System;
using Unity.Core;
using Unity.Collections;
using Unity.Physics;
using Unity.Physics.Extensions;
using Unity.Physics.GraphicsIntegration;
using Unity.Physics.Systems;
using Unity.Transforms;
using System.Collections.Generic;
using System.Reflection;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Netcode.NetcodeTime;
using UnityEngine.Scripting.APIUpdating;

namespace Unity.Netcode
{
    /// <summary>
    /// Rate manager that controls when the physics simulation runs: once per prediction tick, unless the run mode became
    /// <see cref="PhysicGroupRunMode.UserControlled"/> after the group was moved. Physics runs whether or not physics entities exist,
    /// because of the use cases we have:
    /// <para>
    /// On the server
    /// <list type="bullet">
    /// <item>Does it require physics objects to exist? No, physics should run all the time to rebuild the world (empty) if all the physics stuff is gone.</item>
    /// <item>Static physics: yes, may need to raycast.</item>
    /// <item>Dynamic physics: yes, even if not replicated.</item>
    /// <item>Triggers (static or dynamic): yes.</item>
    /// <item>Kinematics, non ghost with physics: yes.</item>
    /// <item>Predicted ghost with physics: yes.</item>
    /// <item>Interpolated ghost with physics: yes (kinematics).</item>
    /// <item>Lag Compensation on: yes, we require the collision history to be rebuilt.</item>
    /// </list>
    /// </para>
    /// <para>
    /// On the client
    /// <list type="bullet">
    /// <item>Does it require physics objects to exist? Ideally yes, in practice no: physics should run all the time to rebuild the world (empty) if all the physics stuff is gone.</item>
    /// <item>Static physics: yes, may need to raycast. Ideally, this should use client-only physics if there are no ghosts. It is up to the users.</item>
    /// <item>Dynamic physics: yes, even if not replicated. Not ideal to keep them in world 0 in that case, but necessary. It is up to the users.</item>
    /// <item>Kinematics, non ghost with physics: yes. Not ideal to keep them in world 0 in that case, but necessary. It is up to the users.</item>
    /// <item>Predicted ghost with physics: yes.</item>
    /// <item>Interpolated ghost with physics: yes (kinematics). In this case prediction should run only once. Should be up to the user though (not a hidden, opinionated default).</item>
    /// <item>Lag Compensation on: yes.</item>
    /// </list>
    /// </para>
    /// Historically the group only ran while predicted ghosts with a <c>PhysicsVelocity</c> existed (or lag compensation was enabled), as always running was
    /// considered a breaking change. Those modes are now obsolete aliases of <see cref="PhysicGroupRunMode.AlwaysRun"/>.
    /// </summary>
    class NetcodePhysicsRateManager : IRateManager
    {
        private bool m_DidUpdate;
        private EntityQuery m_PhysicsGroupConfigQuery;
        /// <summary>A query for the <see cref="NetDebug"/> singleton.</summary>
        private EntityQuery m_NetDebugQuery;
        /// <summary>Whether the <see cref="PhysicGroupRunMode.UserControlled"/> switch error was logged, so that it's logged once.</summary>
        private bool m_DidLogUserControlledError;
        public NetcodePhysicsRateManager(ComponentSystemGroup group)
        {
            m_PhysicsGroupConfigQuery = group.World.EntityManager.CreateEntityQuery(typeof(PhysicsGroupConfig));
            m_NetDebugQuery = group.World.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<NetDebug>());
        }
        public bool ShouldGroupUpdate(ComponentSystemGroup group)
        {
            if (m_DidUpdate)
            {
                m_DidUpdate = false;
                return false;
            }
            var runMode = PhysicsGroupConfig.ResolveRunMode(m_PhysicsGroupConfigQuery);
            if (runMode == PhysicGroupRunMode.UserControlled)
            {
                if (!m_DidLogUserControlledError)
                {
                    m_DidLogUserControlledError = true;
                    m_NetDebugQuery.GetSingleton<NetDebug>().LogError($"[{group.World.Name}] PhysicGroupRunMode.UserControlled was set after netcode moved the Unity Physics systems into the PredictedFixedStepSimulationSystemGroup, which isn't supported. Netcode no longer updates the PhysicsSystemGroup. Set UserControlled in NetcodeConfig.PhysicsRunMode, or in a NetcodePhysicsConfig loaded before the first world update.");
                }
                return false;
            }
            m_DidUpdate = true;
            return true;
        }
        public float Timestep
        {
            get
            {
                throw new System.NotImplementedException();
            }
            set
            {
                throw new System.NotImplementedException();
            }
        }
    }

    static class MovePhysicsSystemUtilities
    {
        public static void MovePhysicsSystems(FixedStepSimulationSystemGroup srcGrp,
            PredictedFixedStepSimulationSystemGroup dstGrp,
            ref NativeHashMap<SystemTypeIndex, SystemHandle> physicsSystemTypes)
        {
            bool didMove = true;
            var systems = srcGrp.GetAllSystems();
            while (didMove)
            {
                didMove = false;
                foreach (var system in systems)
                {
                    var systemTypeIndex = srcGrp.World.Unmanaged.GetSystemTypeIndex(system);
                    didMove |= MovePhysicsSystemUtilities.MovePhysicsSystem(system, systemTypeIndex, ref physicsSystemTypes);
                }
            }
        }

        public static bool MovePhysicsSystem(SystemHandle handle, SystemTypeIndex systemTypeIndex,
            ref NativeHashMap<SystemTypeIndex, SystemHandle> physicsSystemTypes)
        {
            if (physicsSystemTypes.ContainsKey(systemTypeIndex))
                return false;
            var attribs = TypeManager.GetSystemAttributes(systemTypeIndex, TypeManager.SystemAttributeKind.UpdateBefore);
            foreach (var attr in attribs)
            {
                if (physicsSystemTypes.ContainsKey(attr.TargetSystemTypeIndex))
                {
                    physicsSystemTypes[systemTypeIndex] = handle;
                    return true;
                }
            }
            attribs = TypeManager.GetSystemAttributes(systemTypeIndex, TypeManager.SystemAttributeKind.UpdateAfter);
            foreach (var attr in attribs)
            {
                if (physicsSystemTypes.ContainsKey(attr.TargetSystemTypeIndex))
                {
                    physicsSystemTypes[systemTypeIndex] = handle;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// A system which setup physics for prediction. It will move the PhysicsSystemGroup
    /// to the PredictedFixedStepSimulationSystemGroup, unless the run mode is <see cref="PhysicGroupRunMode.UserControlled"/>.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [MovedFrom(true, "Unity.NetCode")]
    public partial class PredictedPhysicsConfigSystem : SystemBase
    {
        /// <summary>A query for the <see cref="PhysicsGroupConfig"/> singleton.</summary>
        EntityQuery m_PhysicsGroupConfigQuery;

        /// <inheritdoc/>
        protected override void OnCreate()
        {
            m_PhysicsGroupConfigQuery = GetEntityQuery(typeof(PhysicsGroupConfig));
        }

        /// <inheritdoc/>
        protected override void OnUpdate()
        {
            if (PhysicsGroupConfig.ResolveRunMode(m_PhysicsGroupConfigQuery) == PhysicGroupRunMode.UserControlled)
                return;
            MovePhysicsSystems();
            var physGrp = World.GetExistingSystemManaged<PhysicsSystemGroup>();
            physGrp.RateManager = new NetcodePhysicsRateManager(physGrp);
            World.GetExistingSystemManaged<InitializationSystemGroup>().RemoveSystemFromUpdateList(this);
        }

        void MovePhysicsSystems()
        {
            var srcGrp = World.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            var dstGrp = World.GetExistingSystemManaged<PredictedFixedStepSimulationSystemGroup>();

            var physicsSystemTypes = new NativeHashMap<SystemTypeIndex, SystemHandle>(100, Allocator.Temp);
            var physicsGroupTypeIndex = TypeManager.GetSystemTypeIndex<PhysicsSystemGroup>();
            //TODO: there are a couple of problem with Incremental Physics world build and multiple worlds in general:
            //- the InjectTemporalInfo bla bla system add temporal coherence to all physics entities, regardless of the PhysicsWorld index.
            //- the InjectTemporalInfo is not moved. There is a "last resort system that does that" but seems to me just incorrect.
            //- there is not possibilty (yet) to get a PhysicsStep per "PhysicsWorld". Instead, it should be possible to specify different settings
            //  and simulation rate for the different physics world in my opinion.
            //TODO: let's resolve the problem at the source: we don't need to move physics in first place, nor the fixed step group. that means changing the
            //      whole system group and order. We can reason about this for 2.0
            physicsSystemTypes.Add(physicsGroupTypeIndex, srcGrp.World.GetExistingSystem(physicsGroupTypeIndex));
            MovePhysicsSystemUtilities.MovePhysicsSystems(srcGrp, dstGrp, ref physicsSystemTypes);
            foreach (var kv in physicsSystemTypes)
            {
                //TODO: this is silly. I think the group API should be litte more consistent
                if (!kv.Key.IsManaged)
                    srcGrp.RemoveSystemFromUpdateList(kv.Value);
                else
                    srcGrp.RemoveSystemFromUpdateList(World.GetExistingSystemManaged(kv.Key));
                dstGrp.AddSystemToUpdateList(kv.Value);
            }
        }
    }

    /// <summary>
    /// If a singleton of this type exists in the world any non-ghost with dynamic physics
    /// in the default physics world on the client will be moved to the indicated physics
    /// world index.
    /// This is required because the predicted physics loop cannot process objects which
    /// are not rolled back.
    /// </summary>
    [MovedFrom(true, "Unity.NetCode")]
    public struct PredictedPhysicsNonGhostWorld : IComponentData
    {
        /// <summary>
        /// The physics world index to move entities to.
        /// </summary>
        public uint Value;
    }

    /// <summary>
    /// A system used to detect invalid dynamic physics objects in the predicted
    /// physics world on clients. This system also moves entities to the correct
    /// world if PredictedPhysicsNonGhostWorld exists and is not 0.
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(GhostSimulationSystemGroup))]
    [BurstCompile]
    [MovedFrom(true, "Unity.NetCode")]
    public partial struct PredictedPhysicsValidationSystem : ISystem
    {
        #if NETCODE_DEBUG
        private bool m_DidPrintError;
        #endif
        private EntityQuery m_Query;

        /// <inheritdoc/>
        public void OnCreate(ref SystemState state)
        {
            // This would still be needed on host worlds, to allow having physics scenes that don't interact with the authoritative world. Host worlds still need to have ragdolls for example.
            // If not debug, require the singleton for update
            #if !NETCODE_DEBUG
            state.RequireForUpdate<PredictedPhysicsNonGhostWorld>();
            #endif
            var builder = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<PhysicsVelocity, PhysicsWorldIndex>()
                .WithNone<GhostInstance>();
            m_Query = state.GetEntityQuery(builder);
            m_Query.SetSharedComponentFilter(new PhysicsWorldIndex(0));
        }

        /// <inheritdoc/>
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!m_Query.IsEmpty)
            {
                if (SystemAPI.TryGetSingleton<PredictedPhysicsNonGhostWorld>(out var targetWorld))
                {
                    // Go through all things and set the new target world. This is a structural change so need to be careful
                    state.EntityManager.SetSharedComponent(m_Query, new PhysicsWorldIndex(targetWorld.Value));
                }
                #if NETCODE_DEBUG
                else if (!m_DidPrintError)
                {
                    // If debug, print a warning once telling users what to do,
                    // and show them the first problem entity (for easy debugging).
                    var erredEntities = m_Query.ToEntityArray(Allocator.Temp);
                    FixedString512Bytes error = $"[{state.WorldUnmanaged.Name}] The default physics world contains {erredEntities.Length} dynamic physics objects which are not ghosts. This is not supported! In order to have client-only physics, you must setup a custom physics world:";
                    foreach (var erredEntity in erredEntities)
                    {
                        FixedString512Bytes tempFs = "\n- ";
                        tempFs.Append(erredEntity.ToFixedString());
                        tempFs.Append(' ');
                        state.EntityManager.GetName(erredEntity, out var entityName);
                        tempFs.Append(entityName);

                        var formatError = error.Append(tempFs);
                        if (formatError == FormatError.Overflow)
                            break;
                    }
                    SystemAPI.GetSingleton<NetDebug>().LogError(error);
                    m_DidPrintError = true;
                    state.RequireForUpdate<PredictedPhysicsNonGhostWorld>();
                }
                #endif
            }
        }
    }

    /// <summary>
    /// System to make sure prediction switching smoothing happens after physics motion smoothing and overwrites the results
    /// </summary>
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateBefore(typeof(SwitchPredictionSmoothingSystem))]
    [UpdateAfter(typeof(SmoothRigidBodiesGraphicalMotion))]
    [MovedFrom(true, "Unity.NetCode")]
    public partial class SwitchPredictionSmoothingPhysicsOrderingSystem : SystemBase
    {
        internal struct Disabled : IComponentData
        {}
        protected override void OnCreate()
        {
            RequireForUpdate<Disabled>();
        }

        protected override void OnUpdate()
        {
        }
    }
}
