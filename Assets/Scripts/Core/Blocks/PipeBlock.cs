using Core.Block;
using Core.Item;
using Player;
using UnityEngine;

namespace Core.Blocks
{
    public class PipeBlock : Block.Block
    {
        
        // Keep the same order as the preset bits. The unrotated connector extends along +Z.
        private static readonly (string Key, Vector3Int Offset, string Opposite)[] Directions =
        {
            ("north", Vector3Int.forward, "south"),
            ("east",  Vector3Int.right,   "west"),
            ("south", Vector3Int.back,    "north"),
            ("west",  Vector3Int.left,    "east"),
            ("up",    Vector3Int.up,      "down"),
            ("down",  Vector3Int.down,    "up")
        };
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

        // The new state is still private to placement. Existing pipes may be in a worker's
        // mesh snapshot, so update their facing side through the world's copy-on-write API.
        internal void UpdateConnections(ChunkManager world, Vector3Int position, BlockStateContainer placedState)
        {
            foreach (var direction in Directions)
            {
                Vector3Int neighbor = position + direction.Offset;
                if (world.GetBlockAtWorldPos(neighbor) != id)
                    continue;

                placedState?.SetState(direction.Key, "true");
                world.SetBlockState(neighbor, direction.Opposite, placedState != null ? "true" : "false");
            }
        }

        public override bool OnActivated(Vector3Int position, BlockStateContainer state, Block.Block block, Transform player, ChunkManager cm)
        {
            PlayerEntity playerE = player.GetComponent<PlayerEntity>();
            ItemStack heldStack = playerE != null
                ? playerE.GetHeldItemStack()
                : ItemStack.Empty;

            if (heldStack != null && !heldStack.IsEmpty) return false;

            int connected = 0;
            for (int i = 0; i < Directions.Length; i++)
                if (cm.GetBlockAtWorldPos(position + Directions[i].Offset) == id)
                    connected |= 1 << i;

            cm.UpdateBlockStates(position, current => CycleConnections(current, connected));

            return true;
        }
        
        private static void CycleConnections(BlockStateContainer state, int connected)
        {
            int current = 0;
            for (int i = 0; i < Directions.Length; i++)
                if (state.GetState(Directions[i].Key) == "true")
                    current |= 1 << i;

            // Skip presets that would break a live link. Wrap back to just the real connections.
            int next = connected;
            for (int i = System.Array.IndexOf(Presets, current) + 1; i < Presets.Length; i++)
            {
                if ((Presets[i] & connected) != connected)
                    continue;

                next = Presets[i];
                break;
            }

            for (int i = 0; i < Directions.Length; i++)
                state.SetState(Directions[i].Key, (next & (1 << i)) != 0 ? "true" : "false");
        }
    }
}
