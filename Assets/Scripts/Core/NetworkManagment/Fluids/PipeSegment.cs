using System;
using System.Collections.Generic;
using Core.TileEntities;

namespace Core.NetworkManagment.Fluids
{
        // A horizontal run or a vertical column. Branches are single-block segments.
    // Each end remembers its first unfilled block, so advancing the front only
    // visits blocks whose contents change, even across chunk boundaries.
    internal sealed class PipeSegment
    {
        internal sealed class End
        {
            internal readonly PipeSegment Run;
            internal readonly int Step;
            internal readonly List<End> Neighbours = new();
            internal readonly List<Connection> Connections = new();
            internal End Opposite;
            internal int Front;
            internal int Start => Step > 0 ? 0 : Run.Pipes.Count - 1;
            internal int Height => Run.Pipes[Start].Position.y;
            // Stop at the next rise before testing pressure again. This also
            // prevents a large timestep from jumping a pump's lift limit.
            internal long FillSpace => Height < Opposite.Height
                ? FluidPhysics.PipeLitres - Run.Pipes[Front].FluidAmount
                : (long)Run.Pipes.Count * FluidPhysics.PipeLitres - Run.Amount;
            internal int FrontHeight => Run.Pipes[Run.Full ? Opposite.Start : Front].Position.y;
            internal long Available => Run.Full ? Run.Amount :
                (long)Math.Abs(Front - Start) * FluidPhysics.PipeLitres + Run.Pipes[Front].FluidAmount;

            internal End(PipeSegment run, int step)
            {
                Run = run;
                Step = step;
                Front = Start;
            }

            internal void Advance()
            {
                while (!Run.Full && Run.Pipes[Front].FluidAmount == FluidPhysics.PipeLitres)
                    Front += Step;
            }

            internal void Fill(long litres)
            {
                while (litres > 0)
                {
                    PipeTile pipe = Run.Pipes[Front];
                    int add = (int)Math.Min(litres, pipe.Capacity - pipe.FluidAmount);
                    pipe.SetWater(pipe.FluidAmount + add);
                    Run.Amount += add;
                    pipe.Network.StoredAmount += add;
                    litres -= add;
                    Advance();
                }
                Opposite.Advance();
            }

            // A draw from a sealed-off run recedes from the far wet end.
            internal void Drain(long litres)
            {
                int index = Run.Full ? Opposite.Start : Front;
                if (Run.Full) Opposite.Front = index;
                while (litres > 0)
                {
                    PipeTile pipe = Run.Pipes[index];
                    int take = (int)Math.Min(litres, pipe.FluidAmount);
                    pipe.SetWater(pipe.FluidAmount - take);
                    Run.Amount -= take;
                    pipe.Network.StoredAmount -= take;
                    litres -= take;
                    if (take > 0)
                    {
                        Front = index;
                        if (Math.Abs(index - Opposite.Start) < Math.Abs(Opposite.Front - Opposite.Start))
                            Opposite.Front = index;
                    }
                    index -= Step;
                }
            }
        }

        internal readonly List<PipeTile> Pipes = new();
        internal End A, B;
        internal long Amount;
        internal bool Full => Amount == (long)Pipes.Count * FluidPhysics.PipeLitres;
        internal readonly FlowLimit Limit = new();
        internal int Visit;
        internal bool Supplied;
        internal double AirGauge;
        private double headA, headB;

        internal void Initialize()
        {
            A = new End(this, 1);
            B = new End(this, -1);
            A.Opposite = B;
            B.Opposite = A;
            A.Advance();
            B.Advance();
            ClearPressure();
        }

        internal End EndAt(PipeTile pipe) => pipe.SegmentIndex == 0 ? A : B;

        internal void Prepare(double dt)
        {
            ClearPressure();
            // Only the wetted length and the advancing block cause friction.
            double length = Math.Min(Pipes.Count, 1 + (double)Amount / FluidPhysics.PipeLitres);
            Limit.Prepare(FluidPhysics.ResistancePerMetre * length,
                Full ? double.PositiveInfinity : (Pipes.Count * (long)FluidPhysics.PipeLitres - Amount) / dt);
        }

        private void ClearPressure()
        {
            Supplied = false;
            AirGauge = 0;
            headA = headB = double.NegativeInfinity;
        }

        internal void SetHead(End inlet, double head, double loss)
        {
            double far = head - loss;
            if (inlet == B) (head, far) = (far, head);
            headA = Math.Max(headA, head);
            headB = Math.Max(headB, far);
        }

        internal double PressureAt(int index)
        {
            if (Amount == 0 || double.IsNegativeInfinity(headA) || Pipes[index].FluidAmount == 0)
                return 0;
            double t = Pipes.Count == 1 ? 0 : (double)index / (Pipes.Count - 1);
            return headA + (headB - headA) * t - FluidPhysics.Elevation(Pipes[index].Position.y);
        }
    }
}
