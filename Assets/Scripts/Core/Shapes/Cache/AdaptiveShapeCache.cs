using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Core.Shapes.Data;

namespace Core.Shapes.Cache
{
    internal sealed class AdaptiveShapeCache
    {
        // Includes the dictionary node, key, entry and a bucket/resize allowance.
        private const int EntryBytes = 256;
        private sealed class Entry
        {
            internal long Requests;
            internal long Uses;
            internal volatile BakedShape Shape;
        }

        private readonly ConcurrentDictionary<GeometryKey, Entry> entries = new ConcurrentDictionary<GeometryKey, Entry>();
        private readonly object changes = new object();
        private readonly GeometryOptions options;
        private long bytes;
        private int templates, candidates, evicted;
        internal long Budget => (long)options.maximumAdaptiveMiB * 1024 * 1024;
        internal long Bytes => Interlocked.Read(ref bytes);
        internal int Count => Volatile.Read(ref templates);
        internal int Candidates => Volatile.Read(ref candidates);
        internal int Evictions => Volatile.Read(ref evicted);

        internal AdaptiveShapeCache(GeometryOptions options) => this.options = options;

        // Only structural changes take the lock. Published shapes are immutable. A worker
        // retaining a reference can safely finish its mesh after the entry has been evicted.
        internal BakedShape Resolve(GeometryKey key, out bool hit)
        {
            hit = false;
            if (!entries.TryGetValue(key, out var entry))
            {
                lock (changes)
                {
                    if (!entries.TryGetValue(key, out entry) &&
                        candidates < options.maximumTrackedCandidates && bytes + EntryBytes <= Budget)
                    {
                        entry = new Entry();
                        entries[key] = entry;
                        bytes += EntryBytes;
                        candidates++;
                    }
                }
            }
            if (entry == null) return ShapeGenerator.Generate(key);
            var shape = entry.Shape;
            if (shape != null)
            {
                Interlocked.Increment(ref entry.Uses);
                hit = true;
                return shape;
            }

            long requests = Interlocked.Increment(ref entry.Requests);
            shape = ShapeGenerator.Generate(key);
            if (requests < options.adaptiveCacheThreshold || Count >= options.maximumCachedTemplates ||
                Bytes + shape.EstimatedBytes > Budget) return shape;

            // Reuse the threshold generation. Racing generators can publish only once.
            lock (changes)
            {
                if (entry.Shape != null) return entry.Shape;
                if (templates < options.maximumCachedTemplates && bytes + shape.EstimatedBytes <= Budget &&
                    entries.TryGetValue(key, out var current) && current == entry)
                {
                    bytes += shape.EstimatedBytes;
                    templates++;
                    candidates--;
                    entry.Shape = shape;
                }
            }
            return shape;
        }

        internal void Maintain()
        {
            if (Bytes < Budget * 4 / 5) return;
            lock (changes)
            {
                var leastUsed = new List<(GeometryKey key, long uses)>(11);
                foreach (var pair in entries)
                {
                    if (pair.Value.Shape == null) continue;
                    long uses = Interlocked.Read(ref pair.Value.Uses);
                    int i = leastUsed.Count;
                    while (i > 0 && leastUsed[i - 1].uses > uses) i--;
                    if (i == 10) continue;
                    leastUsed.Insert(i, (pair.Key, uses));
                    if (leastUsed.Count > 10) leastUsed.RemoveAt(10);
                }

                foreach (var item in leastUsed)
                {
                    if (!entries.TryRemove(item.key, out var entry)) continue;
                    bytes -= EntryBytes + entry.Shape.EstimatedBytes;
                    templates--;
                    evicted++;
                }
            }
        }
    }
}
