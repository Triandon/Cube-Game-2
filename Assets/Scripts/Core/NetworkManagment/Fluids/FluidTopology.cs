using System.Collections.Generic;
using Core.TileEntities;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    // Only topology edits walk individual pipes. A group of edits between ticks
        // replaces the affected connected components together, including any splits.
        internal sealed class FluidTopology
        {
            private readonly Dictionary<Vector3Int, PipeTile> pipes = new();
            private readonly HashSet<PipeTile> changed = new();
            private readonly HashSet<FluidNetwork> invalid = new();
            private int nextId;

            internal readonly List<FluidNetwork> Networks = new();
            internal IEnumerable<FluidNetwork> Invalidated => invalid;
            internal bool Dirty { get; private set; }

            internal void AddPipe(PipeTile pipe)
            {
                pipes.Add(pipe.Position, pipe);
                changed.Add(pipe);
                Dirty = true;
                foreach (var direction in PipeTile.Directions)
                    Invalidate(pipe.Position + direction.Offset);
            }

            internal void RemovePipe(PipeTile pipe)
            {
                Invalidate(pipe.Position);
                changed.Remove(pipe);
                pipes.Remove(pipe.Position);
                pipe.DetachSegment();
                pipe.Network = null;
            }

            internal void Invalidate(Vector3Int position)
            {
                if (!pipes.TryGetValue(position, out PipeTile pipe)) return;
                Dirty = true;
                if (pipe.Network != null) invalid.Add(pipe.Network);
            }

            // Temporary adjacency for the pipes being rebuilt. Machine faces count
            // as connections when deciding whether a pipe has to stand on its own.
            private sealed class Site
            {
                internal readonly PipeTile Pipe;
                internal readonly List<Site> Neighbours = new(2);
                internal bool Vertical;
                private bool horizontal;
                private int faces;

                internal Site(PipeTile pipe) => Pipe = pipe;

                internal void AddFace(Vector3Int direction)
                {
                    faces++;
                    if (direction.y == 0) horizontal = true;
                    else Vertical = true;
                }

                private bool Junction => faces > 2 || (horizontal && Vertical);

                internal bool CanJoin(Site other) =>
                    !Junction && !other.Junction &&
                    Pipe.Capacity == other.Pipe.Capacity &&
                    Pipe.MaxPressure == other.Pipe.MaxPressure &&
                    Pipe.Roughness == other.Pipe.Roughness;

                internal bool Interior => Neighbours.Count == 2 &&
                                          CanJoin(Neighbours[0]) && CanJoin(Neighbours[1]);
            }

            internal void Rebuild(List<Connection> connections)
            {
                if (!Dirty) return;
                foreach (FluidNetwork old in invalid)
                foreach (PipeTile pipe in old.pipes)
                    if (pipe.Network == old)
                        changed.Add(pipe);
                Networks.RemoveAll(invalid.Contains);
                invalid.Clear();

                // Snapshot old positions before assigning any new indices. A cut
                // through a wet front must leave the dry side dry.
                var sites = new Dictionary<Vector3Int, Site>(changed.Count);
                foreach (PipeTile pipe in changed)
                {
                    pipe.DetachSegment();
                    pipe.Network = null;
                    sites.Add(pipe.Position, new Site(pipe));
                }

                foreach (Site site in sites.Values)
                foreach (var direction in PipeTile.Directions)
                {
                    if (!sites.TryGetValue(site.Pipe.Position + direction.Offset, out Site other)) continue;
                    site.Neighbours.Add(other);
                    site.AddFace(direction.Offset);
                }

                foreach (Connection c in connections)
                {
                    if (sites.TryGetValue(c.Owner.Position + c.Face, out Site inlet))
                        inlet.AddFace(c.Face);
                    if (c.Pump != null && sites.TryGetValue(c.Owner.Position + c.Outlet, out Site outlet))
                        outlet.AddFace(c.Outlet);
                }

                var pending = new Queue<Site>();
                foreach (Site root in sites.Values)
                {
                    if (root.Pipe.Network != null) continue;
                    var network = new FluidNetwork(++nextId);
                    Networks.Add(network);
                    root.Pipe.Network = network;
                    pending.Enqueue(root);
                    while (pending.Count > 0)
                    {
                        Site site = pending.Dequeue();
                        network.pipes.Add(site.Pipe);
                        network.Capacity += site.Pipe.Capacity;
                        network.StoredAmount += site.Pipe.FluidAmount;
                        foreach (Site other in site.Neighbours)
                        {
                            if (other.Pipe.Network != null) continue;
                            other.Pipe.Network = network;
                            pending.Enqueue(other);
                        }
                    }
                }

                // Start chains at an end so their tile indices follow the path.
                // Only untapped horizontal rings have no end in the first pass.
                foreach (Site site in sites.Values)
                    if (site.Pipe.Segment == null && !site.Interior)
                        BuildSegment(site);
                foreach (Site site in sites.Values)
                    if (site.Pipe.Segment == null)
                        BuildSegment(site);

                // Each physical edge occurs in both adjacency lists, once per end.
                foreach (Site site in sites.Values)
                foreach (Site other in site.Neighbours)
                {
                    PipeTile a = site.Pipe, b = other.Pipe;
                    if (a.Segment != b.Segment)
                        a.Segment.EndAt(a).Neighbours.Add(b.Segment.EndAt(b));
                }

                foreach (Connection c in connections)
                {
                    c.In = At(c.Owner.Position + c.Face);
                    c.Out = c.Pump == null ? null : At(c.Owner.Position + c.Outlet);
                    if (c.Port != null && c.In != null && changed.Contains(c.In.Pipe))
                        c.In.Pipe.Network.ports.Add(c.Port);
                }

                changed.Clear();
                Dirty = false;
            }

            private PipeSegment.End At(Vector3Int pos) =>
                pipes.TryGetValue(pos, out PipeTile pipe) ? pipe.Segment.EndAt(pipe) : null;

            private static void BuildSegment(Site start)
            {
                var run = new PipeSegment();
                start.Pipe.Network.segments.Add(run);
                Site current = start;
                while (current != null)
                {
                    current.Pipe.Segment = run;
                    run.Pipes.Add(current.Pipe);
                    Site next = null;
                    foreach (Site other in current.Neighbours)
                    {
                        if (other.Pipe.Segment != null || !current.CanJoin(other)) continue;
                        next = other;
                        break;
                    }

                    current = next;
                }

                if (start.Vertical && run.Pipes[0].Position.y > run.Pipes[run.Pipes.Count - 1].Position.y)
                    run.Pipes.Reverse();
                for (int i = 0; i < run.Pipes.Count; i++)
                    run.Pipes[i].SegmentIndex = i;
                run.Initialize(start.Vertical);
            }
        }
}
