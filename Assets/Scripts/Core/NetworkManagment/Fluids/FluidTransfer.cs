using Core.TileEntities;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
        // Faces point from the calling tile towards an adjacent pipe. By default a
    // declaration lasts one regular tick. Persistent declarations end on Stop or unload.
    public static class TransferFluid
    {
        public static void Push(TileEntity tile, Vector3Int face, FluidPort port, bool persistent = false) =>
            Request(tile, face, port, FluidMode.Push, persistent);
    

        public static void Pull(TileEntity tile, Vector3Int face, FluidPort port, bool persistent = false) =>
            Request(tile, face, port, FluidMode.Pull, persistent);

        public static void PassivePush(TileEntity tile, Vector3Int face, FluidPort port, bool persistent = false) =>
            Request(tile, face, port, FluidMode.PassivePush, persistent);

        public static void PassiveReceive(TileEntity tile, Vector3Int face, FluidPort port, bool persistent = false) =>
            Request(tile, face, port, FluidMode.PassiveReceive, persistent);

        public static void Passive(TileEntity tile, Vector3Int face, FluidPort port, bool persistent = false) =>
            Request(tile, face, port, FluidMode.Passive, persistent);

        private static void Request(TileEntity tile, Vector3Int face, FluidPort port, FluidMode mode, bool persistent)
        {
            if (tile.IsRemoved) return;
            port.Mode = mode;
            tile.World.Fluids.Connect(tile, face, port, null, default, persistent);
        }

        public static void Pump(TileEntity tile, Vector3Int inlet, Vector3Int outlet, InlinePump pump,
            bool persistent = false)
        {
            if (!tile.IsRemoved)
                tile.World.Fluids.Connect(tile, inlet, null, pump, outlet, persistent);
        }

        public static void Stop(TileEntity tile, Vector3Int face) => tile.World.Fluids.Disconnect(tile, face);
    }

    internal sealed class Connection
    {
        internal TileEntity Owner;

        internal Vector3Int Face;
        internal Vector3Int Outlet;

        internal FluidPort Port;
        internal InlinePump Pump;

        internal PipeSegment.End In;
        internal PipeSegment.End Out;

        internal bool Persistent;
        internal bool Requested;
        internal bool Active;

        // Relative outlet height within the tank.
        private double OutletFraction =>
            Port.UseFaceHeights
                ? (Face.y + 1) * 0.5
                : 0;

        // Physical elevation of the connection.
        internal double PortY =>
            Owner.Position.y
            + (Port.UseFaceHeights ? Face.y * 0.5 : 0);

        // Amount of fluid physically accessible from this outlet.
        internal long Available
        {
            get
            {
                var storage = Port.Storage;

                long reserve = (long)System.Math.Ceiling(
                    storage.Capacity * OutletFraction);

                return System.Math.Max(
                    0L,
                    storage.StoredAmount - reserve);
            }
        }

        internal double HeadAt(long amount) =>
            Port.Head(PortY, OutletFraction, amount);

        internal double Head =>
            HeadAt(Port.Storage.StoredAmount);
    }
}
