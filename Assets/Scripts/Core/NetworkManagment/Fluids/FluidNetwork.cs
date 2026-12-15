using System.Collections.Generic;
using Core.TileEntities;

namespace Core.NetworkManagment.Fluids
{
    public sealed class FluidNetwork
    {
        public int NetworkId { get; }

        public readonly List<PipeTile> pipes = new();
        public readonly List<FluidPort> ports = new();

        public IReadOnlyList<PipeTile> Pipes => pipes;
        public IReadOnlyList<FluidPort> Ports => ports;

        private long totalHeight;
        public float Height => pipes.Count == 0 ? 0 : (float)totalHeight / pipes.Count;
        public float Pressure => FluidPhysics.StoragePressure(FillRatio);

        internal bool HasIncompatibleNeighbor;
        internal int FirstPort;

        public long Capacity;
        public long StoredAmount;

        public FluidType Fluid;

        public float FillRatio =>
            Capacity > 0
                ? (float)StoredAmount / Capacity
                : 0f;

        public long FreeSpaceLeft =>
            Capacity - StoredAmount;
    }
}
