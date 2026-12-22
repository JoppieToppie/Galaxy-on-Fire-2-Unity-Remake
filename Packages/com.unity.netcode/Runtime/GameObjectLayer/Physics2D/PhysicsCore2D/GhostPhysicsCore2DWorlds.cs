#if NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Scripting.LifecycleManagement;
using Unity.U2D.Physics;

namespace Unity.Netcode
{
    /// <summary>
    /// Provides a PhysicsCore2D <see cref="PhysicsWorld"/> for each netcode world, and lists the ones created so far.
    /// </summary>
    /// <remarks>
    /// Call <see cref="GetOrCreateWorld"/> with a ghost's netcode world to get the physics world to create its bodies
    /// in. A client and server world in the same process each get their own physics world, so their copies of a ghost
    /// don't collide. Subscribe to <see cref="WorldCreated"/> to add static geometry, such as floors and walls, to
    /// every world.
    ///
    /// Netcode steps these worlds once per prediction tick, and destroys each one with the netcode world that owns it.
    /// It creates them with <see cref="PhysicsWorld.warmStartingAllowed"/> off and
    /// <see cref="PhysicsWorld.contactRecycleDistance"/> set to 0, because both carry solver state between steps that a
    /// rollback can't restore. To change them, or other world settings, subscribe to <see cref="WorldCreated"/>.
    /// </remarks>
    public static class GhostPhysicsCore2DWorlds
    {
        [AutoStaticsCleanup]
        static Dictionary<World, PhysicsWorld> s_Worlds;

        /// <summary>
        /// Raised when a world is created for a netcode world, so static scene content (floors, walls) can add a
        /// copy of itself to every world.
        /// </summary>
        [AutoStaticsCleanup]
        public static event Action<PhysicsWorld> WorldCreated;

        /// <summary>
        /// The worlds created so far.
        /// </summary>
        public static IEnumerable<PhysicsWorld> Worlds
        {
            get
            {
                if (s_Worlds == null)
                    yield break;
                foreach (var world in s_Worlds.Values)
                    yield return world;
            }
        }

        /// <summary>
        /// Gets the <see cref="PhysicsWorld"/> for a netcode world, creating it on first use.
        /// </summary>
        /// <param name="netcodeWorld">The netcode world the physics world belongs to.</param>
        /// <returns>The physics world to create this netcode world's ghost bodies in.</returns>
        public static PhysicsWorld GetOrCreateWorld(World netcodeWorld)
        {
            s_Worlds ??= new Dictionary<World, PhysicsWorld>();
            if (s_Worlds.TryGetValue(netcodeWorld, out var existing) && existing.isValid)
                return existing;

            var definition = PhysicsWorldDefinition.defaultDefinition;
            definition.simulationType = PhysicsWorld.SimulationType.Script;
            var world = PhysicsWorld.Create(definition);
            // Warm starting and contact recycling carry solver state between steps that a rollback can't restore, so
            // re-simulated ticks would solve contacts differently than the server did.
            // TODO: let users configure the world settings netcode creates these worlds with (for example from
            // NetcodeConfig or a PhysicsWorldDefinition they supply), instead of overriding them from WorldCreated.
            world.warmStartingAllowed = false;
            world.contactRecycleDistance = 0f;
            // TODO: investigate whether the worker count affects prediction. Worlds keep the default worker count:
            // Box2D v3's solver is meant to be deterministic regardless of thread count, and the remaining
            // client/server divergence comes from body creation order. Revisit once deterministic solver ordering
            // is sorted; single-threaded stepping (simulationWorkers = 1) is the fallback if multi-worker solves
            // still diverge.
            s_Worlds[netcodeWorld] = world;
            WorldCreated?.Invoke(world);
            return world;
        }

        /// <summary>
        /// Whether a world was already created for this netcode world.
        /// </summary>
        /// <param name="netcodeWorld">The netcode world the physics world belongs to.</param>
        /// <param name="world">The physics world, when one exists.</param>
        /// <returns>True when a world exists for this netcode world.</returns>
        public static bool TryGetWorld(World netcodeWorld, out PhysicsWorld world)
        {
            world = default;
            return s_Worlds != null && s_Worlds.TryGetValue(netcodeWorld, out world) && world.isValid;
        }

        internal static void DestroyWorldFor(World netcodeWorld)
        {
            if (s_Worlds == null || !s_Worlds.Remove(netcodeWorld, out var world))
                return;
            if (world.isValid)
                world.Destroy();
        }
    }
}
#endif // NETCODE_GAMEOBJECT_PHYSICS2D_EXPERIMENTAL && NETCODE_MODULE_PHYSICSCORE2D
