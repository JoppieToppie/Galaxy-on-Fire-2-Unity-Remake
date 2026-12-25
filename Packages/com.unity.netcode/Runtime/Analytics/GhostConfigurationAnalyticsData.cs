#if UNITY_EDITOR
using System;

namespace Unity.Netcode.Analytics
{
    [Serializable]
    struct GhostConfigurationAnalyticsData : UnityEngine.Analytics.IAnalytic.IData
    {
        public string id;
        public string ghostMode;
        public string optimizationMode;
        public int prespawnedCount;
        public bool autoCommandTarget;
        public int variance;
        public int importance;
        public int maxSendRateHz;
        public bool hasOwner;
        public string supportedGhostModes;
        public bool trackInterpolationDelay;
        public bool ghostGroup;
        public bool usePreSerialization;
        public bool useSingleBaseline;
        public bool rollbackPredictedSpawnedGhostState;
        public bool rollbackPredictionOnStructuralChanges;
        public int snapshotHistorySize;
        public string fullTickSmoothing;
        public bool isGhostObject;
        // GhostObject-only settings, only meaningful when isGhostObject is true.
        public bool useUniformScale;
        public bool delaySpawning;
        public bool parentReplication;
        public bool skipAutomaticPrefabRegistration;

        public override string ToString()
        {
            return $"{nameof(id)}: {id}, " +
                   $"{nameof(ghostMode)}: {ghostMode}, " +
                   $"{nameof(optimizationMode)}: {optimizationMode}, " +
                   $"{nameof(prespawnedCount)}: {prespawnedCount}, " +
                   $"{nameof(autoCommandTarget)}: {autoCommandTarget}, " +
                   $"{nameof(importance)}: {importance}, " +
                   $"{nameof(maxSendRateHz)}: {maxSendRateHz}, " +
                   $"{nameof(variance)}: {variance}, " +
                   $"{nameof(hasOwner)}: {hasOwner}, " +
                   $"{nameof(supportedGhostModes)}: {supportedGhostModes}, " +
                   $"{nameof(trackInterpolationDelay)}: {trackInterpolationDelay}, " +
                   $"{nameof(ghostGroup)}: {ghostGroup}, " +
                   $"{nameof(usePreSerialization)}: {usePreSerialization}, " +
                   $"{nameof(useSingleBaseline)}: {useSingleBaseline}, " +
                   $"{nameof(rollbackPredictedSpawnedGhostState)}: {rollbackPredictedSpawnedGhostState}, " +
                   $"{nameof(rollbackPredictionOnStructuralChanges)}: {rollbackPredictionOnStructuralChanges}, " +
                   $"{nameof(snapshotHistorySize)}: {snapshotHistorySize}, " +
                   $"{nameof(fullTickSmoothing)}: {fullTickSmoothing}, " +
                   $"{nameof(isGhostObject)}: {isGhostObject}, " +
                   $"{nameof(useUniformScale)}: {useUniformScale}, " +
                   $"{nameof(delaySpawning)}: {delaySpawning}, " +
                   $"{nameof(parentReplication)}: {parentReplication}, " +
                   $"{nameof(skipAutomaticPrefabRegistration)}: {skipAutomaticPrefabRegistration}";
        }
    }
}
#endif
