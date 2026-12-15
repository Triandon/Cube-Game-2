using System;
using System.Collections.Generic;
using static Core.NetworkManagment.Fluids.FluidPhysics;

namespace Core.NetworkManagment.Fluids
{
        // All routes using a port, run or pump share its rate limit and pressure drop.
    internal sealed class FlowLimit
    {
        internal double Rate, Resistance, MaxRate;
        internal double Loss => Resistance * Rate * Rate;
        internal double Scale => Rate > MaxRate ? MaxRate / Rate : 1;

        internal void Prepare(double resistance, double maxRate)
        {
            Resistance = Math.Max(0, resistance);
            MaxRate = Math.Max(0, maxRate);
            Rate = 0;
        }
    }

    internal sealed class FlowSolver
    {
        // Indices into the traversal list let outlets share their upstream path.
        private struct Visit
        {
            internal int Parent;
            internal PipeSegment.End Inlet;
            internal Connection Source;
            internal InlinePump Pump;
            internal double Head, Loss, Scale;
        }

        private struct Route
        {
            internal int Last;
            internal Connection Receiver; // null when filling a front
            internal double TargetHead;
            internal double Rate, Difference;
            internal bool Drain;
        }

        private readonly List<Visit> visits = new();
        private readonly List<Route> routes = new();
        private readonly Dictionary<(Connection Source, Connection Receiver, PipeSegment.End Front), double> fractions = new();
        private readonly Queue<PipeSegment.End> air = new();
        private int search;

        internal void Reset(HashSet<FluidNetwork> invalid)
        {
            visits.Clear();
            routes.Clear();
            var stale = new List<(Connection, Connection, PipeSegment.End)>();
            bool Changed(PipeSegment.End end)
            {
                if (end == null) return false;
                FluidNetwork network = end.Run.Pipes[0].Network;
                return network == null || invalid.Contains(network);
            }
            foreach (var key in fractions.Keys)
                if (Changed(key.Source?.In) || Changed(key.Receiver?.In ?? key.Front))
                    stale.Add(key);
            foreach (var key in stale) fractions.Remove(key);
        }
        
        internal void Step(List<FluidNetwork> networks, List<Connection> connections, double dt)
        {
            visits.Clear();
            routes.Clear();
            foreach (var network in networks)
            {
                network.Pressure = 0;
                foreach (var run in network.segments) run.Prepare(dt);
            }
            foreach (var c in connections)
            {
                if (c.Port != null)
                {
                    c.Port.Limit.Prepare(c.Port.Resistance, c.Port.UnitsPerSecond);
                    FluidStorage storage = c.Port.Storage;
                    storage.Supply.Prepare(0, storage.StoredAmount / dt);
                    storage.Intake.Prepare(0, storage.FreeSpaceLeft / dt);
                }
                else
                    c.Pump.Limit.Prepare(c.Pump.Resistance, c.Pump.UnitsPerSecond);
            }

            foreach (var c in connections)
            {
                if (c.In == null || !c.Active) continue;
                if (CanReceive(c) && c.Port.Mode == FluidMode.Pull)
                    Evacuate(c.In, c.Head - Elevation(c.PortY));
                if (c.Out != null && c.Pump.UnitsPerSecond > 0)
                    Evacuate(c.In, Math.Max(MinimumGauge, -c.Pump.Pressure));
            }

            foreach (var c in connections)
                if (c.Active && c.In != null && c.Port != null &&
                    c.Port.AllowsWater && c.Port.Supplies &&
                    c.Available > 0 &&
                    c.Port.UnitsPerSecond > 0)
                    Trace(c);

            // Suction or gravity can also draw from the wet end of an isolated run.
            foreach (var c in connections)
            {
                if (c.In == null || c.In.Run.Supplied || !CanReceive(c) || c.In.Available == 0) continue;
                visits.Add(new Visit { Parent = -1, Inlet = c.In, Head = Elevation(c.In.FrontHeight) });
                routes.Add(new Route { Last = visits.Count - 1, Receiver = c, TargetHead = c.Head, Drain = true });
            }

            Balance(dt);
            RecordPressures();
            foreach (Route route in routes) Transfer(route, dt);
            foreach (var network in networks)
                foreach (var run in network.segments)
                    network.Pressure = Math.Max(network.Pressure,
                        Math.Max(run.PressureAt(0), run.PressureAt(run.Pipes.Count - 1)));
        }

        private static bool CanReceive(Connection c) => c.Active && c.Port != null && c.Port.Receives &&
            c.Port.AllowsWater && c.Port.Storage.FreeSpaceLeft > 0 && c.Port.UnitsPerSecond > 0;
        
                // A pull can prime connected dry sections around bends. A wet plug
        // blocks the air path. Air mass and compression are not simulated.
        private void Evacuate(PipeSegment.End inlet, double gauge)
        {
            if (gauge >= 0) return;
            air.Enqueue(inlet);
            while (air.Count != 0)
            {
                PipeSegment.End end = air.Dequeue();
                PipeSegment run = end.Run;
                if (run.AirGauge <= gauge || run.Pipes[end.Start].FluidAmount == PipeLitres) continue;
                run.AirGauge = gauge;
                if (run.Amount > 0) continue;
                foreach (PipeSegment.End other in Exit(end).Neighbours) air.Enqueue(other);
            }
        }

                // Stop at the first air gap on each branch. A dry downhill leg cannot
        // contribute siphon head. A primed column may sustain sub-atmospheric pressure.
        private void Trace(Connection source)
        {
            int start = visits.Count;
            search++;
            Enqueue(source.In, -1, source, null, source.Head);
            for (int i = start; i < visits.Count; i++)
            {
                Visit v = visits[i];
                PipeSegment.End end = v.Inlet;
                PipeSegment run = end.Run;
                if (v.Head - Elevation(Math.Max(end.Height, end.FrontHeight)) < MinimumGauge)
                    continue;
                run.Supplied = true;

                if (!run.Full)
                {
                    double target = Elevation(end.FrontHeight) + run.AirGauge;
                    if (v.Head > target)
                        routes.Add(new Route { Last = i, TargetHead = target });
                    continue;
                }

                PipeSegment.End exit = Exit(end);
                foreach (PipeSegment.End next in exit.Neighbours)
                    Enqueue(next, i, source, null, v.Head);

                foreach (Connection c in exit.Connections)
                {
                    if (c.Active && c.Out != null && c.Pump.UnitsPerSecond > 0 &&
                        v.Head - Elevation(c.Owner.Position.y) >= MinimumGauge)
                        Enqueue(c.Out, i, source, c.Pump, v.Head + Math.Max(0, c.Pump.Pressure));
                    else if (CanReceive(c) && c.Port.Storage != source.Port.Storage && v.Head > c.Head)
                        routes.Add(new Route { Last = i, Receiver = c, TargetHead = c.Head });
                }
            }
        }

        private static PipeSegment.End Exit(PipeSegment.End end) => end.Run.Pipes.Count == 1 ? end : end.Opposite;

        private void Enqueue(PipeSegment.End inlet, int parent, Connection source, InlinePump pump, double head)
        {
            // One spanning tree per source bounds work even for cyclic pipe layouts.
            if (inlet.Run.Visit == search) return;
            inlet.Run.Visit = search;
            visits.Add(new Visit { Inlet = inlet, Parent = parent, Source = source, Pump = pump, Head = head });
        }

        // The available head is spent along the entire path. The first estimate
        // assumes no other flow. Later passes include the combined flow on each
        // shared leg, whose friction loss grows with the square of that flow.
        private double Estimate(Route route, bool first)
        {
            double total = 0;
            void Include(FlowLimit limit) => total += first ? limit.Resistance : limit.Loss;
            if (route.Receiver != null) Include(route.Receiver.Port.Limit);
            if (!route.Drain) Include(visits[route.Last].Source.Port.Limit);
            for (int i = route.Last; i >= 0; i = visits[i].Parent)
            {
                Visit v = visits[i];
                Include(v.Inlet.Run.Limit);
                if (v.Pump != null) Include(v.Pump.Limit);
            }
            if (route.Difference <= 0 || total <= 0) return 0;
            return (first ? 1 : route.Rate) * Math.Sqrt(route.Difference / total);
        }

        private double UpdateLimits(Route route, double delta)
        {
            double scale = 1;
            void Apply(FlowLimit limit)
            {
                limit.Rate += delta;
                scale = Math.Min(scale, limit.Scale);
            }
            if (route.Receiver != null)
            {
                Apply(route.Receiver.Port.Limit);
                Apply(route.Receiver.Port.Storage.Intake);
            }
            if (!route.Drain)
            {
                FluidPort source = visits[route.Last].Source.Port;
                Apply(source.Limit);
                Apply(source.Storage.Supply);
            }
            for (int i = route.Last; i >= 0; i = visits[i].Parent)
            {
                Visit step = visits[i];
                Apply(step.Inlet.Run.Limit);
                if (step.Pump != null) Apply(step.Pump.Limit);
            }
            return scale;
        }

        private void Balance(double dt)
        {
            // Compute all changes before applying them so registration order cannot
            // give the first machine exclusive use of a shared supply.
            for (int pass = 0; pass < 20; pass++)
            {
                bool settled = true;
                for (int i = 0; i < routes.Count; i++)
                {
                    Route route = routes[i];
                    Visit last = visits[route.Last];
                    route.Difference = last.Head - route.TargetHead;
                    double rate = Estimate(route, pass == 0);
                    if (route.Receiver == null) rate = Math.Min(rate, last.Inlet.FillSpace / dt);
                    if (route.Drain) rate = Math.Min(rate, last.Inlet.Available / dt);
                    if (Math.Abs(rate - route.Rate) > 0.0001) settled = false;
                    route.Rate = rate;
                    routes[i] = route;
                }
                Recount();
                if (settled) break;
            }

            for (int i = 0; i < routes.Count; i++)
            {
                Route route = routes[i];
                route.Rate *= UpdateLimits(route, 0);
                routes[i] = route;
            }
            Recount();
        }


                private void Recount()
        {
            foreach (Visit v in visits)
            {
                v.Inlet.Run.Limit.Rate = 0;
                if (v.Source != null)
                    v.Source.Port.Limit.Rate = v.Source.Port.Storage.Supply.Rate = 0;
                if (v.Pump != null) v.Pump.Limit.Rate = 0;
            }
            foreach (Route route in routes)
                if (route.Receiver != null)
                    route.Receiver.Port.Limit.Rate = route.Receiver.Port.Storage.Intake.Rate = 0;
            foreach (Route route in routes) UpdateLimits(route, route.Rate);
        }

        // Never use the fall after a crest to pull the column below vapour
        // pressure at the crest. Reduce the flow to the available friction budget.
        private void RecordPressures()
        {
            bool limited = false;
            for (int i = 0; i < visits.Count; i++)
            {
                Visit v = visits[i];
                if (v.Source == null) continue;
                v.Loss = v.Parent < 0 ? v.Source.Port.Limit.Loss :
                    visits[v.Parent].Loss + (v.Pump?.Limit.Loss ?? 0);
                v.Scale = v.Parent < 0 ? 1 : visits[v.Parent].Scale;
                v.Loss += v.Inlet.Run.Limit.Loss;
                double margin = v.Head - Elevation(Math.Max(v.Inlet.Height, v.Inlet.FrontHeight)) - MinimumGauge;
                if (v.Loss > margin && v.Loss > 0)
                    v.Scale = Math.Min(v.Scale, Math.Sqrt(Math.Max(0, margin) / v.Loss));
                visits[i] = v;
            }
            for (int i = 0; i < routes.Count; i++)
            {
                Route route = routes[i];
                if (route.Drain || visits[route.Last].Scale >= 1) continue;
                route.Rate *= visits[route.Last].Scale;
                routes[i] = route;
                limited = true;
            }
            if (limited) Recount();

            for (int i = 0; i < visits.Count; i++)
            {
                Visit v = visits[i];
                if (v.Source == null) continue;
                v.Loss = v.Parent < 0 ? v.Source.Port.Limit.Loss :
                    visits[v.Parent].Loss + (v.Pump?.Limit.Loss ?? 0);
                v.Inlet.Run.SetHead(v.Inlet, v.Head - v.Loss, v.Inlet.Run.Limit.Loss);
                v.Loss += v.Inlet.Run.Limit.Loss;
                visits[i] = v;
            }
        }

        // Avoid swapping the levels of two small tanks on a slow frame. Find the
        // largest whole-litre transfer that still leaves a nonnegative head.
        private static long BeforeEquilibrium(
            Connection source,
            Connection target,
            double head,
            long amount)
        {
            long from = source.Port.Storage.StoredAmount;
            long to = target.Port.Storage.StoredAmount;

            double initial = source.Head - target.Head;

            bool Allowed(long n) =>
                head
                + source.HeadAt(from - n)
                - target.HeadAt(to + n)
                >= initial - 1e-9;

            if (Allowed(amount))
                return amount;

            long low = 0;
            long high = amount;

            while (high - low > 1)
            {
                long mid = low + (high - low) / 2;

                if (Allowed(mid))
                    low = mid;
                else
                    high = mid;
            }

            return low;
        }

        private void Transfer(Route route, double dt)
        {
            Visit v = visits[route.Last];
            var key = (v.Source, route.Receiver, route.Receiver == null ? v.Inlet : null);
            fractions.TryGetValue(key, out double carry);
            double requested = route.Rate * dt + carry;
            long amount = (long)requested;
            fractions[key] = requested - amount;
            if (amount <= 0) return;

            FluidPort receiver = route.Receiver?.Port;
            long free = receiver?.Storage.FreeSpaceLeft ??
                ((long)v.Inlet.Run.Pipes.Count * PipeLitres - v.Inlet.Run.Amount);
            amount = Math.Min(free, amount);
            if (receiver == null && !v.Inlet.Run.Full)
                amount = Math.Min(v.Inlet.FillSpace, amount);
            if (route.Drain)
            {
                amount = Math.Min(v.Inlet.Available, amount);
                v.Inlet.Drain(amount);
            }
            else
            {
                FluidStorage from = v.Source.Port.Storage;

                // Never extract water below the outlet.
                amount = Math.Min(v.Source.Available, amount);

                if (receiver != null)
                {
                    amount = BeforeEquilibrium(
                        v.Source,
                        route.Receiver,
                        route.Difference,
                        amount);
                }

                amount = from.Drain(amount);

                v.Source.Port.LastTransfer += amount;
            }

            if (receiver == null)
                v.Inlet.Fill(amount);
            else
            {
                receiver.Storage.Fill(FluidType.Water, amount);
                receiver.LastTransfer -= amount;
            }
        }
    }
}
