using System;
using System.Collections.Generic;
using Core.TileEntities;
using UnityEditor.MemoryProfiler;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
        public sealed class FluidSystem
    {
        private static readonly Vector3Int[] Faces =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up,
            Vector3Int.down, Vector3Int.forward, Vector3Int.back
        };

        private readonly Dictionary<Vector3Int, PipeTile> pipes = new();
        private readonly Dictionary<(TileEntity, Vector3Int), Connection> bindings = new();
        private readonly List<Connection> connections = new();
        private readonly List<FluidNetwork> networks = new();
        private readonly Queue<PipeTile> pending = new();
        private readonly FlowSolver solver = new();
        private int nextId;
        private readonly HashSet<PipeTile> changed = new();
        private readonly HashSet<FluidNetwork> invalid = new();
        private bool dirty;
        private double damageTime;

        public IReadOnlyList<FluidNetwork> Networks => networks;

        internal void AddPipe(PipeTile pipe)
        {
            pipes.Add(pipe.Position, pipe);
            changed.Add(pipe);
            foreach (Vector3Int face in Faces) Invalidate(pipe.Position + face);
            dirty = true;
        }

        internal void RemovePipe(PipeTile pipe)
        {
            Invalidate(pipe.Position);
            changed.Remove(pipe);
            pipes.Remove(pipe.Position);
            pipe.Network = null;
            pipe.Segment = null;
            dirty = true;
        }

        private void Invalidate(Vector3Int position)
        {
            if (pipes.TryGetValue(position, out PipeTile pipe) && pipe.Network != null)
                invalid.Add(pipe.Network);
        }

        internal void Connect(TileEntity owner, Vector3Int face, FluidPort port, InlinePump pump,
            Vector3Int outlet, bool persistent)
        {
            if (face.sqrMagnitude != 1 || (port == null &&
                (pump == null || outlet.sqrMagnitude != 1 || outlet == face)))
                throw new ArgumentException("Use adjacent pipe faces and distinct pump ends.");

            if (!bindings.TryGetValue((owner, face), out Connection c))
            {
                c = new Connection { Owner = owner, Face = face };
                connections.Add(c);
                bindings.Add((owner, face), c);
            }

            if (port != c.Port || pump != c.Pump || c.Outlet != outlet)
            {
                Invalidate(owner.Position + face);
                if (c.Pump != null) Invalidate(owner.Position + c.Outlet);
                if (pump != null) Invalidate(owner.Position + outlet);
                c.Port = port;
                c.Pump = pump;
                c.Outlet = outlet;
                dirty = true;
            }
            c.Persistent = persistent;
            c.Requested = true;
        }
        
        internal void Disconnect(TileEntity owner, Vector3Int face)
        {
            if (!bindings.TryGetValue((owner, face), out Connection c)) return;
            Invalidate(owner.Position + face);
            if (c.Pump != null) Invalidate(owner.Position + c.Outlet);
            bindings.Remove((owner, face));
            connections.Remove(c);
            dirty = true;
        }

        internal void Disconnect(TileEntity owner)
        {
            if (bindings.Count == 0) return;
            foreach (Vector3Int face in Faces) Disconnect(owner, face);
        }

        // Called once after all OnInstantTick callbacks, even when all ports are persistent.
        internal void Tick(float seconds)
        {
            for (int i = connections.Count - 1; i >= 0; --i)
            {
                Connection c = connections[i];
                if (c.Port != null) c.Port.LastTransfer = 0;
                // Keep the physical tap cached while a machine is idle.
                c.Active = c.Persistent || c.Requested;
                c.Requested = false;
            }
            if (dirty) Rebuild();
            if (seconds <= 0 || pipes.Count == 0) return;

            solver.Step(networks, connections, seconds);
            damageTime += seconds;
            if (damageTime < 1) return;
            damageTime %= 1;
            foreach (FluidNetwork network in networks)
            {
                if (network.Pressure <= FluidPhysics.SteelRating) continue;
                foreach (PipeTile pipe in network.Pipes)
                    if (pipe.Pressure > FluidPhysics.SteelRating)
                        pipe.World.DamageBlockAtWorldPos(pipe.Position, 1, out _);
            }
        }
        
        private void Rebuild()
        {
            dirty = false;
            solver.Reset(invalid);
            // Batch all edits this tick. An unrelated chunk loading must not
            // force every pipeline in the world to be walked again.
            foreach (FluidNetwork old in invalid)
            foreach (PipeTile p in old.pipes)
                if (p.Network == old) changed.Add(p);
            networks.RemoveAll(invalid.Contains);
            invalid.Clear();
            var terminals = new HashSet<Vector3Int>();
            var shared = new HashSet<Vector3Int>();
            void MarkTap(Vector3Int position)
            {
                if (!terminals.Add(position)) shared.Add(position);
            }

            foreach (Connection c in connections)
            {
                MarkTap(c.Owner.Position + c.Face);
                if (c.Pump != null) MarkTap(c.Owner.Position + c.Outlet);
            }

            // Collapse degree-two chains once, including horizontal bends. Keep
            // elevation changes, tees and port taps as explicit pressure points.
            var links = new Dictionary<PipeTile, List<PipeTile>>(changed.Count);
            foreach (PipeTile pipe in changed)
            {
                pipe.Network = null;
                pipe.Segment = null;
                var neighbours = new List<PipeTile>(2);
                foreach (Vector3Int face in Faces)
                    if (pipes.TryGetValue(pipe.Position + face, out PipeTile other))
                        neighbours.Add(other);
                links.Add(pipe, neighbours);
            }

            bool Junction(PipeTile p)
            {
                var adjacent = links[p];
                return shared.Contains(p.Position) || adjacent.Count > 2 || (adjacent.Count == 2 &&
                                                                             (terminals.Contains(p.Position) ||
                                                                              (adjacent[0].Position.y == p.Position.y) != (adjacent[1].Position.y == p.Position.y)));
            }
            
                        foreach (PipeTile root in changed)
            {
                if (root.Network != null) continue;
                var network = new FluidNetwork(++nextId);
                networks.Add(network);
                root.Network = network;
                pending.Enqueue(root);
                while (pending.Count > 0)
                {
                    PipeTile p = pending.Dequeue();
                    network.pipes.Add(p);
                    network.StoredAmount += p.FluidAmount;
                    foreach (PipeTile other in links[p])
                    {
                        if (other.Network != null) continue;
                        other.Network = network;
                        pending.Enqueue(other);
                    }
                }

                // Start at ends first. The second pass picks up closed rings.
                for (int pass = 0; pass < 2; pass++)
                foreach (PipeTile first in network.pipes)
                {
                    if (first.Segment != null) continue;
                    var adjacent = links[first];
                    if (pass == 0 && !Junction(first) && adjacent.Count == 2 &&
                        !Junction(adjacent[0]) && !Junction(adjacent[1])) continue;

                    var run = new PipeSegment();
                    network.segments.Add(run);
                    PipeTile current = first;
                    while (current != null)
                    {
                        current.Segment = run;
                        current.SegmentIndex = run.Pipes.Count;
                        run.Pipes.Add(current);
                        run.Amount += current.FluidAmount;
                        if (Junction(current)) break;
                        PipeTile next = null;
                        foreach (PipeTile other in links[current])
                            if (other.Segment == null && !Junction(other))
                            {
                                next = other;
                                break;
                            }
                        current = next;
                    }
                    run.Initialize();
                }
            }
                        
            foreach (PipeTile pipe in changed)
            foreach (PipeTile other in links[pipe])
                if (pipe.Segment != other.Segment)
                    pipe.Segment.EndAt(pipe).Neighbours.Add(other.Segment.EndAt(other));

            PipeSegment.End At(Vector3Int pos) =>
                pipes.TryGetValue(pos, out PipeTile pipe) ? pipe.Segment.EndAt(pipe) : null;

            foreach (Connection c in connections)
            {
                c.In = At(c.Owner.Position + c.Face);
                c.Out = c.Pump == null ? null : At(c.Owner.Position + c.Outlet);
                if (c.In == null || !changed.Contains(c.In.Run.Pipes[0])) continue;
                c.In.Connections.Add(c);
                if (c.Port != null)
                    c.In.Run.Pipes[0].Network.ports.Add(c.Port);
            }
            changed.Clear();
        }
    }
}
