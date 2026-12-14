using System;
using System.Collections.Generic;
using System.Diagnostics;
using Core.Shapes.Data;

namespace Core.Shapes
{
    // One writer per worker and LOD. Only missing-shape dictionaries need a snapshot
    // lock for live reports. No strings, timers or synchronization per cube/quad.
    internal sealed class GeometryStatistics
    {
        private readonly GeometryOptions options;
        internal readonly int Scale;
        internal long Chunks, CubeHits, CubeMisses, StaticHits, AdaptiveHits, Generated, GreedyHits, GreedyMisses;
        internal long Invalid;
        internal long Requests => Invalid + CubeHits + CubeMisses + StaticHits + AdaptiveHits + Generated + GreedyHits + GreedyMisses;
        internal long Hits => CubeHits + StaticHits + AdaptiveHits + GreedyHits;
        internal readonly long[] Usage;
        internal readonly long[] MissingQuads;
        internal readonly byte[] UsedDirections;
        internal readonly Dictionary<(BlockShapes, GeometryKey), long> Missing = new Dictionary<(BlockShapes, GeometryKey), long>();
        internal long Omitted;
        internal long TotalTicks, Slowest;
        private long start;
        // Quantiles rounded to 0.01 ms through 10 ms, then 1 ms through 1 second.
        internal readonly long[] Histogram;
        internal const int Side = Chunk.CHUNK_SIZE / 2 + 1;

        internal GeometryStatistics(ShapeRegistry registry, int scale)
        {
            options = registry.Options;
            Scale = scale;
            if (options.trackPerformance) Histogram = new long[1992];
            if (scale == 1 && options.trackUnusedTemplates) Usage = new long[registry.Templates.Count];
            if (scale > 1 && options.trackGreedyDimensions) MissingQuads = new long[Side * Side];
            if (scale > 1 && options.trackUnusedTemplates) UsedDirections = new byte[Side * Side];
        }

        internal void Begin()
        {
            if (Histogram != null) start = Stopwatch.GetTimestamp();
        }

        internal void Finish()
        {
            Chunks++;
            if (Histogram == null) return;
            long elapsed = Stopwatch.GetTimestamp() - start;
            TotalTicks += elapsed;
            Slowest = Math.Max(Slowest, elapsed);
            double ms = Milliseconds(elapsed);
            int bin = ms <= 10 ? (int)Math.Round(ms * 100) : 990 + (int)Math.Round(Math.Min(1001, ms));
            Histogram[bin]++;
        }

        internal static double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        internal void Cubes(int count, bool baked)
        {
            if (baked) CubeHits += count;
            else CubeMisses += count;
        }

        internal void Static(int index)
        {
            StaticHits++;
            if (Usage != null) Usage[index]++;
        }

        internal void AdaptiveHit() => AdaptiveHits++;

        internal void Dynamic(BlockShapes preset, GeometryKey key)
        {
            Generated++;
            if (!options.trackShapeUsage) return;
            lock (Missing)
            {
                var id = (preset, key);
                if (Missing.TryGetValue(id, out long n) || Missing.Count < options.maximumTrackedCandidates)
                    Missing[id] = n + 1;
                else Omitted++;
            }
        }

        internal void Greedy(int width, int height, int direction, bool baked)
        {
            int slot = width * Side + height;
            if (baked)
            {
                GreedyHits++;
                if (UsedDirections != null) UsedDirections[slot] |= (byte)(1 << direction);
            }
            else
            {
                GreedyMisses++;
                if (MissingQuads != null) MissingQuads[slot]++;
            }
        }
    }
}