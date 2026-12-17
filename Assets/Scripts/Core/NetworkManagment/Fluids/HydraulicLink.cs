using System;
using System.Collections.Generic;
using static Core.NetworkManagment.Fluids.FluidPhysics;

namespace Core.NetworkManagment.Fluids
{
    // A free surface has a known height. A flooded pipe can additionally
    // transmit pressure. Heads are in metres of water, all volumes in litres.
    internal sealed class Chamber
    {
        internal readonly PipeSegment Run;
        internal readonly FluidStorage Tank;
        internal readonly List<HydraulicLink> Links = new();
        internal double Left, Right, Amount, ExtraHead, Resistance, SupplyMargin;
        internal bool Visited;
        internal double Incoming, Outgoing, FromAbove, InScale, OutScale;
        internal double Length => Right - Left;
        internal double Capacity => Tank?.Capacity ?? Length * Run.A.Pipe.Capacity;
        internal double Height => Tank == null ? Run.Height : Math.Max(0, Tank.TankHeight);
        internal double Rise => Capacity <= 0 ? 0 : Height / Capacity;
        internal double Surface => (Run?.Floor ?? 0) + Amount * Rise;
        internal double Head => Surface + ExtraHead;
        internal bool Full => Run != null && Run.A.Body == Run.B.Body && Amount >= Capacity - 1e-9;
        internal double Room => Run != null && Run.Vertical ? Run.Capacity - Run.Amount : Capacity - Amount;

        internal Chamber(FluidStorage tank) => Tank = tank;
        internal Chamber(PipeSegment run, double left, double right)
        {
            Run = run;
            Left = left;
            Right = right;
        }
        
        internal void Prepare()
        {
            Links.Clear();
            Incoming = Outgoing = FromAbove = 0;
            InScale = OutScale = 1;
            if (Tank != null)
            {
                Amount = Tank.StoredAmount;
                ExtraHead = Tank.PressureAt(Amount) / BarPerMetre - Surface;
                return;
            }
            Visited = false;
            ExtraHead = SupplyMargin = 0;
            double depth = Run.Vertical || Amount == 0 ? Bore : Amount * Rise;
            Resistance = Length * 0.5 * FluidPhysics.Resistance(depth, Run.Roughness);
        }

        internal void Apply()
        {
            double net = Incoming - Outgoing;
            if (Tank == null)
            {
                Run.Apply(this, net, FromAbove);
                if (!Full) ExtraHead = 0;
            }
            else if (net > 0) Tank.Fill(FluidType.Water, net);
            else if (net < 0) Tank.Drain(-net);
        }
    }
    
    
    // A link is bidirectional except where a machine explicitly restricts it.
    // It is evaluated once for both neighbours, so both book the same litres.
    internal sealed class HydraulicLink
    {
        private readonly struct Opening
        {
            internal readonly Chamber Body;
            internal readonly double Lip;
            private readonly double offset, reserve;
            private readonly bool side;
            internal double Head => offset + Math.Max(Body.Surface, Lip) + Body.ExtraHead;
            internal double Available => Body.Full && Body.ExtraHead > 0 ?
                Body.Amount : Math.Max(0, Body.Amount - reserve);
            internal double WetFraction => !side ? 1 : Math.Min(1, Math.Max(0, (Body.Surface - Lip) / Bore));

            internal Opening(PipeSegment.End end, int directionY)
            {
                Body = end.Body;
                offset = 0;
                side = directionY == 0;
                Lip = end.Pipe.Position.y + (side ? Sill : directionY > 0 ? 1 : 0);
                reserve = (Lip - Body.Run.Floor) / Body.Rise;
            }

            internal Opening(Connection c, Chamber tank)
            {
                Body = tank;
                bool useFaces = c.Port.UseFaceHeights;
                side = useFaces && c.Face.y == 0;
                offset = c.Owner.Position.y + (useFaces ? 0 : 0.5);
                double fraction = !useFaces || c.Face.y < 0 ? 0 : side ? Sill : 1;
                Lip = fraction * tank.Height;
                reserve = fraction * tank.Capacity;
            }
        }
        
        private readonly PipeSegment.End first, second;
        private readonly Chamber tank;
        private readonly Connection connection;
        private Opening a, b;
        private double boost, baseDifference, forwardFactor, reverseFactor, maxRate;
        private bool enabled;
        private FluidPort Port => connection?.Port;
        internal Chamber Source, Target;
        internal double Volume, Imbalance;
        private bool forward;
        private double targetLip;

        internal HydraulicLink(PipeSegment.End first, PipeSegment.End second)
        {
            this.first = first;
            this.second = second;
        }
        
        internal HydraulicLink(Connection c, Chamber tank)
        {
            connection = c;
            this.tank = tank;
            first = c.In;
            second = c.Out;
        }
        
        internal void Prepare()
        {
            Volume = Imbalance = 0;
            enabled = connection == null || connection.Active;
            if (!enabled) return;
            boost = 0;
            maxRate = double.PositiveInfinity;
            double loss = 0;
            if (Port != null)
            {
                if (!Port.AllowsWater || Port.UnitsPerSecond <= 0) { enabled = false; return; }
                a = new Opening(connection, tank);
                b = new Opening(first, -connection.Face.y);
                double pump = Math.Max(0, Port.PumpPressure);
                double gauge = Port.Pressure + (Port.Mode == FluidMode.Push ? pump :
                    Port.Mode == FluidMode.Pull ? -pump : 0);
                boost = Math.Max(MinimumGauge, gauge) / BarPerMetre;
                loss = Math.Max(0, Port.Resistance);
                maxRate = Port.UnitsPerSecond;
                Port.RequestedRate = 0;
            }
            else if (connection != null)
            {
                var pump = connection.Pump;
                a = new Opening(first, -connection.Face.y);
                b = new Opening(second, -connection.Outlet.y);
                boost = Math.Max(0, pump.Pressure) / BarPerMetre;
                loss = Math.Max(0, pump.Resistance);
                maxRate = Math.Max(0, pump.UnitsPerSecond);
            }
            else
            {
                int up = second.Pipe.Position.y - first.Pipe.Position.y;
                a = new Opening(first, up);
                b = new Opening(second, -up);
            }
            double resistance = Math.Max(1e-12, a.Body.Resistance + b.Body.Resistance + loss / BarPerMetre);
            baseDifference = a.Head - a.Body.ExtraHead + boost - (b.Head - b.Body.ExtraHead);
            forwardFactor = (Port == null || Port.Supplies) && CanExchange(a, b) ? Conductance(resistance, a.WetFraction) : 0;
            reverseFactor = connection?.Pump == null && (Port == null || Port.Receives) &&
                            CanExchange(b, a) ? Conductance(resistance, b.WetFraction) : 0;
            a.Body.Links.Add(this);
            b.Body.Links.Add(this);
        }
        
        private static bool CanExchange(Opening from, Opening to) =>
            (from.Body.Full || from.Available > 1e-10) && (to.Body.Full || to.Body.Room > 1e-10);

        // Geometry and direction restrictions stay fixed while solving pressures.
        private double Rate(out double difference)
        {
            difference = baseDifference + a.Body.ExtraHead - b.Body.ExtraHead;
            if (Math.Abs(difference) < 1e-12) return 0;
            if (difference > 0) return Math.Min(maxRate, Math.Sqrt(difference) * forwardFactor);
            return -Math.Min(maxRate, Math.Sqrt(-difference) * reverseFactor);
        }

        internal bool IsPipe => connection == null;
        internal Chamber Other(Chamber node) => a.Body == node ? b.Body : a.Body;

        internal double Into(Chamber node) => (a.Body == node ? -1 : 1) * Rate(out _);

        internal double MaxHead(Chamber node) =>
            a.Body == node ? b.Head - boost : a.Head + boost;
        
        // A flooded connector's small friction drop is not the available
        // lift. Recover the upstream head when limiting the receiver's rise.
        internal void SupplyHead(Chamber node)
        {
            double rate = Rate(out double difference);
            if (rate == 0 || (rate > 0 ? b.Body : a.Body) != node) return;
            Chamber source = rate > 0 ? a.Body : b.Body;
            node.SupplyMargin = Math.Max(node.SupplyMargin, Math.Abs(difference) + source.SupplyMargin);
        }
        
        internal void Propose(double dt)
        {
            if (!enabled) return;
            double rate = Rate(out double difference);
            if (rate == 0) return;
            forward = rate > 0;
            Opening from = forward ? a : b, to = forward ? b : a;
            Source = from.Body;
            Target = to.Body;
            targetLip = to.Lip;
            // With a dry receiver opening, the receiver's head initially stays
            // at the lip. Once submerged, both levels change during transfer.
            double delta = Math.Abs(difference) + Source.SupplyMargin;
            double fall = Source.Full && Source.ExtraHead > 0 ? 0 : Source.Rise;
            double rise = Target.Full ? 0 : Target.Rise;
            double dry = Math.Max(0, to.Lip - Target.Surface);
            double equilibrium = fall + rise > 0 ? (delta + dry) / (fall + rise) : double.PositiveInfinity;
            if (fall > 0) equilibrium = Math.Min(equilibrium, delta / fall);
            double available = Math.Min(from.Available, Target.Full ? double.PositiveInfinity : Target.Room);
            // Judge sleep on the larger reservoir as a small level difference
            // through a short pipe can still move many litres between tanks.
            double slope = fall > 0 && rise > 0 ? Math.Min(fall, rise) : fall + rise;
            Imbalance = slope > 0 ? (delta + dry) / slope : double.PositiveInfinity;
            if (!Source.Full && Source.Rise > 0) Imbalance = Math.Min(Imbalance, from.Available);
            // Multiple simultaneous neighbours must not overshoot a common surface.
            int degree = Math.Max(Source.Links.Count, Target.Links.Count);
            Volume = Math.Min(available, Math.Min(Math.Abs(rate) * dt, equilibrium / degree));
            if (Port != null) Port.RequestedRate += Volume / dt;
        }

        internal void SharePort()
        {
            if (Volume == 0) return;
            if (Port != null && Port.RequestedRate > Port.UnitsPerSecond)
                Volume *= Port.UnitsPerSecond / Port.RequestedRate;
            Source.Outgoing += Volume;
            Target.Incoming += Volume;
        }

        internal void Scale()
        {
            if (Volume == 0) return;
            Volume *= Math.Min(Source.OutScale, Target.InScale);
            Source.Outgoing += Volume;
            Target.Incoming += Volume;
        }

        internal void Record()
        {
            if (Volume <= 0) return;
            if (Port != null) Port.LastTransfer += forward ? Volume : -Volume;
            if (Target.Run != null && Target.Run.Vertical && targetLip >= Target.Run.Floor + Target.Height)
                Target.FromAbove += Volume;
        }
    }
}
