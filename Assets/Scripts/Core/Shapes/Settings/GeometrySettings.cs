using System;
using UnityEngine;

namespace Core.Shapes
{
    [CreateAssetMenu(menuName = "Voxel/Geometry Settings")]
    public sealed class GeometrySettings : ScriptableObject
    {
        public GeometryOptions options = new GeometryOptions();
    }

    // Only this plain managed snapshot is used by chunk workers.
    [Serializable]
    public sealed class GeometryOptions
    {
        public bool enableStaticBaking = true;
        public bool enableAdaptiveCaching = true;
        public bool enableGreedyTemplates = true;
        [Min(1)] public int maximumAdaptiveMiB = 100;
        [Min(1)] public int adaptiveCacheThreshold = 100;
        [Min(1)] public int maximumCachedTemplates = 8192;
        [Min(1)] public int maximumTrackedCandidates = 16384;
        [Min(1)] public int cacheCleanupSeconds = 30;

        public bool enableDiagnostics = true;
        public bool trackShapeUsage = true;
        public bool trackGreedyDimensions = true;
        public bool trackPerformance = true;
        public bool trackUnusedTemplates = true;
        public bool generateCodeSuggestions = true;
        public bool separateStatisticsPerLOD = true;
        [Min(1)] public int unusedWarningThreshold = 250;
        [Min(1)] public int unusedCriticalThreshold = 500;

        internal GeometryOptions Snapshot()
        {
            var copy = (GeometryOptions)MemberwiseClone();
            copy.maximumAdaptiveMiB = Math.Max(1, maximumAdaptiveMiB);
            copy.adaptiveCacheThreshold = Math.Max(1, adaptiveCacheThreshold);
            copy.maximumCachedTemplates = Math.Max(1, maximumCachedTemplates);
            copy.maximumTrackedCandidates = Math.Max(1, maximumTrackedCandidates);
            copy.cacheCleanupSeconds = Math.Max(1, cacheCleanupSeconds);
            return copy;
        }
    }
}