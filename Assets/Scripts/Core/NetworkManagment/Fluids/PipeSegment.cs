using System;
using System.Collections.Generic;
using Core.TileEntities;
using static Core.NetworkManagment.Fluids.FluidPhysics;

namespace Core.NetworkManagment.Fluids
{
    // A level run (including horizontal bends), a column, or a single junction.
    // Each uninterrupted body of water shares a volume. Only the wet edges move.
    internal sealed class PipeSegment
    {
        internal sealed class End
        {
            internal readonly PipeSegment Run;
            internal readonly PipeTile Pipe;
            internal readonly List<End> Neighbours = new();

            internal Chamber Body;

            internal End(PipeSegment run, PipeTile pipe)
            {
                Run = run;
                Pipe = pipe;
            }

        }
        
        private struct FallingWater
        {
            internal double Bottom, Volume, Velocity;
        }
        
        internal readonly List<PipeTile> Pipes = new();
        internal End A, B;
        internal bool Vertical { get; private set; }
        internal double Amount { get; private set; }
        internal double Floor => A.Pipe.Position.y + (Vertical ? 0 : Sill);
        internal double Height => Vertical ? Pipes.Count : Bore;
        internal double Capacity => Pipes.Count * A.Pipe.Capacity;
        internal double Roughness => A.Pipe.Roughness;
        internal bool Moving => falls.Count != 0 || (pools.Count > 0 && A.Body != B.Body);

        private readonly List<Chamber> pools = new();
        private readonly List<FallingWater> falls = new();
        private readonly List<PipeTile> chunkMarkers = new();
        private bool changed;

        internal End EndAt(PipeTile pipe) => pipe.SegmentIndex == 0 ? A : B;

        internal void Initialize(bool vertical)
        {
            Vertical = vertical;
            A = new End(this, Pipes[0]);
            B = new End(this, Pipes[Pipes.Count - 1]);
            var seen = new HashSet<Chunk>();
            if (vertical) A.Body = B.Body = new Chamber(this, 0, Pipes.Count);
            for (int i = 0; i < Pipes.Count; i++)
            {
                PipeTile pipe = Pipes[i];
                if (seen.Add(pipe.World.GetChunkFromWorldPos(pipe.Position))) chunkMarkers.Add(pipe);
                double volume = pipe.DetachedAmount;
                if (volume == 0) continue;
                Amount += volume;
                if (vertical)
                {
                    if (A.Body.Amount >= i * pipe.Capacity - 1e-10)
                        A.Body.Amount += volume;
                    else
                        falls.Add(new FallingWater { Bottom = i, Volume = volume });
                }
                else
                {
                    var last = pools.Count > 0 ? pools[pools.Count - 1] : null;
                    if (last == null || last.Right < i)
                    {
                        last = new Chamber(this, i, i + 1);
                        pools.Add(last);
                    }
                    else
                    {
                        if (Math.Abs(last.Amount / last.Length - volume) > 1e-10) changed = true;
                        last.Right = i + 1;
                    }

                    last.Amount += volume;
                }
            }

            if (!vertical) BindEnds();
            if (changed) MarkChunks();
        }

        // Until the fronts meet, opposite ends cannot supply one another. A dry
        // inlet initially wets at most its first metre, not the entire run.
        private void BindEnds()
        {
            Chamber left = pools.Count == 0 ? null : pools[0];
            Chamber right = pools.Count == 0 ? null : pools[pools.Count - 1];
            if (left != null && left.Left == 0) A.Body = left;
            else
            {
                if (A.Body == null || A.Body.Amount > 0) A.Body = new Chamber(this, 0, 1);
                A.Body.Left = 0;
                A.Body.Right = Math.Min(1, left?.Left ?? Pipes.Count);
            }
            if (Pipes.Count == 1) B.Body = A.Body;
            else if (right != null && right.Right == Pipes.Count) B.Body = right;
            else
            {
                if (B.Body == null || B.Body == A.Body || B.Body.Amount > 0) B.Body = new Chamber(this, Pipes.Count - 1, Pipes.Count);
                B.Body.Right = Pipes.Count;
                B.Body.Left = Math.Max(Pipes.Count - 1, right?.Right ?? 0);
            }
        }

        internal void Apply(Chamber body, double net, double fromAbove)
        {
            if (net == 0 && fromAbove == 0) return;
            changed = true;
            Amount += net;
            if (Vertical && fromAbove > 0)
            {
                // The top inlet cannot immediately deliver this water at the bottom.
                falls.Add(new FallingWater
                {
                    Bottom = Pipes.Count - fromAbove / A.Pipe.Capacity,
                    Volume = fromAbove
                });
            }
            body.Amount = Math.Max(0, body.Amount + net - fromAbove);
        }

        internal void Advance(double dt)
        {
            if (!changed && !Moving) return;
            if (Vertical) Fall(dt);
            else Spread(dt);
            MarkChunks();
        }

        private void MarkChunks()
        {
            foreach (PipeTile tile in chunkMarkers) tile.MarkDirty();
            changed = false;
        }

        private void Fall(double dt)
        {
            // A falling parcel occupies real space for saves, cuts and capacity
            // checks. Stop at the settled surface or the preceding parcel.
            double top = A.Body.Amount / A.Pipe.Capacity;
            // A strong top inlet displaces earlier parcels. Reserve room for
            // the rest of the train so none can sit above the last block.
            double unplaced = (Amount - A.Body.Amount) / A.Pipe.Capacity;
            int kept = 0;
            for (int i = 0; i < falls.Count; ++i)
            {
                FallingWater parcel = falls[i];
                parcel.Bottom -= (parcel.Velocity + 0.5 * Gravity * dt) * dt;
                parcel.Bottom = Math.Min(parcel.Bottom, Pipes.Count - unplaced);
                unplaced -= parcel.Volume / A.Pipe.Capacity;
                parcel.Velocity += Gravity * dt;
                if (kept == 0 && parcel.Bottom <= top + 1e-10)
                {
                    A.Body.Amount += parcel.Volume;
                    top = A.Body.Amount / A.Pipe.Capacity;
                    continue;
                }
                parcel.Bottom = Math.Max(top, parcel.Bottom);
                top = parcel.Bottom + parcel.Volume / A.Pipe.Capacity;
                falls[kept++] = parcel;
            }
            falls.RemoveRange(kept, falls.Count - kept);
        }

        private void Spread(double dt)
        {
            if (A.Body.Amount > 0 && (pools.Count == 0 || pools[0] != A.Body))
                pools.Insert(0, A.Body);
            if (B.Body.Amount > 0 && (pools.Count == 0 || pools[pools.Count - 1] != B.Body))
                pools.Add(B.Body);

            int kept = 0;
            for (int i = 0; i < pools.Count; ++i)
            {
                Chamber pool = pools[i];
                if (pool.Amount == 0) continue;
                // Shallow-water wave speed. This represents travel across the
                // dry bed, independent of the motion of a pressurized column.
                double distance = dt * Math.Sqrt(Gravity * Bore * pool.Amount / pool.Capacity);
                pool.Left = Math.Max(0, pool.Left - distance);
                pool.Right = Math.Min(Pipes.Count, pool.Right + distance);
                if (kept > 0 && pools[kept - 1].Right >= pool.Left)
                {
                    Chamber previous = pools[kept - 1];
                    previous.Amount += pool.Amount;
                    previous.Right = Math.Max(previous.Right, pool.Right);
                }
                else pools[kept++] = pool;
            }
            pools.RemoveRange(kept, pools.Count - kept);
            BindEnds();
        }

        private static double Overlap(int index, double left, double right) =>
            Math.Max(0, Math.Min(index + 1, right) - Math.Max(index, left));

        internal double VolumeAt(int index)
        {
            double perMetre = A.Pipe.Capacity;
            double volume = 0;
            if (Vertical)
            {
                volume = Math.Max(0, A.Body.Amount - index * perMetre);
                foreach (var parcel in falls)
                    volume += perMetre * Overlap(index, parcel.Bottom, parcel.Bottom + parcel.Volume / perMetre);
            }
            else
            {
                foreach (var pool in pools)
                {
                    if (pool.Left >= index + 1) break;
                    volume += pool.Amount * Overlap(index, pool.Left, pool.Right) / pool.Length;
                }
            }
            return Math.Min(perMetre, volume);
        }

        internal double PressureAt(int index)
        {
            if (Vertical) return Elevation(Math.Max(0, A.Body.Head - Floor - index - 0.5));
            foreach (var pool in pools)
                if (pool.Left < index + 1 && pool.Right > index)
                    return Elevation(Math.Max(0, pool.Head - Pipes[index].Position.y - 0.5));
            return 0;
        }
    }
}
