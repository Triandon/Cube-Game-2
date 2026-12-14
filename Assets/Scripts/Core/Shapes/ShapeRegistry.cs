using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using Core.Block;
using Core.Shapes.Cache;
using Core.Shapes.Data;
using Core.Shapes.Diagnostics;
using UnityEngine;

namespace Core.Shapes
{
    public sealed class ShapeRegistry
    {
        public static ShapeRegistry Current { get; private set; }
        internal static readonly BakedFace[] CubeFaces = GreedyQuadRegistry.BakeFaces(1, 1, 1);
        internal readonly GreedyQuadRegistry Greedy = new GreedyQuadRegistry();
        internal readonly GeometryOptions Options;
        internal readonly AdaptiveShapeCache Adaptive;
        internal readonly List<BakedShape> Templates = new List<BakedShape>();
        internal int Duplicates { get; private set; }
        internal volatile GeometryDiagnostics Diagnostics;
    

        private readonly Dictionary<GeometryKey, BakedShape> shared = new Dictionary<GeometryKey, BakedShape>();
        // Slots are hints for common dimensions. Compare the complete key before using one.
        private readonly (GeometryKey key, BakedShape shape)[][] direct =
            new (GeometryKey, BakedShape)[(int)BlockShapes.Cuboid + 1][];
        private readonly Dictionary<BakedShape, BakedShape> startupIndex;
        private readonly ConcurrentDictionary<BlockShapes, byte> errors = new ConcurrentDictionary<BlockShapes, byte>();
        private float nextCleanup;

        public ShapeRegistry(GeometryOptions options)
        {
            Options = options.Snapshot();
            Adaptive = new AdaptiveShapeCache(Options);
            startupIndex = new Dictionary<BakedShape, BakedShape>(new BakedShape.ContentComparer());
            ShapeDataBase.Init(this);
            startupIndex = null; // Release the content index before publishing to workers.
            ResetStatistics();
        }

        internal static ShapeRegistry StartSession(GeometryOptions options, float now)
        {
            var registry = new ShapeRegistry(options);
            registry.nextCleanup = now + registry.Options.cacheCleanupSeconds;
            Current = registry;
            return registry;
        }

        internal void Tick(float now)
        {
            if (now < nextCleanup) return;
            nextCleanup = now + Options.cacheCleanupSeconds;
            Adaptive.Maintain();
        }

        internal void EndSession(bool export)
        {
            if (Current != this) return;
            Current = null;
            if (export) ExportReport();
        }

        public void ResetStatistics() => Diagnostics = Options.enableDiagnostics ? new GeometryDiagnostics(this) : null;
        public string GenerateReport() => Diagnostics?.Report() ?? "Geometry diagnostics are disabled.";        
        public void ExportReport()
        {
            if (Diagnostics != null) GeometryReportWriter.Export(GenerateReport());
        }

        private static int Slot(BlockShapes preset, GeometryKey key)
        {
            switch (preset)
            {
                case BlockShapes.Scaffolding: return (key.Height / 100) * 6 + (int)key.Facing;
                case BlockShapes.Pole: return key.Width / 100;
                case BlockShapes.TreeTrunk: return key.Width / 25;
                default: return (int)key.Facing;
            }
        }

        internal void Register(BlockShapes preset, RotationMode mode, int width = 1000, int height = 1000,
            bool stretchUV = false, bool centered = false)
        {
            if (startupIndex == null) throw new InvalidOperationException("Register shapes only during startup.");
            int rotations = mode == RotationMode.SixDirections ? 6 : mode == RotationMode.Horizontal ? 4 : 1;
            for (int i = 0; i < rotations; i++)
            {
                var facing = mode == RotationMode.None ? ShapeFacing.Up : (ShapeFacing)i;
                try
                {
                    if (width < 1 || width > 1000 || height < 1 || height > 1000)
                        throw new ArgumentOutOfRangeException(nameof(width), "Dimensions must be in 1..1000.");
                    var key = Key(preset, width, height, facing, stretchUV, centered);
                    if (!shared.TryGetValue(key, out var shape))
                    {
                        var generated = ShapeGenerator.Generate(key, Templates.Count);
                        if (!startupIndex.TryGetValue(generated, out shape))
                        {
                            shape = generated;
                            startupIndex.Add(shape, shape);
                            Templates.Add(shape);
                        }
                        else Duplicates++;
                        shared.Add(key, shape);
                    }
                    else Duplicates++;

                    int slot = Slot(preset, key);
                    ref var slots = ref direct[(int)preset];
                    if (slots == null || slots.Length <= slot) Array.Resize(ref slots, slot + 1);
                    slots[slot] = (key, shape);
                }
                catch (ArgumentException e) { ReportError(preset, e.Message); }
            }
        }

        private static GeometryKey Key(BlockShapes preset, int width, int height, ShapeFacing facing,
            bool stretchUV, bool centered)
        {
            switch (preset)
            {
                case BlockShapes.Ramp: return new GeometryKey(GeometryType.Ramp, facing: facing);
                case BlockShapes.CornerRamp: return new GeometryKey(GeometryType.CornerRamp, facing: facing);
                case BlockShapes.InvertedCornerRamp: return new GeometryKey(GeometryType.InvertedCornerRamp, facing: facing);
                case BlockShapes.Pyramid: return new GeometryKey(GeometryType.Pyramid);
                case BlockShapes.Slab:
                case BlockShapes.Scaffolding:
                case BlockShapes.Pole:
                case BlockShapes.TreeTrunk:
                case BlockShapes.HumanHead:
                case BlockShapes.Cuboid:
                    return new GeometryKey(GeometryType.Cuboid, width, height, width, facing, stretchUV, centered);
                default: throw new ArgumentException("Unknown shape preset.");
            }
        }

        private static int Dimension(string value, int fallback, bool allowOvergrowth = false)
        {
            if (value == null) return fallback;
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ||
                float.IsNaN(number) || float.IsInfinity(number) || number <= 0 ||
                (number > 1.0001f && !allowOvergrowth)) return 0;
            // Growing poles can keep their logical width above the full voxel size.
            return Mathf.RoundToInt(Mathf.Min(number, 1f) * 1000f);
        }

        private static ShapeFacing Facing(string value)
        {
            switch (value)
            {
                case "north": return ShapeFacing.North;
                case "east": return ShapeFacing.East;
                case "south": return ShapeFacing.South;
                case "west": return ShapeFacing.West;
                case "down": return ShapeFacing.Down;
                default: return ShapeFacing.Up;
            }
        }

        internal BakedShape Resolve(Block.Block block, BlockStateContainer state, GeometryStatistics stats)
        {
            var preset = block.Shape;
            // The legacy transparent, state-driven cube is a variable cuboid.
            if (preset == BlockShapes.Cube) preset = BlockShapes.Cuboid;
            if ((uint)preset >= direct.Length || preset == BlockShapes.None || preset == BlockShapes.Hex)
                return ReportError(preset, "No generator for this shape.");

            var facing = Facing(state?.GetState(BlockStateKeys.DirectionalFacing));
            bool ramp = preset == BlockShapes.Ramp || preset == BlockShapes.CornerRamp ||
                        preset == BlockShapes.InvertedCornerRamp;
            if (ramp && facing > ShapeFacing.West) facing = ShapeFacing.North;
            int w = 1000, h = 1000;
            if (!ramp && preset != BlockShapes.Pyramid)
            {
                w = Dimension(state?.GetState(BlockStateKeys.WidthState), 1000, preset == BlockShapes.Pole);
                h = Dimension(state?.GetState(BlockStateKeys.HeightState), preset == BlockShapes.Slab ? 500 : 1000);
                if (w == 0 || h == 0) return ReportError(preset, "Invalid dimensions.");
            }
            var key = Key(preset, w, h, facing, block.isStrechy, block.isCentered);
            var slots = direct[(int)preset];
            int index = Slot(preset, key);
            var shape = slots != null && index < slots.Length && slots[index].key.Equals(key)
                ? slots[index].shape : null;
            if (shape != null || shared.TryGetValue(key, out shape))
            {
                stats?.Static(shape.StaticIndex);
                return shape;
            }

            try
            {
                bool hit = false;
                shape = Options.enableAdaptiveCaching ? Adaptive.Resolve(key, out hit) : ShapeGenerator.Generate(key);
                if (hit) stats?.AdaptiveHit();
                else stats?.Dynamic(preset, key);
                return shape;
            }
            catch (ArgumentException e) { return ReportError(preset, e.Message); }
        }

        private BakedShape ReportError(BlockShapes preset, string reason)
        {
            if (errors.TryAdd(preset, 0))
                Debug.LogError($"Geometry for {preset}: {reason} Using tile 255.");
            return null;
        }
    }
}