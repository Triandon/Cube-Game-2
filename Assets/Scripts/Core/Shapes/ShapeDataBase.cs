namespace Core.Shapes
{
    public static class ShapeDataBase
    {
        public static void Init()
        {
            // Basic geometric shapes

            RegisterShape(
                BlockShapes.Ramp,
                CreateRamp(),
                RotationMode.Horizontal
            );

            RegisterShape(
                BlockShapes.CornerRamp,
                CreateCornerRamp(),
                RotationMode.Horizontal
            );

            RegisterShape(
                BlockShapes.InvertedCornerRamp,
                CreateInvertedCornerRamp(),
                RotationMode.Horizontal
            );

            RegisterShape(
                BlockShapes.Pyramid,
                CreatePyramid(),
                RotationMode.None
            );

            // Adjustable geometric shapes

            RegisterSlabs();
            RegisterScaffolding();
            RegisterPoles();
            RegisterTreeTrunks();
        }
        
        private static void RegisterScaffolding()
        {
            for (int i = 1; i <= 10; i++)
            {
                RegisterShape(
                    BlockShapes.Scaffolding,
                    CreateCuboid(
                        width: 1f,
                        height: i / 10f,
                        depth: 1f
                    ),
                    RotationMode.SixDirections,
                    stretchUV: true
                );
            }
        }
    
        private static void RegisterSlabs()
        {
            RegisterShape(
                BlockShapes.Slab,
                CreateCuboid(
                    width: 1f,
                    height: 0.5f,
                    depth: 1f
                ),
                RotationMode.SixDirections,
                stretchUV: false
            );
        }
    
    }
    
}
