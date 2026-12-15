using Core.NetworkManagment.Fluids;
using UnityEngine;

namespace Core.TileEntities
{
    public class PipeTile : TileEntity
    {
        public FluidNetwork Network;

        public int Capacity = 250; //change it later

        public float FillRatio =>
            Network?.FillRatio ?? 0f;

        public float FluidAmount =>
            Capacity * FillRatio;

        public FluidType Fluid =>
            Network?.Fluid ?? FluidType.None;
        
        
        private static readonly (string Key, Vector3Int Offset, string Opposite)[] Directions =
        {
            ("north", Vector3Int.forward, "south"),
            ("east",  Vector3Int.right,   "west"),
            ("south", Vector3Int.back,    "north"),
            ("west",  Vector3Int.left,    "east"),
            ("up",    Vector3Int.up,      "down"),
            ("down",  Vector3Int.down,    "up")
        };
        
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
}
