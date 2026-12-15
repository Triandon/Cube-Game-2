using System;

namespace Core.NetworkManagment.Fluids
{
    public enum FluidType
    {
        None,
        Water,
        Steam
    }

    // A single fluid at a time. All amounts are whole units.
    public class FluidStorage
    {
        public long Capacity { get; protected set; }
        public long StoredAmount { get; private set; }
        public FluidType Fluid { get; private set; }
        public float FillRatio => Capacity == 0 ? 0f : (float)StoredAmount / Capacity;
        public long FreeSpaceLeft => Capacity - StoredAmount;

        public FluidStorage(long capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
        }

        public bool Accepts(FluidType fluid) =>
            fluid != FluidType.None && (Fluid == FluidType.None || Fluid == fluid);

        public long Fill(FluidType fluid, long amount)
        {
            if (amount <= 0 || !Accepts(fluid)) return 0;
            long added = Math.Min(amount, FreeSpaceLeft);
            if (added > 0)
            {
                Fluid = fluid;
                StoredAmount += added;
            }
            return added;
        }

        public long Drain(long amount)
        {
            if (amount <= 0) return 0;
            long removed = Math.Min(amount, StoredAmount);
            StoredAmount -= removed;
            if (StoredAmount == 0) Fluid = FluidType.None;
            return removed;
        }
    }
}
