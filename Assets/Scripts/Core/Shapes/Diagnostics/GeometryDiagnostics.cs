using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Core.Shapes.Diagnostics
{
    internal sealed class GeometryDiagnostics
    {
        private readonly ShapeRegistry registry;
        private readonly Stopwatch elapsed = Stopwatch.StartNew();
        private readonly int initialEvictions;
        private readonly ThreadLocal<GeometryStatistics[]> workers =
            new ThreadLocal<GeometryStatistics[]>(() => new GeometryStatistics[5], true);

        internal GeometryDiagnostics(ShapeRegistry registry)
        {
            this.registry = registry;
            initialEvictions = registry.Adaptive.Evictions;
        }

        internal GeometryStatistics Begin(int scale)
        {
            int lod = scale == 1 ? 0 : scale == 2 ? 1 : scale == 4 ? 2 : scale == 8 ? 3 : 4;
            var stats = workers.Value[lod] ??= new GeometryStatistics(registry, scale);
            stats.Begin();
            return stats;
        }

        internal string Report()
        {
            var stats = workers.Values.SelectMany(worker => worker).Where(s => s != null).ToArray();
            return GeometryReportWriter.Build(registry, stats, elapsed.Elapsed, initialEvictions);
        }
    }
}
