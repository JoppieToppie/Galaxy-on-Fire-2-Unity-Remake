using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
namespace Unity.Netcode
{
    /// <summary>
    /// Provides functionality for managing the mapping between GameObjects and entities in a Unity ECS environment.
    /// </summary>
    /// <remarks>
    /// The <see cref="GhostEntityMapping"/> struct serves as a centralized system for creating,
    /// retrieving, and releasing entity references associated with GameObjects. It supports operations such as entity
    /// creation in the right client/server world and reference counting for the created entities
    /// It also supports creating entities FROM prefabs and creating entities FOR those GameObject prefabs
    /// </remarks>
    // This is global to mimic entity integration logic (where a prefab gameObject for example would be global)
    // General structure inspired from Motion's EntityMapping, but adapted heavily to fit Netcode spawning use cases
    // Most of this will disappear with Entities Integration
    struct GhostEntityMapping : IDisposable
    {
        /// <summary>
        /// Internal data for mapping, not meant to be consumed outside this class.
        /// </summary>
        internal struct MappedEntity
        {
            public WorldUnmanaged World;
            public Entity Entity;
            public int RefCount;
            public int TransformIndex;
        }

        // Used to wrap the logic around the key for the map above. Since our key changes depending on if we're a prefab or a runtime GO, we have some APIs here for our own sanity.
        internal struct GameObjectKey : IEquatable<GameObjectKey>
        {
            public EntityId gameObjectId;
            public ulong worldSequenceId;
            public bool hasWorld;

            public static GameObjectKey GetForPrefab(EntityId prefabId, WorldUnmanaged world)
            {
                return new GameObjectKey() { gameObjectId = prefabId, worldSequenceId = world.SequenceNumber, hasWorld = true};
            }

            // Internal note: having a GameObject parameter helps prevent cases where I go GetForGameObject(ghostObject.GetEntityId) --> MonoBehaviours also have EntityIds, which can cause easy to miss issues
            public static GameObjectKey GetForGameObject(GameObject gameObject)
            {
                return GetForGameObject(gameObject.GetEntityId());
            }

            public static GameObjectKey GetForGameObject(EntityId goID) => new GameObjectKey() { gameObjectId = goID, worldSequenceId = 0, hasWorld = false }; // SequenceNumber is a ulong, so any negative value is invalid

            public bool Equals(GameObjectKey other)
            {
                return gameObjectId == other.gameObjectId && worldSequenceId == other.worldSequenceId && hasWorld == other.hasWorld;
            }

            public override int GetHashCode()
            {
                return (int)math.hash(new int3(gameObjectId.GetHashCode(), worldSequenceId.GetHashCode(), hasWorld ? 1 : 0));
                // can't use HashCode.Combine with burst, its result isn't the same bursted and non-bursted
                // return HashCode.Combine(gameObjectId.GetHashCode(), worldSequenceId, hasWorld);
            }
        }

        // This supports two types of mapping.
        // Prefabs where the EntityId+World key has both set. This allows having two keys with the same EntityId, but with different worlds. Useful for prefabs.
        // And runtime GameObjects. Those can only have one entity associated, so the key has its world set to default.
        internal NativeHashMap<GameObjectKey, MappedEntity> m_MappedEntities;
        NativeHashSet<EntityId> m_CurrentObjectInitializingCheck;

        public static GhostEntityMapping Create()
        {
            GhostEntityMapping toReturn = default;
            toReturn.m_MappedEntities = new(64, Allocator.Persistent);
            toReturn.m_CurrentObjectInitializingCheck = new(1, Allocator.Persistent);
            return toReturn;
        }

        public void Dispose()
        {
            if (m_MappedEntities.IsCreated)
                m_MappedEntities.Dispose();
            if (m_CurrentObjectInitializingCheck.IsCreated)
                m_CurrentObjectInitializingCheck.Dispose();
        }

        /// <summary>
        /// Lookup the entity reference for this GameObject.
        /// This will return null if the entity reference has not been created.
        /// </summary>
        /// <param name="gameObject">The object to lookup</param>
        /// <returns>An <see cref="EntityLink"/> for the object, or default if no mapping exists</returns>
        public static EntityLink LookupEntityReferenceGameObject(GameObject gameObject)
        {
            var entityId = gameObject.GetEntityId();
            return LookupEntityReference(GameObjectKey.GetForGameObject(gameObject.GetEntityId()));
        }

        /// <inheritdoc cref="LookupEntityReferenceGameObject(GameObject)"/>
        public static EntityLink LookupEntityReferenceGameObject(EntityId entityId)
        {
            return LookupEntityReference(GameObjectKey.GetForGameObject(entityId));
        }

        /// <inheritdoc cref="LookupEntityReferenceGameObject(GameObject)"/>
        public static EntityLink LookupEntityReferencePrefab(GameObject gameObject, WorldUnmanaged forWorld)
        {
            return LookupEntityReference(GameObjectKey.GetForPrefab(gameObject.GetEntityId(), forWorld));
        }

        /// <inheritdoc cref="LookupEntityReferenceGameObject(GameObject)"/>
        public static EntityLink LookupEntityReferencePrefab(EntityId gameObjectId, WorldUnmanaged forWorld)
        {
            return LookupEntityReference(GameObjectKey.GetForPrefab(gameObjectId, forWorld));
        }

        /// <inheritdoc cref="LookupEntityReferenceGameObject(GameObject)"/>
        private static EntityLink LookupEntityReference(GameObjectKey key)
        {
            ref var self = ref Netcode.Unmanaged.m_EntityMapping;
            if (self.m_MappedEntities.IsCreated && self.m_MappedEntities.TryGetValue(key, out var mappedEntity))
                return new EntityLink { World = mappedEntity.World, Entity = mappedEntity.Entity };
            return default;
        }

        /// <summary>
        /// Creates an entity or increments the ref counter for the entity associated with the given GameObject.
        /// There's separate methods for prefabs and GameObjects, as they'll be tracked differently.
        /// Prefab keys are tracked per world, while GameObjects are tracked globally (with a null world in their key). A single prefab can have multiple entities associated with it (per world), while
        /// a GameObject is already per world, so no need to include the world in its key, it'll be unique already.
        /// </summary>
        /// <param name="prefabObjectId"></param>
        /// <param name="transformId"></param>
        /// <param name="forWorld"></param>
        /// <returns></returns>
        internal static EntityLink AcquireEntityReferencePrefab(EntityId prefabObjectId, EntityId transformId, WorldUnmanaged forWorld)
        {
            return AcquireEntityReference(prefabObjectId, transformId, isPrefabGameObject: true, forWorld: forWorld);
        }

        /// <inheritdoc cref="AcquireEntityReferencePrefab"/>
        internal static EntityLink AcquireEntityReferenceGameObject(EntityId gameObjectId, EntityId transformId, EntityId prefabEntityId, WorldUnmanaged forWorld, Entity injectedEntity = default)
        {
            return AcquireEntityReference(gameObjectId, transformId, isPrefabGameObject: false, forWorld: forWorld, prefabId: prefabEntityId, injectedEntity: injectedEntity);
        }

        /// <inheritdoc cref="AcquireEntityReferencePrefab"/>
        private static EntityLink AcquireEntityReference(EntityId gameObjectId, EntityId transformId, bool isPrefabGameObject , WorldUnmanaged forWorld, EntityId prefabId = default, Entity injectedEntity = default)
        {
            ref var self = ref Netcode.Unmanaged.m_EntityMapping;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            if (self.m_CurrentObjectInitializingCheck.Contains(gameObjectId))
                throw new InvalidOperationException($"Already initializing object {EntityId.ToULong(gameObjectId)}, sanity check failed. This is an internal error, please raise a bug with unity if you see this.");
            self.m_CurrentObjectInitializingCheck.Add(gameObjectId);
            try
            {
#endif
                GameObjectKey mapKey;
                if (isPrefabGameObject)
                {
                    Assert.IsTrue(forWorld.IsCreated, "sanity check failed, when creating an entity for a prefab, a world must be specified");
                    mapKey = GameObjectKey.GetForPrefab(gameObjectId, forWorld);
                }
                else
                {
                    mapKey = GameObjectKey.GetForGameObject(gameObjectId);
                }
                if (self.m_MappedEntities.TryGetValue(mapKey, out var mappedEntity))
                {
                    ++mappedEntity.RefCount;
                    self.m_MappedEntities[mapKey] = mappedEntity;
                }
                else
                {
                    Assert.IsTrue(forWorld.IsCreated, "sanity check failed, the world to instantiate into should be known at this point");

                    var entity = injectedEntity;
                    if (injectedEntity == Entity.Null)
                    {
                        if (prefabId != default)
                        {
                            var prefabEntity = prefabId.EntityExt(isPrefab: true, forWorld);
                            if (prefabEntity == Entity.Null)
                                throw new InvalidOperationException("prefab GameObject was specified, but no associated prefab entity was found, have you registered your prefab?");
                            entity = forWorld.EntityManager.Instantiate(prefabEntity);
                        }
                        else
                            entity = forWorld.EntityManager.CreateEntity();
                    }

                    Assert.IsTrue(entity != Entity.Null, "sanity check failed");

                    int transformIndex = -1;
                    if (!isPrefabGameObject)
                    {
                        // we only track runtime GameObject's transforms, we don't want to do useless iterations over prefab transforms
                        var trackingSingleton = ((NetcodeWorld)forWorld.EntityManager.World).TransformTracking;
                        transformIndex = trackingSingleton.AddGameObjectToTrack(gameObjectId, entity, transformId);
                    }

                    mappedEntity = new MappedEntity()
                    {
                        World = forWorld,
                        Entity = entity,
                        RefCount = 1,
                        TransformIndex = transformIndex
                    };

                    // We keep the key using forWorld which might be null, to keep the same consistent keying for prefab vs runtime ghosts
                    self.m_MappedEntities.Add(mapKey, mappedEntity);

                    forWorld.EntityManager.AddComponentData(mappedEntity.Entity, new GhostGameObjectLink(mapKey.gameObjectId, transformId));

                }

                return new EntityLink { World = mappedEntity.World, Entity = mappedEntity.Entity };
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            }
            finally
            {
                self.m_CurrentObjectInitializingCheck.Remove(gameObjectId);
            }
#endif
        }

        /// <summary>
        /// Release the entity reference for this GameObject.
        /// If the reference count goes to zero, the entity is destroyed.
        /// </summary>
        // TODO-release this is never used?
        // TODO-next@prefabRegistration make sure this is called whenever we unload a GameObject prefab
        public static void ReleasePrefabReference(GameObject prefab, World forWorld)
        {
            forWorld.EntityManager.GetComponentData<GhostBehaviour.GhostBehaviourTracking>(prefab.EntityExt(isPrefab: true, forWorld: forWorld.Unmanaged)).allBehaviourTypeInfo.Dispose();
            ReleaseEntityReference(GameObjectKey.GetForPrefab(prefab.GetEntityId(), forWorld.Unmanaged), forWorld.IsCreated);
        }

        /// <inheritdoc cref="ReleasePrefabReference"/>
        public static void ReleaseGameObjectEntityReference(GameObject gameObject, bool worldIsCreated)
        {
            ReleaseEntityReference(GameObjectKey.GetForGameObject(gameObject.GetEntityId()), worldIsCreated);
        }

        /// <inheritdoc cref="ReleasePrefabReference"/>
        public static void ReleaseGameObjectEntityReference(EntityId gameObjectId, bool worldIsCreated)
        {
            ReleaseEntityReference(GameObjectKey.GetForGameObject(gameObjectId), worldIsCreated);
        }

        /// <inheritdoc cref="ReleasePrefabReference"/>
        /// <param name="worldIsCreated">Whether to assume the world is created or not</param>
        /// <param name="gameObjectKey">The GameObject whose entity we're releasing</param>
        /// <param name="forceRelease">Forces the destruction of the associated entity, even if the ref count is > 0</param>
        private static EntityLink ReleaseEntityReference(GameObjectKey gameObjectKey, bool worldIsCreated)
        {
            ref var self = ref Netcode.Unmanaged.m_EntityMapping;
            if (self.m_MappedEntities.TryGetValue(gameObjectKey, out var mappedEntity))
            {
                if (--mappedEntity.RefCount > 0)
                    self.m_MappedEntities[gameObjectKey] = mappedEntity;
                else
                {
                    if (worldIsCreated)
                    {
                        var em = mappedEntity.World.EntityManager;

                        if (em.Exists(mappedEntity.Entity))
                        {
                            em.RemoveComponent<GhostGameObjectLink>(mappedEntity.Entity); // This is the right way to destroy a ghost, so we remove the component directly here
                            em.DestroyEntity(mappedEntity.Entity);
                        }
                        var trackingSingleton = ((NetcodeWorld)em.World).TransformTracking;
                        trackingSingleton.RemoveGameObjectToTrack(mappedEntity);
                    }
                    self.m_MappedEntities.Remove(gameObjectKey); // needs to happen after, some remove methods in the if above require that mapping
                }
            }
            return default;
        }

        // needs to happen after usual release, some remove methods in the if above require that mapping
        public static void ForceReleaseOnWorldDestroy(EntityId gameObjectId)
        {
            ref var self = ref Netcode.Unmanaged.m_EntityMapping;
            self.m_MappedEntities.Remove(GameObjectKey.GetForGameObject(gameObjectId));
        }

        /// <summary>
        /// Represents a link between a GameObject and an entity and its associated world.
        /// </summary>
        public struct EntityLink : IEquatable<EntityLink>
        {
            public WorldUnmanaged World;
            public Entity Entity;

            public readonly bool WasInitialized => Entity != Entity.Null && World.IsCreated;
            public readonly bool Equals(EntityLink other)
            {
                if (!this.WasInitialized || !other.WasInitialized) return this.WasInitialized == other.WasInitialized; // avoid the null ref with world checks if either is not initialized
                return Entity == other.Entity && World.EntityManager.Equals(other.World.EntityManager);
            }

            public readonly override bool Equals(object obj) => obj is EntityLink other && Equals(other);
            public readonly override int GetHashCode() => (World, Entity).GetHashCode();
            public static bool operator ==(EntityLink left, EntityLink right) => left.Equals(right);
            public static bool operator !=(EntityLink left, EntityLink right) => !left.Equals(right);

            public FixedString512Bytes ToFixedString()
            {
                if (this == default) return "default";
                FixedString512Bytes toRet = this.Entity.ToFixedString();
                toRet.Append(" world:");
                toRet.Append(this.World.Name);
                return toRet;
            }

            public override string ToString()
            {
                return ToFixedString().ToString();
            }
        }
    }

    /// <summary>
    /// Utilities to use entity mapping directly on GameObjects. Should be useless once entities integration comes in.
    /// </summary>
    internal static class MappingExtensions
    {
        /// <inheritdoc cref="EntityExt(UnityEngine.GameObject,bool,Unity.Entities.WorldUnmanaged)"/>
        public static Entity EntityExt(this GhostObject self, WorldUnmanaged forWorld = default)
        {
            if (self.IsPrefab())
                return GhostEntityMapping.LookupEntityReferencePrefab(self.gameObject, forWorld).Entity;
            return GhostEntityMapping.LookupEntityReferenceGameObject(self.gameObject).Entity;
        }

        /// <inheritdoc cref="EntityExt(UnityEngine.GameObject,bool,Unity.Entities.WorldUnmanaged)"/>
        public static Entity EntityExt(this EntityId entityId, bool isPrefab, WorldUnmanaged forWorld = default)
        {
            if (isPrefab)
                return GhostEntityMapping.LookupEntityReferencePrefab(entityId, forWorld).Entity;
            return GhostEntityMapping.LookupEntityReferenceGameObject(entityId).Entity;
        }

        /// <summary>
        /// Gets the associated entity mapped with a GameObject. This should be removed with entities integration.
        /// </summary>
        public static Entity EntityExt(this GameObject go, bool isPrefab, WorldUnmanaged forWorld = default)
        {
            if (isPrefab)
                return GhostEntityMapping.LookupEntityReferencePrefab(go, forWorld).Entity;
            return GhostEntityMapping.LookupEntityReferenceGameObject(go).Entity;
        }

        /// <summary>
        /// Returns the world currently mapped with this runtime GameObject
        /// Note that this is currently invalid for prefab GameObjects.
        /// </summary>
        /// <param name="go"></param>
        /// <returns></returns>
        public static World WorldExt(this GameObject go)
        {
            return GhostEntityMapping.LookupEntityReferenceGameObject(go).World.EntityManager.World;
        }
    }
}
