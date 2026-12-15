using System;

namespace Core.NetworkManagment.Fluids
{
        public enum FluidMode
    {
        PassiveReceive,
        PassivePush,
        Push,
        Pull,
        Passive
    }

    // Share an instance across faces to share its flow limit. Positive transfer is into the pipes.
    public sealed class FluidPort
    {
        public bool UseFaceHeights { get; set; }
        public FluidStorage Storage { get; }
        public FluidMode Mode { get; set; }
        public FluidType Filter { get; set; }
        public float UnitsPerSecond { get; set; }
        
        public float Pressure { get; set; } // additional gauge pressure at this outlet
        public float PumpPressure { get; set; } = 1f;
        public float Resistance { get; set; } = 0.0001f;
        public long LastTransfer { get; internal set; }

        internal readonly FlowLimit Limit = new();
        internal bool Supplies => Mode == FluidMode.Push || Mode == FluidMode.PassivePush || Mode == FluidMode.Passive;
        internal bool Receives => Mode == FluidMode.Pull || Mode == FluidMode.PassiveReceive || Mode == FluidMode.Passive;
        internal bool AllowsWater => (Filter == FluidType.None || Filter == FluidType.Water) &&
                                     Storage.Accepts(FluidType.Water);

        internal double Head(
            double worldY,
            double outletFraction,
            long amount)
        {
            double boost = Math.Max(0, PumpPressure);

            double gauge =
                Storage.PressureAt(amount, outletFraction)
                + Pressure
                + (Mode == FluidMode.Push ? boost :
                    Mode == FluidMode.Pull ? -boost : 0);

            return Math.Max(FluidPhysics.MinimumGauge, gauge)
                   + FluidPhysics.Elevation(worldY);
        }

        public FluidPort(FluidStorage storage, FluidMode mode, float unitsPerSecond)
        {
            Storage = storage ?? throw new ArgumentNullException(nameof(storage));
            Mode = mode;
            UnitsPerSecond = unitsPerSecond;
        }
        
    }
    
    public sealed class InlinePump
    {
        public float Pressure { get; set; } = 1f;
        public float UnitsPerSecond { get; set; } = 100f;
        public float Resistance { get; set; } = 0.0001f;
        internal readonly FlowLimit Limit = new();
    }
}
