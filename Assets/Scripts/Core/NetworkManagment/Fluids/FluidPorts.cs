using System;

namespace Core.NetworkManagment.Fluids
{
        public enum FluidMode
    {
        PassiveReceive,
        PassivePush,
        Push,
        Pull
    }

    // Return the same instance on multiple faces of a tile to share one rate limit.
    public sealed class FluidPort
    {
        public FluidStorage Storage { get; }
        public FluidMode Mode { get; set; }
        public FluidType Filter { get; set; }
        public float UnitsPerSecond { get; set; }
        public float Pressure { get; set; } // Storage pressure, bar gauge
        public float PumpPressure { get; set; } = 1f; // Added head or suction, bar
        public float Resistance { get; set; } = 0.0001f; // bar / (unit/s)^2, including the branch

        internal int Height;
        internal float Head;
        internal float MaxRate;
        internal long Remaining;
        private float rateBudget;
        private double fraction;
        private long lastStep = -1;

        public FluidPort(FluidStorage storage, FluidMode mode, float unitsPerSecond)
        {
            Storage = storage ?? throw new ArgumentNullException(nameof(storage));
            Mode = mode;
            UnitsPerSecond = unitsPerSecond;
        }

        internal bool IsSource => Mode == FluidMode.Push || Mode == FluidMode.PassivePush;
        internal bool Allows(FluidType fluid) => (Filter == FluidType.None || Filter == fluid) &&
            (IsSource ? Storage.Fluid == fluid : Storage.Accepts(fluid));

        internal void Prepare(FluidNetwork network, FluidType fluid, long step)
        {
            if (lastStep != step)
            {
                lastStep = step;
                rateBudget = Math.Max(0f, UnitsPerSecond);
            }
            long available = IsSource ? Storage.StoredAmount : Storage.FreeSpaceLeft;
            MaxRate = Allows(fluid) ? Math.Min(rateBudget, (float)available * FluidSystem.StepsPerSecond) : 0;

            float pump = Math.Max(0, PumpPressure);
            float pressure = Pressure + (Mode == FluidMode.Push ? pump : Mode == FluidMode.Pull ? -pump : 0);
            // Suction cannot pull below absolute vacuum at the machine.
            Head = FluidPhysics.CalculateAvailablePressure(Math.Max(-FluidPhysics.Atmosphere, pressure),
                0, 0, network.Height - Height, FluidPhysics.Density(fluid));
        }

        internal float Rate(float nodePressure) => FluidPhysics.CalculateFlowRate(
            IsSource ? Head - nodePressure : nodePressure - Head, Resistance, MaxRate);

        internal void Request(float rate)
        {
            rateBudget -= rate;
            fraction += rate;
            Remaining = (long)(fraction / FluidSystem.StepsPerSecond);
            fraction -= Remaining * FluidSystem.StepsPerSecond;
        }
    }
}
