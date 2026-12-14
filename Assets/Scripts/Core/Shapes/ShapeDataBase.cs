using Core.Shapes.Data;
using Core.TileEntities;
using UnityEngine;

namespace Core.Shapes
{
    // Presets are stable IDs usable in block constructors before the library is baked.
    public static class ShapeDataBase
    {
        public const BlockShapes Slab = BlockShapes.Slab;
        public const BlockShapes Scaffolding = BlockShapes.Scaffolding;
        public const BlockShapes Pole = BlockShapes.Pole;
        public const BlockShapes TreeTrunk = BlockShapes.TreeTrunk;
        public const BlockShapes HumanHead = BlockShapes.HumanHead;
        public const BlockShapes Ramp = BlockShapes.Ramp;
        public const BlockShapes CornerRamp = BlockShapes.CornerRamp;
        public const BlockShapes InvertedCornerRamp = BlockShapes.InvertedCornerRamp;
        public const BlockShapes Pyramid = BlockShapes.Pyramid;

        internal static void Init(ShapeRegistry registry)
        {
            if (registry.Options.enableStaticBaking)
            {
                registry.Register(Ramp, RotationMode.Horizontal);
                registry.Register(CornerRamp, RotationMode.Horizontal);
                registry.Register(InvertedCornerRamp, RotationMode.Horizontal);
                registry.Register(Pyramid, RotationMode.None);
                registry.Register(Slab, RotationMode.SixDirections, height: 500);
                for (int height = 100; height <= 1000; height += 100)
                    registry.Register(Scaffolding, RotationMode.SixDirections, height: height, stretchUV: true);
                for (int width = 500; width <= 1000; width += 100)
                    registry.Register(Pole, RotationMode.None, width, 1000, true);
                registry.Register(HumanHead, RotationMode.Horizontal, 500, 500, true, true);
                RegisterTreeTrunks(registry);
            }

            if (registry.Options.enableGreedyTemplates) RegisterGreedyShapes(registry);
        }

        private static void RegisterTreeTrunks(ShapeRegistry registry)
        {
            int step = Mathf.RoundToInt(TreeTrunkTile.WidthPerGrowthStep * 1000);
            for (int width = Mathf.RoundToInt(TreeTrunkTile.InitialWidth * 1000);
                 width <= Mathf.RoundToInt(TreeTrunkTile.MaximumWidth * 1000);
                 width += step)
            {
                float t = Mathf.InverseLerp(TreeTrunkTile.InitialWidth, TreeTrunkTile.FullHeightWidth, width / 1000f);
                int height = Mathf.RoundToInt(Mathf.Lerp(TreeTrunkTile.InitialHeight, 1f, t) * 1000);
                registry.Register(TreeTrunk, RotationMode.None, width, height, true, true);
            }

        }

        private static void RegisterGreedyShapes(ShapeRegistry registry)
        {
            // Add more later
            registry.Greedy.Register(1, 1);
            registry.Greedy.Register(1, 2);
            registry.Greedy.Register(2, 1);
            registry.Greedy.Register(1, 3);
            registry.Greedy.Register(3, 1);
        }
    }

}
