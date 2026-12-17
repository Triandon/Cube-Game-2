using System;
using System.Collections.Generic;
using static Core.NetworkManagment.Fluids.FluidPhysics;

namespace Core.NetworkManagment.Fluids
{
    // All networks sharing a tank or a pump are solved in the same time slice.
        // Only the two ends of a sector (one when connected) participate in the
        // equations. Interior water fronts are advanced by the sector itself.
        internal sealed class FlowSolver : IDisposable
        {
            internal readonly List<FluidNetwork> Networks;
            internal readonly List<Connection> Connections;
            internal readonly LinkedListNode<FlowSolver> Ticket;
            internal double LastTime;
            internal bool Overpressure { get; private set; }

            private readonly List<HydraulicLink> links = new();
            private readonly List<Chamber> nodes = new();
            private readonly List<Chamber> flooded = new();
            private readonly List<Chamber> column = new();
            private readonly List<(Chamber Node, HydraulicLink Link)> boundaries = new();
            private readonly Dictionary<FluidStorage, Chamber> tanks = new();
            private readonly HashSet<FluidPort> ports = new();
            private readonly HashSet<InlinePump> pumps = new();
            private readonly Action<FlowSolver> wake;
            private bool stepping;

            internal FlowSolver(List<FluidNetwork> networks, List<Connection> connections, Action<FlowSolver> wake)
            {
                Networks = networks;
                Connections = connections;
                this.wake = wake;
                Ticket = new LinkedListNode<FlowSolver>(this);
                var seen = new HashSet<PipeSegment.End>();

                void AddEnd(PipeSegment.End end)
                {
                    seen.Add(end);
                    foreach (var other in end.Neighbours)
                        if (!seen.Contains(other))
                            links.Add(new HydraulicLink(end, other));
                }

                foreach (FluidNetwork network in Networks)
                {
                    network.Group = this;
                    foreach (var run in network.segments)
                    {
                        AddEnd(run.A);
                        AddEnd(run.B);
                    }
                }

                foreach (Connection c in Connections)
                {
                    c.Group = this;
                    if (c.In == null) continue;
                    if (c.Port != null)
                    {
                        FluidStorage storage = c.Port.Storage;
                        if (!tanks.TryGetValue(storage, out Chamber tank))
                        {
                            tanks.Add(storage, tank = new Chamber(storage));
                            storage.Changed += WaterChanged;
                            storage.SettingsChanged += Wake;
                        }

                        if (ports.Add(c.Port)) c.Port.Changed += Wake;
                        links.Add(new HydraulicLink(c, tank));
                    }
                    else if (c.Out != null)
                    {
                        if (pumps.Add(c.Pump)) c.Pump.Changed += Wake;
                        links.Add(new HydraulicLink(c, null));
                    }
                }
            }

            internal void ClearTransfers()
            {
                foreach (FluidPort port in ports) port.LastTransfer = 0;
            }

            public void Dispose()
            {
                foreach (var storage in tanks.Keys)
                {
                    storage.Changed -= WaterChanged;
                    storage.SettingsChanged -= Wake;
                }

                foreach (FluidPort port in ports) port.Changed -= Wake;
                foreach (InlinePump pump in pumps) pump.Changed -= Wake;
                foreach (Connection c in Connections) c.Group = null;
                foreach (FluidNetwork network in Networks) network.Group = null;
            }

            private void Wake() => wake(this);

            private void WaterChanged()
            {
                if (stepping || Ticket.List != null) return;
                // Compare with the state at sleep so a trickle adds up across events.
                foreach (var pair in tanks)
                    if (Math.Abs(pair.Key.StoredAmount - pair.Value.Amount) >= WakeLitres - 1e-10)
                    {
                        Wake();
                        return;
                    }
            }

            internal bool Step(double elapsedSeconds)
            {
                stepping = true;
                try
                {
                    // Use game time even when this group waited in the round robin.
                    // Small internal steps bound changes of head, direction and wet area.
                    bool active;
                    do
                    {
                        double dt = Math.Min(0.05, elapsedSeconds);
                        active = Solve(dt);
                        elapsedSeconds -= dt;
                    } while (active && elapsedSeconds > 1e-9);

                    if (!active)
                        foreach (var pair in tanks)
                            pair.Value.Amount = pair.Key.StoredAmount;
                    return active;
                }
                finally
                {
                    stepping = false;
                }
            }

            private static readonly Comparison<Chamber> DescendingHead =
                (a, b) => b.Head.CompareTo(a.Head);

            private bool Solve(double dt)
            {
                nodes.Clear();
                flooded.Clear();
                foreach (Chamber tank in tanks.Values) nodes.Add(tank);
                foreach (var network in Networks)
                foreach (var run in network.segments)
                {
                    nodes.Add(run.A.Body);
                    if (run.B.Body != run.A.Body) nodes.Add(run.B.Body);
                }

                foreach (Chamber node in nodes)
                {
                    node.Prepare();
                    if (node.Full) flooded.Add(node);
                }

                foreach (HydraulicLink link in links) link.Prepare();
                SolvePressure();
                // The upstream limit has to reach every downstream chamber even
                // when the pipes were built from the top of a riser downward.
                flooded.Sort(DescendingHead);
                foreach (var node in flooded)
                    if (node.ExtraHead > 0)
                        foreach (var edge in node.Links)
                            edge.SupplyHead(node);
                foreach (HydraulicLink link in links) link.Propose(dt);
                foreach (HydraulicLink link in links) link.SharePort();
                Balance();

                bool active = false;
                foreach (HydraulicLink link in links)
                {
                    link.Record();
                    // Use the volume needed to reach equilibrium, never L per tick.
                    if (link.Volume > 1e-12 && (link.Imbalance > SleepLitres ||
                                                (!link.Target.Full && link.Volume >= link.Target.Room - 1e-9)))
                        active = true;
                }

                foreach (Chamber node in nodes) node.Apply();

                Overpressure = false;
                foreach (var network in Networks)
                {
                    network.StoredAmount = network.Pressure = 0;
                    foreach (var run in network.segments)
                    {
                        bool moving = run.Moving;
                        run.Advance(dt);
                        // On arrival the newly connected end needs one more solve.
                        if (moving || run.Moving) active = true;
                        network.StoredAmount += run.Amount;
                        double peak = Math.Max(run.PressureAt(0), run.PressureAt(run.Pipes.Count - 1));
                        network.Pressure = Math.Max(network.Pressure, peak);
                        if (peak > run.A.Pipe.MaxPressure) Overpressure = true;
                    }
                }

                return active;
            }
            
            // The resistance of a port can be thousands of times that of the
            // pipe. First balance the external flows of each connected, flooded
            // section at a common head. The local solve then resolves friction
            // within the section instead of inching from one port's head to the other.
            private void SeedPressure(Chamber first)
            {
                column.Clear();
                boundaries.Clear();
                first.Visited = true;
                column.Add(first);
                double lower = first.Surface, upper = first.Surface;
                for (int i = 0; i < column.Count; ++i)
                {
                    Chamber node = column[i];
                    lower = Math.Min(lower, node.Surface);
                    foreach (HydraulicLink edge in node.Links)
                    {
                        Chamber other = edge.Other(node);
                        if (edge.IsPipe && other.Full)
                        {
                            if (other.Visited) continue;
                            other.Visited = true;
                            column.Add(other);
                            continue;
                        }
                        boundaries.Add((node, edge));
                        if (edge.Into(node) > 0) upper = Math.Max(upper, edge.MaxHead(node));
                    }
                }
                if (column.Count == 1 || boundaries.Count == 0) return;
                for (int j = 0; j < 44 && upper - lower > 1e-11; ++j)
                {
                    double head = 0.5 * (lower + upper);
                    double inflow = 0;
                    foreach (var (node, edge) in boundaries)
                    {
                        node.ExtraHead = Math.Max(0, head - node.Surface);
                        inflow += edge.Into(node);
                    }
                    if (inflow > 0) lower = head;
                    else upper = head;
                }
                foreach (var node in column)
                    node.ExtraHead = Math.Max(0, upper - node.Surface);
            }
            
            // A full pipe cannot store another litre. Solve for the excess head at
            // which its net inflow is zero, or let it drain at atmospheric pressure.
            // Iteration across neighbours also supports parallel paths and loops.
            private void SolvePressure()
            {
                foreach (Chamber node in flooded)
                    if (!node.Visited) SeedPressure(node);

                for (int pass = 0; pass < 32; ++pass)
                {
                    double change = 0;
                    foreach (Chamber node in flooded)
                    {
                        double previous = node.ExtraHead;
                        node.ExtraHead = 0;
                        double incoming = 0, upper = 0;
                        foreach (var edge in node.Links)
                        {
                            incoming += edge.Into(node);
                            upper = Math.Max(upper, edge.MaxHead(node) - node.Surface);
                        }
                        if (incoming > 0)
                        {
                            double lower = 0;
                            for (int j = 0; j < 44 && upper - lower > 1e-12; j++)
                            {
                                node.ExtraHead = 0.5 * (lower + upper);
                                incoming = 0;
                                foreach (var edge in node.Links) incoming += edge.Into(node);
                                if (incoming > 0) lower = node.ExtraHead;
                                else upper = node.ExtraHead;
                            }
                            node.ExtraHead = upper;
                        }
                        change = Math.Max(change, Math.Abs(previous - node.ExtraHead));
                    }
                    if (change < 1e-9) break;
                }
            }
            
            // Project all requests onto shared volume and free-space budgets before
            // applying any of them. A full junction can pass on what it receives.
            private void Balance()
            {
                for (int pass = 0; pass <= flooded.Count + 1; ++pass)
                {
                    bool limited = false;
                    foreach (var node in nodes)
                    {
                        double supply = node.Amount;
                        if (node.Full && node.ExtraHead > 0)
                            supply = Math.Min(supply, node.Incoming);
                        double room = node.Full ? node.Outgoing : Math.Max(0, node.Room);
                        node.OutScale = node.Outgoing > supply ? supply / node.Outgoing : 1;
                        node.InScale = node.Incoming > room ? room / node.Incoming : 1;
                        if (node.OutScale < 1 || node.InScale < 1) limited = true;
                    }
                    if (!limited) break;
                    // Recount from positive transfers instead of subtracting nearly
                    // equal values. Even a tiny negative balance can invert a limit.
                    foreach (var node in nodes) node.Incoming = node.Outgoing = 0;
                    foreach (var edge in links) edge.Scale();
                }
            }
        }
}
