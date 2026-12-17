using System.IO;
using Core.Block;
using Core.Blocks;
using Core.NetworkManagment.Fluids;

namespace Core.TileEntities
{
    public class TankTile : TileEntity
    {
        public FluidStorage Storage { get; } = new FluidStorage(1_000)
        {
            Type = StorageType.Open,
            TankHeight = 1f
        };

        public override void OnLoad()
        {
            Storage.Changed += MarkDirty;

            var port = new FluidPort(
                Storage, FluidMode.Passive, 100f)
            {
                Filter = FluidType.Water,
                UseFaceHeights = true
            };

            foreach (var direction in PipeTile.Directions)
            {
                TransferFluid.Passive(
                    this,
                    direction.Offset,
                    port,
                    persistent: true);
            }
            
            UpdatePipes(true);
        }

        public override void OnBlockRemoved()
        {
            UpdatePipes(false);
        }

        public override void OnRemoved()
        {
            Storage.Changed -= MarkDirty;
        }
        
        private void UpdatePipes(bool connected)
        {
            foreach (var direction in PipeTile.Directions)
            {
                var pos = Position + direction.Offset;

                if (!(BlockRegistry.GetBlock(World.GetBlockAtWorldPos(pos)) is PipeBlock))
                    continue;

                World.SetBlockState(
                    pos,
                    direction.Opposite,
                    connected ? "true" : "false");
            }
        }

        public override void Save(CompoundTag tag)
        {
            if (Storage.StoredAmount == 0)
                return;

            tag.PutDouble("amount", Storage.StoredAmount);
            tag.PutInt("fluid", (int)Storage.Fluid);
        }

        public override void Load(CompoundTag tag)
        {
            double amount = tag.GetDouble("amount");

            int fluid = tag.GetInt(
                "fluid",
                (int)FluidType.Water);

            if (!(amount >= 0 && amount <= Storage.Capacity) ||
                (amount > 0 && fluid != (int)FluidType.Water))
            {
                throw new InvalidDataException(
                    "Invalid tank contents.");
            }

            Storage.Fill(FluidType.Water, amount);
        }
    }
}
