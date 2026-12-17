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

    // A single fluid at a time. Amounts are in litres, including fractions.
    public class FluidStorage
    {
        public event Action Changed;
        public double Capacity { get; protected set; }
        public double StoredAmount { get; private set; }
        public FluidType Fluid { get; private set; }
        public float FillRatio => Capacity == 0 ? 0f : (float)(StoredAmount / Capacity);
        public double FreeSpaceLeft => Capacity - StoredAmount;
        
        private StorageType type;
        private float height, pressure, clearance = 0.02f;
        internal event Action SettingsChanged;

        public StorageType Type
        {
            get => type;
            set { if (type != value) { type = value; SettingsChanged?.Invoke(); } }
        }
        public float TankHeight
        {
            get => height;
            set { if (height != value) { height = value; SettingsChanged?.Invoke(); } }
        }
        public float RegulatedPressure
        {
            get => pressure;
            set { if (pressure != value) { pressure = value; SettingsChanged?.Invoke(); } }
        }
        public float AirClearance
        {
            get => clearance;
            set { if (clearance != value) { clearance = value; SettingsChanged?.Invoke(); } }
        }
        
        // The air in an initially empty sealed tank starts at atmospheric pressure.
        public double OutletPressure => PressureAt(StoredAmount);

        internal double PressureAt(double amount, double outletFraction = 0)
        {
            double fill = Capacity == 0
                ? 0
                : amount / Capacity;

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

        public FluidStorage(double capacity)
        {
            if (!(capacity >= 0) || double.IsInfinity(capacity))
                throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
        }

        public bool Accepts(FluidType fluid) =>
            fluid != FluidType.None && (Fluid == FluidType.None || Fluid == fluid);

        public double Fill(FluidType fluid, double amount)
        {
            if (!(amount > 0) || !Accepts(fluid))
                return 0;

            double added = Math.Min(amount, FreeSpaceLeft);

            if (added > 0)
            {
                Fluid = fluid;
                StoredAmount += added;

                Changed?.Invoke();
            }

            return added;
        }

        public double Drain(double amount)
        {
            if (!(amount > 0))
                return 0;

            double  removed = Math.Min(amount, StoredAmount);

            StoredAmount -= removed;

            if (StoredAmount == 0)
                Fluid = FluidType.None;

            if (removed > 0)
                Changed?.Invoke();

            return removed;
        }
    }
}
