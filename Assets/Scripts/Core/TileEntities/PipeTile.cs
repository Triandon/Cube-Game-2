using System.IO;
using Core.NetworkManagment.Fluids;
using UnityEngine;

namespace Core.TileEntities
{
    public class PipeTile : TileEntity
    {
        public FluidNetwork Network { get; internal set; }
        public int Capacity => FluidPhysics.PipeLitres;
        public int FluidAmount { get; private set; }
        public float FillRatio => (float)FluidAmount / Capacity;
        public FluidType Fluid => FluidAmount == 0 ? FluidType.None : FluidType.Water;
        public double Pressure => Segment?.PressureAt(SegmentIndex) ?? 0;

        internal PipeSegment Segment;
        internal int SegmentIndex;
        
        internal void SetWater(int litres)
        {
            if (litres == FluidAmount) return;
            FluidAmount = litres;
            MarkDirty();
        }
        
        public override void Save(CompoundTag tag)
        {
            if (FluidAmount == 0) return;
            tag.PutInt("amount", FluidAmount);
            tag.PutInt("fluid", (int)Fluid);
        }

        public override void Load(CompoundTag tag)
        {
            int amount = tag.GetInt("amount");
            int fluid = tag.GetInt("fluid", (int)FluidType.Water);
            if (amount < 0 || amount > Capacity || (amount > 0 && fluid != (int)FluidType.Water))
                throw new InvalidDataException("Invalid water volume or unsupported pipe fluid.");
            FluidAmount = amount;
        }
        
        
        internal static readonly (string Key, Vector3Int Offset, string Opposite)[] Directions =
        {
            ("north", Vector3Int.forward, "south"),
            ("east",  Vector3Int.right,   "west"),
            ("south", Vector3Int.back,    "north"),
            ("west",  Vector3Int.left,    "east"),
            ("up",    Vector3Int.up,      "down"),
            ("down",  Vector3Int.down,    "up")
        };

        public override void OnLoad()
        {
            World.Fluids.AddPipe(this);
            UpdateConnections(true);
        }

        // Chunk unload must leave the neighbouring pipes connected.
        public override void OnBlockRemoved()
        { 
            SetWater(0);
            UpdateConnections(false);
        }

        public override void OnRemoved()
        {
            World.Fluids.RemovePipe(this);
        }

        private void UpdateConnections(bool connecting)
        {
            foreach (var direction in Directions)
            {
                Vector3Int neighbor = Position + direction.Offset;

                byte id = World.GetBlockAtWorldPos(neighbor);

                // Connect to a tank.
                if (id == Core.Block.BlockDataBase.TankBlock.id)
                {
                    if (connecting)
                    {
                        World.SetBlockState(
                            Position,
                            direction.Key,
                            "true");
                    }

                    continue;
                }

                // Connect to another pipe.
                if (id != BlockId)
                    continue;

                if (connecting)
                {
                    World.SetBlockState(
                        Position,
                        direction.Key,
                        "true");
                }

                World.SetBlockState(
                    neighbor,
                    direction.Opposite,
                    connecting ? "true" : "false");
            }
        }
    
    }
}
