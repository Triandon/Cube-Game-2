using Core.Block;
using Core.NetworkManagment.Fluids;
using Core.TileEntities;
using Player;
using UnityEngine;

namespace Core.Blocks
{
    public class TankBlock : Block.Block
    {
        public TankBlock(byte id, string name, MaterialProperties material, int top, int side, int bottom, int front = -1, byte dropItemId = 0) : base(id, name, material, top, side, bottom, front, dropItemId)
        {
            
        }
        
        public override bool OnActivated(
            Vector3Int position,
            BlockStateContainer state,
            Block.Block block,
            Transform player,
            ChunkManager cm)
        {
            var held = player.GetComponent<PlayerEntity>()
                ?.GetHeldItemStack();

            // Only fill when the player's hand is empty.
            if (held != null && !held.IsEmpty)
                return false;

            TankTile tank = cm.GetTileEntity<TankTile>(position);

            if (tank == null)
                return false;

            FluidStorage storage = tank.Storage;

            long added = storage.Fill(
                FluidType.Water,
                storage.FreeSpaceLeft);

            Debug.Log(
                $"Tank {position} | " +
                $"+{added} L | " +
                $"{storage.StoredAmount}/{storage.Capacity} L");

            return true;
        }
    }
}
