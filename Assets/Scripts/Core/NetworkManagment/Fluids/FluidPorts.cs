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

    // Reusing the same port across faces shares the rate budget.
    public sealed class FluidPort
    {
        private bool useFaceHeights;
        private FluidMode mode;
        private FluidType filter;
        private float rate, pressure, pumpPressure = 1f, resistance = 0.0001f;

        internal event Action Changed;
        internal double RequestedRate;
        public FluidStorage Storage { get; }
        
        public double LastTransfer { get; internal set; } // positive into pipes
        public bool UseFaceHeights
        {
            get => useFaceHeights;
            set { if (useFaceHeights != value) { useFaceHeights = value; Changed?.Invoke(); } }
        }
        public FluidMode Mode
        {
            get => mode;
            set { if (mode != value) { mode = value; Changed?.Invoke(); } }
        }
        public FluidType Filter
        {
            get => filter;
            set { if (filter != value) { filter = value; Changed?.Invoke(); } }
        }
        public float UnitsPerSecond { get => rate; set => Set(ref rate, value); }
        public float Pressure { get => pressure; set => Set(ref pressure, value); }
        public float PumpPressure { get => pumpPressure; set => Set(ref pumpPressure, value); }
        public float Resistance { get => resistance; set => Set(ref resistance, value); }

        private void Set(ref float field, float value)
        {
            if (field == value) return;
            field = value;
            Changed?.Invoke();
        }
        
        internal bool Supplies => Mode == FluidMode.Push || Mode == FluidMode.PassivePush || Mode == FluidMode.Passive;
        internal bool Receives => Mode == FluidMode.Pull || Mode == FluidMode.PassiveReceive || Mode == FluidMode.Passive;
        internal bool AllowsWater => (Filter == FluidType.None || Filter == FluidType.Water) &&
                                     Storage.Accepts(FluidType.Water);

        public FluidPort(FluidStorage storage, FluidMode mode, float unitsPerSecond)
        {
            Storage = storage ?? throw new ArgumentNullException(nameof(storage));
            Mode = mode;
            UnitsPerSecond = unitsPerSecond;
        }
        
    }
    public sealed class InlinePump
    {
        private float pressure = 1f, rate = 100f, resistance = 0.0001f;
        internal event Action Changed;
        public float Pressure
        {
            get => pressure;
            set { if (pressure != value) { pressure = value; Changed?.Invoke(); } }
        }
        public float UnitsPerSecond
        {
            get => rate;
            set { if (rate != value) { rate = value; Changed?.Invoke(); } }
        }
        public float Resistance
        {
            get => resistance;
            set { if (resistance != value) { resistance = value; Changed?.Invoke(); } }
        }
    }
}
