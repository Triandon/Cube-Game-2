using Core.Block;
using Core.Item;
using Player;
using UnityEngine;

namespace Core.Blocks
{
    public class PipeBlock : Block.Block
    {
        
        private static readonly string[] Directions = { "north", "east", "south", "west", "up", "down" };
        private const int North = 1, East = 2, South = 4, West = 8, Up = 16, Down = 32;
        private static readonly int[] Presets =
        {
            0,
            North | South,
            North | East,
            North | East | West,
            North | East | South | West,
            North | East | South | West | Up | Down
        };
        
        public PipeBlock(byte id, string name, MaterialProperties material,int top, int side, int bottom, int front = -1) : base(id, name, material,top, side, bottom, front)
        {
            SetBlockStateModel("pipe");
            
            SetDefaultState(new BlockStateContainer().With(BlockStateKeys.WidthState, "0.5").
                With(BlockStateKeys.DirectionalFacing, DirectionalFacing.North));
        }

        public override BlockStateContainer GetStateForPlacement(BlockPlacementContext context)
        {
            return CreateDefaultState().With(BlockStateKeys.DirectionalFacing,
                GetHorizontalFacingTowardPlayer(context.Player));
        }

        public override bool OnActivated(Vector3Int position, BlockStateContainer state, Block.Block block, Transform player, ChunkManager cm)
        {
            PlayerEntity playerE = player.GetComponent<PlayerEntity>();
            ItemStack heldStack = playerE != null
                ? playerE.GetHeldItemStack()
                : ItemStack.Empty;

            if (heldStack != null && !heldStack.IsEmpty) return false;

            cm.UpdateBlockStates(position, CycleConnections);

            return true;
        }
        
        private static void CycleConnections(BlockStateContainer state)
        {
            int current = 0;
            for (int i = 0; i < Directions.Length; i++)
                if (state.GetState(Directions[i]) == "true")
                    current |= 1 << i;

            int next = Presets[(System.Array.IndexOf(Presets, current) + 1) % Presets.Length];
            for (int i = 0; i < Directions.Length; i++)
                state.SetState(Directions[i], (next & (1 << i)) != 0 ? "true" : "false");
        }
    }
}
