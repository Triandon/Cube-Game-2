using System.Collections.Generic;
using Core.TileEntities;

namespace Core.NetworkManagment.Fluids
{
    public sealed class FluidNetwork
    {
        public int NetworkId { get; }
        internal FlowSolver Group;

        internal readonly List<PipeTile> pipes = new();
        internal readonly List<PipeSegment> segments = new();
        internal readonly List<FluidPort> ports = new();

        public IReadOnlyList<PipeTile> Pipes => pipes;
        public IReadOnlyList<FluidPort> Ports => ports;
        
        public int SegmentCount => segments.Count;
        public double Capacity { get; internal set; }
        public double StoredAmount { get; internal set; }
        public double FreeSpaceLeft => Capacity - StoredAmount;
        public FluidType Fluid => StoredAmount == 0 ? FluidType.None : FluidType.Water;
        public float FillRatio => Capacity == 0 ? 0 : (float)(StoredAmount / Capacity);

        // Peak local gauge pressure. Use PipeTile.Pressure for a specific position.
        public double Pressure { get; internal set; }

        internal FluidNetwork(int id) => NetworkId = id;
    }
}
