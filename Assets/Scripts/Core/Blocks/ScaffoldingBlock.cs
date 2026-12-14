using System.Globalization;
using Core.Block;
using UnityEngine;

public class ScaffoldingBlock : Block
{
    public static float PlacementHeight { get; private set; } = 1f;
    public static bool PlaceVertical { get; private set; }
    
    public ScaffoldingBlock(byte id, string name, MaterialProperties material, int top, int side, int bottom, int front = -1) : base(id, name, material, top, side, bottom, front)
    {
        SetShape(BlockShapes.Scaffolding);
        isTransparent = true;
        isStrechy = true;
        SetDefaultState(new BlockStateContainer().With(BlockStateKeys.HeightState,
                "1").
            With(BlockStateKeys.DirectionalFacing, DirectionalFacing.Up));
    }

    public override BlockStateContainer GetStateForPlacement(BlockPlacementContext context)
    {
        string facing = context.PlacementFace == Vector3Int.down
            ? DirectionalFacing.Down
            : DirectionalFacing.Up;

        if (PlaceVertical && context.Player != null)
            facing = GetHorizontalFacingTowardPlayer(context.Player);

        string height = PlacementHeight.ToString("0.###", CultureInfo.InvariantCulture);

        return new BlockStateContainer()
            .With(BlockStateKeys.HeightState, height)
            .With(BlockStateKeys.DirectionalFacing, facing);
    }

    public static void SetPlacementHeight(float height)
    {
        PlacementHeight = Mathf.Clamp(height, 0.1f, 1f);
    }

    public static void SetPlacementMode(bool placementMode)
    {
        PlaceVertical = placementMode;
    }
}
