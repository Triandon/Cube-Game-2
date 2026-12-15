using System;

namespace Core.NetworkManagment.Fluids
{
    public enum FluidType
    {
        None,
        Water,
        Steam
    }
    
    public enum StorageType
    {
        Open,
        Sealed,
        Pressurized
    }

    // A single fluid at a time. All amounts are whole units.
    public class FluidStorage
    {
        public event Action Changed;
        public long Capacity { get; protected set; }
        public long StoredAmount { get; private set; }
        public FluidType Fluid { get; private set; }
        public float FillRatio => Capacity == 0 ? 0f : (float)StoredAmount / Capacity;
        public long FreeSpaceLeft => Capacity - StoredAmount;
        
        public StorageType Type { get; set; }
        public float TankHeight { get; set; } // metres above the bottom outlet
        public float RegulatedPressure { get; set; } // gauge bar above the water
        public float AirClearance { get; set; } = 0.02f; // fraction of capacity left for air at full

        internal readonly FlowLimit Supply = new();
        internal readonly FlowLimit Intake = new();

        // The air in an initially empty sealed tank starts at atmospheric pressure.
        public double OutletPressure => PressureAt(StoredAmount);

        internal double PressureAt(long amount, double outletFraction = 0)
        {
            double fill = Capacity == 0
                ? 0
                : (double)amount / Capacity;

            // Calculate the depth of water above the outlet.
            double depth = Math.Max(0, TankHeight)
                           * Math.Max(0, fill - outletFraction);

            double head = FluidPhysics.Elevation(depth);

            if (Type == StorageType.Pressurized)
                return head + RegulatedPressure;

            if (Type == StorageType.Sealed)
            {
                return head + FluidPhysics.Atmosphere * fill /
                    (1 - fill + Math.Max(0.001, AirClearance));
            }

            return head;
        }

        public FluidStorage(long capacity)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
        }

        public bool Accepts(FluidType fluid) =>
            fluid != FluidType.None && (Fluid == FluidType.None || Fluid == fluid);

        public long Fill(FluidType fluid, long amount)
        {
            if (amount <= 0 || !Accepts(fluid))
                return 0;

            long added = Math.Min(amount, FreeSpaceLeft);

            if (added > 0)
            {
                Fluid = fluid;
                StoredAmount += added;

                Changed?.Invoke();
            }

            return added;
        }

        public long Drain(long amount)
        {
            if (amount <= 0)
                return 0;

            long removed = Math.Min(amount, StoredAmount);

            StoredAmount -= removed;

            if (StoredAmount == 0)
                Fluid = FluidType.None;

            if (removed > 0)
                Changed?.Invoke();

            return removed;
        }
    }
}
