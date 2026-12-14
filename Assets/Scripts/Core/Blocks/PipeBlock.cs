using Core.Block;
using Core.Item;
using Core.TileEntities;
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

        public override bool HasTileEntity => true;
        public override TileEntity CreateTileEntity() => new PipeTile();

        public override BlockStateContainer GetStateForPlacement(BlockPlacementContext context)
        {
            // Writing the same ID keeps the existing tile, so OnLoad won't run again.
            BlockStateContainer state = null;
            if (World.Instance != null && World.Instance.TryGetComponent(out ChunkManager manager))
                state = manager.GetTileEntity<PipeTile>(context.Pos)?.State?.Copy();

            return (state ?? CreateDefaultState()).With(BlockStateKeys.DirectionalFacing,
                GetHorizontalFacingTowardPlayer(context.Player));
        }

        private sealed class PipeTile : TileEntity
        {
            public override void OnLoad() => UpdateConnections(true);

            // Chunk unload must leave the neighbouring pipes connected.
            public override void OnBlockRemoved() => UpdateConnections(false);

            private void UpdateConnections(bool connecting)
            {
                foreach (var direction in Directions)
                {
                    Vector3Int neighbor = Position + direction.Offset;
                    if (World.GetBlockAtWorldPos(neighbor) != BlockId)
                        continue;

                    if (connecting)
                        World.SetBlockState(Position, direction.Key, "true");
                    World.SetBlockState(neighbor, direction.Opposite, connecting ? "true" : "false");
                }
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
