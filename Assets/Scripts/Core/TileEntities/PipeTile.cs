using System;
using System.IO;
using Core.Block;
using Core.Blocks;
using Core.NetworkManagment.Fluids;
using UnityEngine;

namespace Core.TileEntities
{
    public class PipeTile : TileEntity
    {
        public FluidNetwork Network { get; internal set; }
        public double Capacity { get; }
        public double MaxPressure { get; }
        public double Roughness { get; }
        public double FluidAmount => Segment?.VolumeAt(SegmentIndex) ?? detachedAmount;
        public float FillRatio => (float)(FluidAmount / Capacity);
        public FluidType Fluid => FluidAmount == 0 ? FluidType.None : FluidType.Water;
        public double Pressure => Segment?.PressureAt(SegmentIndex) ?? 0;

        internal PipeSegment Segment;
        internal int SegmentIndex;
        
        private double detachedAmount;
        internal double DetachedAmount => detachedAmount;

        public PipeTile() : this(FluidPhysics.PipeLitres) { }

        public PipeTile(double capacity, double maxPressure = FluidPhysics.SteelRating,
            double roughness = FluidPhysics.SteelRoughness)
        {
            if (!(capacity > 0) || double.IsInfinity(capacity)) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (!(maxPressure > 0) || double.IsInfinity(maxPressure)) throw new ArgumentOutOfRangeException(nameof(maxPressure));
            if (!(roughness >= 0) || double.IsInfinity(roughness)) throw new ArgumentOutOfRangeException(nameof(roughness));
            Capacity = capacity;
            MaxPressure = maxPressure;
            Roughness = roughness;
        }
        
        // A detached tile carries its share across topology changes and chunk boundaries.
        internal void DetachSegment()
        {
            detachedAmount = FluidAmount;
            Segment = null;
        }
        
        internal void SetWater(double litres)
        {
            if (Segment != null) throw new InvalidOperationException("Cannot edit a pipe while its segment owns the water.");
            if (!(litres >= 0 && litres <= Capacity)) throw new ArgumentOutOfRangeException(nameof(litres));
            if (litres == detachedAmount) return;
            detachedAmount = litres;
            MarkDirty();
        }
        
        public override void Save(CompoundTag tag)
        {
            double amount = FluidAmount;
            if (amount == 0) return;
            tag.PutDouble("amount", amount);
            tag.PutInt("fluid", (int)FluidType.Water);
        }

        public override void Load(CompoundTag tag)
        {
            double amount = tag.GetDouble("amount");
            int fluid = tag.GetInt("fluid", (int)FluidType.Water);
            if (!(amount >= 0 && amount <= Capacity) || (amount > 0 && fluid != (int)FluidType.Water))
                throw new InvalidDataException("Invalid water volume or unsupported pipe fluid.");
            detachedAmount = amount;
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

                var block = BlockRegistry.GetBlock(World.GetBlockAtWorldPos(neighbor));

                // Connect to a tank.
                if (block is TankBlock)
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
                if (!(block is PipeBlock))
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
