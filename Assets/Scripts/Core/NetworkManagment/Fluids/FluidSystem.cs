using System;
using System.Collections.Generic;
using Core.TileEntities;
using UnityEditor.MemoryProfiler;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    public sealed class FluidSystem
    {
        private readonly FluidTopology topology = new();
        private readonly Dictionary<(TileEntity, Vector3Int), Connection> bindings = new();
        private readonly List<Connection> connections = new();
        
        private readonly HashSet<Connection> requests = new();
        private readonly LinkedList<FlowSolver> active = new();
        private readonly List<FlowSolver> previous = new();
        private readonly HashSet<FlowSolver> overpressure = new();
        private LinkedListNode<FlowSolver> regular;
        private bool preferRegular;
        private double time, damageTime, roundStarted;

        public IReadOnlyList<FluidNetwork> Networks => topology.Networks;
        public int ActiveCount => active.Count;
        // Budget in groups, not pipes. A one-tick machine request must run
        // before it expires, even when ordinary work is backlogged.
        public int CalculationsPerTick { get; set; } = 200;

        internal void AddPipe(PipeTile pipe) => topology.AddPipe(pipe);
        internal void RemovePipe(PipeTile pipe) => topology.RemovePipe(pipe);

        internal void Connect(TileEntity owner, Vector3Int face, FluidPort port, InlinePump pump,
            Vector3Int outlet, bool persistent)
        {
            if (face.sqrMagnitude != 1 || (port == null &&
                (pump == null || outlet.sqrMagnitude != 1 || outlet == face)))
                throw new ArgumentException("Use adjacent pipe faces and distinct pump ends.");

            if (!bindings.TryGetValue((owner, face), out Connection c) ||
                c.Port != port || c.Pump != pump || c.Outlet != outlet)
            {
                // Keep the old binding intact until its solver removes its listeners.
                if (c != null) Disconnect(owner, face);
                c = new Connection
                {
                    Owner = owner, Face = face, Port = port, Pump = pump, Outlet = outlet,
                    Active = persistent
                };
                bindings.Add((owner, face), c);
                connections.Add(c);
                topology.Invalidate(owner.Position + face);
                if (pump != null) topology.Invalidate(owner.Position + outlet);
            }
            
            c.Persistent = persistent;
            if (!persistent || !c.Active) requests.Add(c);
        }
        
        internal void Disconnect(TileEntity owner, Vector3Int face)
        {
            if (!bindings.TryGetValue((owner, face), out Connection c)) return;
            topology.Invalidate(owner.Position + face);
            if (c.Pump != null) topology.Invalidate(owner.Position + c.Outlet);
            bindings.Remove((owner, face));
            connections.Remove(c);
            requests.Remove(c);
        }

        internal void Disconnect(TileEntity owner)
        {
            if (bindings.Count == 0) return;
            foreach (var direction in PipeTile.Directions) Disconnect(owner, direction.Offset);
        }

        // One ticket per connected group. Moving a ticket forward preserves the
        // time it has waited. Sleeping groups never accrue simulation time.
        private void Wake(FlowSolver group)
        {
            if (group.Ticket.List == null) group.LastTime = time;
            // A repeated signal must not push an older waiting ticket back.
            else if (group.LastTime < active.First.Value.LastTime) RemoveTicket(group);
            else return;
            active.AddFirst(group.Ticket);
        }
        
        private void RemoveTicket(FlowSolver group)
        {
            if (regular == group.Ticket) regular = regular.Next;
            active.Remove(group.Ticket);
        }

        private void Advance(FlowSolver group)
        {
            RemoveTicket(group);
            double elapsed = time - group.LastTime;
            group.LastTime = time;
            bool running = group.Step(elapsed);
            if (running && group.Ticket.List == null) active.AddLast(group.Ticket);
            if (group.Overpressure) overpressure.Add(group);
            else overpressure.Remove(group);
            previous.Add(group);
        }
        
        // Called after OnInstantTick. Ordinary frames touch only scheduled work,
        // one-tick requests, last frame's meters and any overpressured groups.
        internal void Tick(float seconds)
        {
            foreach (FlowSolver group in previous) group.ClearTransfers();
            previous.Clear();
            if (topology.Dirty) Rebuild();
            if (seconds <= 0) return;

            // A temporary port is allowed exactly this tick, even under load.
            // Finish any older elapsed time with the port still closed.
            foreach (Connection c in requests)
            {
                FlowSolver group = c.Group;
                if (group != null)
                {
                    if (group.Ticket.List != null && group.LastTime < time) Advance(group);
                    Wake(group);
                }
                c.Active = true;
            }
            
            time += seconds;
            int budget = CalculationsPerTick;
            foreach (Connection c in requests)
            {
                if (c.Group == null || c.Group.LastTime >= time) continue;
                Advance(c.Group);
                budget--;
            }
            
            // Preserve a turn for normal work even if requests exhaust the
            // budget. Alternate with the saved cursor so repeated front inserts
            // can't starve a ticket that was already waiting.
            int count = Math.Min(active.Count, Math.Max(1, budget));
            for (int i = 0; i < count; i++)
            {
                // Once we encounter a ticket already served in this round,
                // include any new arrivals from the front in the next pass.
                if (regular == null || regular.Value.LastTime >= roundStarted)
                {
                    regular = active.First;
                    roundStarted = time;
                }
                var next = preferRegular && regular.Value.LastTime < time ? regular : active.First;
                if (next.Value.LastTime >= time) break;
                Advance(next.Value);
                preferRegular = !preferRegular;
            }

            foreach (Connection c in requests)
            {
                if (c.Persistent) continue;
                c.Active = false;
                // Recheck the remaining network once without this pressure source.
                if (c.Group != null && c.Group.Ticket.List == null) Wake(c.Group);
            }
            
            requests.Clear();

            damageTime += seconds;
            if (damageTime < 1) return;
            int damage = (int)damageTime;
            damageTime -= damage;
            foreach (FlowSolver group in overpressure)
            foreach (FluidNetwork network in group.Networks)
            foreach (PipeTile pipe in network.Pipes)
                if (!pipe.IsRemoved && pipe.Pressure > pipe.MaxPressure)
                    pipe.World.DamageBlockAtWorldPos(pipe.Position, damage, out _);
        }
        
        private void Retire(FlowSolver group)
        {
            if (group.Ticket.List != null) RemoveTicket(group);
            overpressure.Remove(group);
            group.Dispose();
        }
        
        private void Rebuild()
        {
            foreach (FluidNetwork old in topology.Invalidated)
                if (old.Group != null) Retire(old.Group);
            topology.Rebuild(connections);

            // Distinct pipe networks can still compete for the same storage or
            // communicate through a pump. Solve each such component together.
            var parent = new Dictionary<FluidNetwork, FluidNetwork>();
            var tanks = new Dictionary<FluidStorage, FluidNetwork>();

            FluidNetwork Root(FluidNetwork n)
            {
                while (parent.TryGetValue(n, out FluidNetwork next))
                {
                    // Compress long chains of tanks and pumps as we walk them.
                    if (parent.TryGetValue(next, out FluidNetwork grandparent))
                        parent[n] = next = grandparent;
                    n = next;
                }

                return n;
            }
            
            foreach (Connection c in connections)
            {
                if (c.In == null) continue;
                var inlet = c.In.Pipe.Network;
                FluidNetwork other;
                if (c.Port != null)
                {
                    if (!tanks.TryGetValue(c.Port.Storage, out other))
                    {
                        tanks.Add(c.Port.Storage, inlet);
                        continue;
                    }
                } else if (c.Out != null) other = c.Out.Pipe.Network;
                else continue;
                
                var a = Root(inlet);
                var b = Root(other);
                if (a != b) parent[a] = b;
            }
            
            // Reuse unrelated groups, including their sleep state and tickets.
            var changed = new Dictionary<FluidNetwork, (List<FluidNetwork> Networks, List<Connection> Taps)>();
            foreach (FluidNetwork n in Networks)
            {
                if (n.Group != null) continue;
                var root = Root(n);
                if (!changed.ContainsKey(root))
                    changed.Add(root, (new List<FluidNetwork>(), new List<Connection>()));
            }
            foreach (FluidNetwork n in Networks)
            {
                if (!changed.TryGetValue(Root(n), out var component)) continue;
                if (n.Group != null) Retire(n.Group);
                component.Networks.Add(n);
            }

            foreach (Connection c in connections)
            {
                if (c.In == null || (c.Pump != null && c.Out == null)) continue;
                if (changed.TryGetValue(Root(c.In.Pipe.Network), out var component))
                    component.Taps.Add(c);
            }
            
            foreach (var component in changed.Values)
                Wake(new FlowSolver(component.Networks, component.Taps, Wake));
        }

    }
}
