using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Core.Shapes.Data;
using UnityEngine;

namespace Core.Shapes.Diagnostics
{
    internal static class GeometryReportWriter
    {
        internal static void Export(string report)
        {
            try
            {
                string path = Path.Combine(global::UnityEngine.Application.persistentDataPath, "GeometryHealthReport.txt");
                File.WriteAllText(path, report, Encoding.UTF8);
                Debug.Log($"Geometry report saved to {path}");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogError($"Could not export geometry report: {e.Message}");
            }
        }

        private static string Percent(long value, long total) =>
            total == 0 ? "n/a" : $"{100d * value / total:F2}%";

        internal static string Build(ShapeRegistry registry, GeometryStatistics[] stats,
            TimeSpan elapsed, int initialEvictions)
        {
            var options = registry.Options;
            var cache = registry.Adaptive;
            var text = new StringBuilder();
            void Header(string title)
            {
                text.AppendLine("════════════════════════════════════════════════════════");
                text.AppendLine("    " + title);
                text.AppendLine("════════════════════════════════════════════════════════");
            }
            void Row(string label, object value) => text.AppendLine($"{label,-33}{value,20}");

            long requests = stats.Sum(s => s.Requests), hits = stats.Sum(s => s.Hits);
            long chunks = stats.Sum(s => s.Chunks);
            var unused = new Dictionary<string, int>();
            long unusedBytes = 0;
            if (options.trackUnusedTemplates)
            {
                foreach (var template in registry.Templates)
                {
                    if (stats.Any(s => s.Usage != null && s.Usage[template.StaticIndex] != 0)) continue;
                    string group = template.Key.Type.ToString();
                    unused.TryGetValue(group, out int count);
                    unused[group] = count + 1;
                    unusedBytes += template.EstimatedBytes;
                }
                foreach (var pair in registry.Greedy.Templates)
                {
                    int scale = pair.Key >> 16;
                    int slot = ((pair.Key >> 8) & 255) * GeometryStatistics.Side + (pair.Key & 255);
                    for (int d = 0; d < 6; d++)
                    {
                        if (stats.Any(s => s.Scale == scale && (s.UsedDirections[slot] & (1 << d)) != 0)) continue;
                        unused.TryGetValue("Greedy quads", out int count);
                        unused["Greedy quads"] = count + 1;
                        unusedBytes += 176 + 16 * pair.Value[d].Vertices.Length;
                    }
                }
            }

            int unusedCount = unused.Values.Sum();
            string health = requests == 0 ? "NO DATA" :
                unusedCount >= options.unusedCriticalThreshold ? "INVESTIGATE" :
                unusedCount >= options.unusedWarningThreshold ? "WARNING" :
                hits >= requests * .95 ? "EXCELLENT" : "REVIEW COVERAGE";
            Header("GEOMETRY HEALTH REPORT");
            Row("Session duration", elapsed.ToString(@"hh\:mm\:ss"));
            Row("Chunks meshed", $"{chunks:N0}");
            Row("Chunks per second", $"{chunks / Math.Max(.001, elapsed.TotalSeconds):F2}");
            Row("Geometry requests", $"{requests:N0}");
            Row("Static templates", registry.Templates.Count);
            Row("Adaptive templates", cache.Count);
            Row("Tracked candidates", cache.Candidates);
            Row("Greedy templates", registry.Greedy.Count);
            Row("Unused templates", options.trackUnusedTemplates ? unusedCount.ToString() : "disabled");
            Row("Adaptive memory (estimated)", $"{cache.Bytes / 1048576d:F3} / {options.maximumAdaptiveMiB} MiB");
            Row("Static shape memory (estimated)", $"{registry.Templates.Sum(s => s.EstimatedBytes) / 1048576d:F3} MiB");
            Row("Overall baked coverage", Percent(hits, requests));
            Row("System health", health);
            text.AppendLine("One request per cube face, merged quad or special shape. JSON models excluded.");
            Row("Cube template hits", stats.Sum(s => s.CubeHits));
            Row("Static shape hits", stats.Sum(s => s.StaticHits));
            Row("Adaptive hits", stats.Sum(s => s.AdaptiveHits));
            Row("Dynamic shapes", stats.Sum(s => s.Generated));
            Row("Invalid shape fallbacks", stats.Sum(s => s.Invalid));
            Row("Greedy hits", stats.Sum(s => s.GreedyHits));
            Row("Dynamic quads", stats.Sum(s => s.GreedyMisses));

            Header("FREQUENTLY MISSING TEMPLATES");
            var missing = new Dictionary<(BlockShapes, GeometryKey), long>();
            foreach (var worker in stats)
            {
                lock (worker.Missing)
                {
                    foreach (var entry in worker.Missing)
                    {
                        missing.TryGetValue(entry.Key, out long n);
                        missing[entry.Key] = n + entry.Value;
                    }
                }
            }
            var rows = new List<(string description, long count, string code)>();
            foreach (var pair in missing)
            {
                var (preset, key) = pair.Key;
                string suggestion = $"registry.Register(BlockShapes.{preset}, RotationMode.SixDirections, " +
                    $"{key.Width}, {key.Height}, {(key.StretchUV ? "true" : "false")}, {(key.Centered ? "true" : "false")});";
                rows.Add(($"{preset} {key}", pair.Value, suggestion));
            }
            int side = GeometryStatistics.Side;
            for (int i = 0; i < side * side; i++)
            {
                long n = stats.Sum(s => s.MissingQuads?[i] ?? 0);
                if (n > 0) rows.Add(($"Greedy {i / side}x{i % side}", n, $"registry.Greedy.Register({i / side}, {i % side});"));
            }
            var top = rows.OrderByDescending(r => r.count).Take(25).ToArray();
            text.AppendLine("Shape / size (thousandths, greedy in cells)                 Requests   Coverage gain");
            foreach (var row in top) text.AppendLine($"{row.description,-57} {row.count,10:N0}   {Percent(row.count, requests)}");
            if (top.Length == 0) text.AppendLine("No recorded misses.");
            Row("Untracked shape misses", stats.Sum(s => s.Omitted));
            if (options.generateCodeSuggestions && top.Length != 0)
            {
                text.AppendLine("\nSuggested registrations for ShapeDataBase");
                foreach (string code in top.Select(r => r.code).Distinct()) text.AppendLine(code);
            }

            Header("UNUSED TEMPLATE REPORT");
            if (options.trackUnusedTemplates)
            {
                Row("Unused templates", unusedCount);
                Row("Unused memory (estimated)", $"{unusedBytes / 1048576d:F3} MiB");
                foreach (var pair in unused.OrderByDescending(x => x.Value)) Row(pair.Key, pair.Value);
            }
            else text.AppendLine("Tracking disabled.");

            Header("MESH GENERATION PERFORMANCE");
            if (options.trackPerformance && chunks > 0)
            {
                var histogram = new long[stats[0].Histogram.Length];
                foreach (var worker in stats)
                    for (int i = 0; i < histogram.Length; i++) histogram[i] += worker.Histogram[i];
                string Percentile(double fraction)
                {
                    long target = (long)Math.Ceiling(chunks * fraction);
                    for (int i = 0; i < histogram.Length - 1; i++)
                        if ((target -= histogram[i]) <= 0) return $"{(i <= 1000 ? i / 100d : i - 990):F2} ms";
                    return ">1000 ms";
                }
                Row("Average mesh time", $"{GeometryStatistics.Milliseconds(stats.Sum(s => s.TotalTicks)) / chunks:F3} ms");
                Row("Median mesh time (approx.)", Percentile(.5));
                Row("95th percentile (approx.)", Percentile(.95));
                Row("Slowest chunk", $"{GeometryStatistics.Milliseconds(stats.Max(s => s.Slowest)):F3} ms");
            }
            else text.AppendLine("No timing data.");
            Row("Baked geometry requests", Percent(hits, requests));
            Row("Dynamic geometry requests", Percent(requests - hits - stats.Sum(s => s.Invalid), requests));
            Row("Adaptive cache evictions", cache.Evictions - initialEvictions);
            Row("Duplicate templates avoided", registry.Duplicates);
            if (options.separateStatisticsPerLOD)
            {
                Header("PER LOD");
                foreach (var group in stats.GroupBy(s => s.Scale).OrderBy(g => g.Key))
                {
                    long total = group.Sum(s => s.Requests);
                    text.AppendLine($"Scale {group.Key}: {group.Sum(s => s.Chunks):N0} chunks, {total:N0} requests, " +
                        $"{Percent(group.Sum(s => s.Hits), total)} baked");
                }
            }
            return text.ToString();
        }
    }
}