using System.Collections.Generic;
using Core.TileEntities;

namespace Core.NetworkManagment.Fluids
{
    public class FluidNetwork
    {
        public int NetworkId;

        public HashSet<PipeTile> Pipes = new();
        //public HashSet<FluidPorts> Ports = new();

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

    public enum FluidType
    {
        None,
        Water,
        Steam
    }
}
