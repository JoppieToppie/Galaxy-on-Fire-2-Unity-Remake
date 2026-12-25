using Unity.Entities;
using Unity.Mathematics;
using Unity.Netcode.PhysicsInternalAccess;
using UnityEngine;

namespace Unity.Netcode
{
    /// <summary>
    /// Only used on predicted Rigidbodies, tracking and rolling back predicted data
    /// Default variant
    /// </summary>
    [GhostComponent(SendTypeOptimization = GhostSendType.OnlyPredictedClients)]
    public struct GhostRigidbodyData : IComponentData
    {
        /// <summary>The linear velocity of the rigidbody.</summary>
        [GhostField(Quantization = 1000)] public float3 LinearVelocity;
        /// <summary>The angular velocity of the rigidbody.</summary>
        [GhostField(Quantization = 1000)] public float3 AngularVelocity;
        /// <summary>The time remaining before the rigidbody falls asleep.</summary>
        [GhostField] public float WakeCounter;
        /// <summary>Whether the rigidbody is kinematic.</summary>
        [GhostField] public bool IsKinematic;
        /// <summary>Whether the rigidbody is sleeping.</summary>
        [GhostField] public bool IsSleeping;

        // [GhostField(Quantization = 0)] public float3 AccumulatedForce;
        // TODO-next@physics users can sync forces? Useful for continuous forces, where we need to rollback to a previous "accumulated force" to replay. Need APIs from physics team to get forces without deltaTime
    }

    /// <summary>
    /// Variant of <see cref="GhostRigidbodyData"/> that replicates the values unquantized.
    /// </summary>
    [GhostComponentVariation(typeof(GhostRigidbodyData), "GameObject Rigidbody - Unquantized")]
    [GhostComponent(SendTypeOptimization = GhostSendType.OnlyPredictedClients)]
    public struct GhostRigidbodyDataMaxPrecision
    {
        /// <summary>The linear velocity of the rigidbody.</summary>
        [GhostField(Quantization = 0)] public float3 LinearVelocity;
        /// <summary>The angular velocity of the rigidbody.</summary>
        [GhostField(Quantization = 0)] public float3 AngularVelocity;
        /// <summary>The time remaining before the rigidbody falls asleep.</summary>
        [GhostField(Quantization = 0)] public float WakeCounter;
        /// <summary>Whether the rigidbody is kinematic.</summary>
        [GhostField] public bool IsKinematic;
        /// <summary>Whether the rigidbody is sleeping.</summary>
        [GhostField] public bool IsSleeping;

        // [GhostField(Quantization = 0)] public float3 AccumulatedForce;
        // TODO-next@physics users can sync forces? Useful for continuous forces, where we need to rollback to a previous "accumulated force" to replay. Need APIs from physics team to get forces without deltaTime
    }

    /// <summary>
    /// Variant of <see cref="GhostRigidbodyData"/> that replicates the values quantized to 0.1 mm precision.
    /// </summary>
    [GhostComponentVariation(typeof(GhostRigidbodyData), "GameObject Rigidbody - 0.1 mm Precision")]
    [GhostComponent(SendTypeOptimization = GhostSendType.OnlyPredictedClients)]
    public struct GhostRigidbodyDataMediumPrecision
    {
        /// <summary>The linear velocity of the rigidbody.</summary>
        [GhostField(Quantization = 10_000)] public float3 LinearVelocity;
        /// <summary>The angular velocity of the rigidbody.</summary>
        [GhostField(Quantization = 10_000)] public float3 AngularVelocity;
        /// <summary>The time remaining before the rigidbody falls asleep.</summary>
        [GhostField(Quantization = 10_000)] public float WakeCounter;
        /// <summary>Whether the rigidbody is kinematic.</summary>
        [GhostField] public bool IsKinematic;
        /// <summary>Whether the rigidbody is sleeping.</summary>
        [GhostField] public bool IsSleeping;

        // [GhostField(Quantization = 0)] public float3 AccumulatedForce;
        // TODO-next@physics users can sync forces? Useful for continuous forces, where we need to rollback to a previous "accumulated force" to replay. Need APIs from physics team to get forces without deltaTime
    }

    internal struct GhostRigidbodyGameObjectTracker : IComponentData
    {
        public UnityObjectRef<Rigidbody> Rigidbody;
    }

    // TODO-next@physics colliders: After discussion with Alex, we'd need to investigate if we support multiple colliders on the same GO. https://unity.slack.com/archives/C06TQ917D/p1783008713374639?thread_ts=1783007827.433019&cid=C06TQ917D there's some physics optimisations users may want to do with this. We could potentially use a IBufferElementData for colliders.
    // TODO-release@physics: supporting runtime destroy/add of Rigidbody https://unity.slack.com/archives/C06TQ917D/p1783008599708409?thread_ts=1783007827.433019&cid=C06TQ917D Can't think of use cases for it. If users create a bug report for it, we can potentially use an IEnableable component for Rigidbody and make users "pre-add" GhostRigidbody on the GO to say "this can eventually have a Rigidbody attached to it".
    // TODO-postRelease@physics: while we won't support joints for this mvp release, we'd want to eventually support those. A good example of a use case would be RV There Yet's truck winches. Where you can have a truck, balancing in emptiness tied to walls by winches, with players walking on it.
    // TODO-next@physics: test 1000 ghosts with prediction switching (with 50 predicted ghosts). Kinematic might be too heavy for the 950 kinematic ghosts this would result into.

    /// <summary>
    /// GhostBehaviour to be able to predict and sync GameObject Rigidbodies. Add this to your GameObject through the netcode checkbox on your Rigidbody
    /// to automatically predict and sync it.
    /// To reduce jitter, it's recommended to either use full precision transform syncing (using
    /// the <see cref="Unity.Netcode.GhostAuthoringInspectionComponent"/> (which will increase precision, but also increase bandwidth consumption)
    /// or enable prediction error smoothing.
    /// </summary>
    /// <remarks>
    /// For dynamic setups, it's recommended to use a broadphase type set to ABP in your physics project settings to get the most
    /// performance as possible, especially with prediction rollback and replay.
    /// </remarks>
    [AddComponentMenu("")]
    partial class GhostRigidbody : GhostBehaviour
    {
        private Rigidbody m_AttachedRigidbody;

        GhostComponentRef<GhostRigidbodyData> m_Data;
        GhostComponentRef<GhostRigidbodyGameObjectTracker> m_RigidbodyTracker;

        internal override void InternalOnGhostSpawn()
        {
            base.InternalOnGhostSpawn();
            m_AttachedRigidbody = GetComponent<Rigidbody>();
            var tracker = m_RigidbodyTracker.Read();
            tracker.Rigidbody.Value = m_AttachedRigidbody;
            m_RigidbodyTracker.Write(tracker);
            if (CanWriteState)
            {
                // init component data with GO values
                m_Data.Write(new GhostRigidbodyData()
                {
                    IsKinematic = m_AttachedRigidbody.isKinematic,
                    AngularVelocity = m_AttachedRigidbody.angularVelocity,
                    LinearVelocity = m_AttachedRigidbody.linearVelocity,
                    IsSleeping = m_AttachedRigidbody.IsSleeping(),
                    WakeCounter = m_AttachedRigidbody.GetWakeCounterInternal(),
                });
            }
        }
    }
}
