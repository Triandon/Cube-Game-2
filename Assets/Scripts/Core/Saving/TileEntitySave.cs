using System;
using System.Collections.Generic;
using System.IO;
using Core.NetworkManagment.Fluids;
using Core.TileEntities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Core
{
    // One per chunk with persistent tiles. JSON exists only during load and save.
    internal sealed class TileEntitySave
    {
        private const int Version = 1;
        private Dictionary<int, (string Type, CompoundTag Tag, bool Dirty)> pending;
        private bool preserveOriginal;
        internal bool Dirty { get; private set; }
        internal void MarkDirty() => Dirty = true;

        internal static string PathFor(string chunkPath) =>
            Path.Combine(Path.GetDirectoryName(chunkPath) ?? "", "tileEntities",
                Path.ChangeExtension(Path.GetFileName(chunkPath), ".entities"));

        // Disk loads can run on the chunk worker. Only parse data here. Restoring
        // live instances and running their callbacks belongs to the main thread.
        internal static TileEntitySave Read(string chunkPath)
        {
            string path = PathFor(chunkPath);
            if (!File.Exists(path)) return null;

            var save = new TileEntitySave();
            try
            {
                using var file = File.OpenText(path);
                using var reader = new JsonTextReader(file) { DateParseHandling = DateParseHandling.None };
                var root = new CompoundTag(JObject.Load(reader));
                if (root.GetInt("version") != Version || !(root.Data["entities"] is JArray entries) ||
                    entries.Count > ArrayIndexing.Volume || reader.Read())
                    throw new InvalidDataException("Invalid or unsupported tile entity file.");

                save.pending = new Dictionary<int, (string, CompoundTag, bool)>(entries.Count);
                foreach (var entry in entries)
                {
                    if (!(entry is JObject obj)) throw new InvalidDataException("Invalid tile entry.");
                    var record = new CompoundTag(obj);
                    int index = record.GetInt("index", -1);
                    string type = record.GetString("type");
                    if ((uint)index >= ArrayIndexing.Volume || string.IsNullOrEmpty(type) ||
                        !(obj["data"] is JObject data) || save.pending.ContainsKey(index))
                        throw new InvalidDataException($"Invalid or duplicate tile at index {index}.");
                    save.pending.Add(index, (type, new CompoundTag(data), false));
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidDataException || ex is IOException)
            {
                save.pending = null;
                save.preserveOriginal = true;
                Debug.LogWarning($"Could not load {path}. {ex.Message}");
            }

            return save;
        }

        // Only the earlier version 3 binary format stored water in the terrain file.
        internal static TileEntitySave ReadLegacy(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > ArrayIndexing.Volume)
                throw new InvalidDataException("Invalid legacy pipe count.");
            if (count == 0) return null;

            var save = new TileEntitySave { Dirty = true, pending = new() };
            for (int i = 0; i < count; i++)
            {
                int index = reader.ReadInt32();
                int amount = reader.ReadInt32();
                if ((uint)index >= ArrayIndexing.Volume || amount <= 0 || amount > FluidPhysics.PipeLitres)
                    throw new InvalidDataException("Invalid legacy pipe water entry.");
                var tag = new CompoundTag();
                tag.PutInt("amount", amount);
                tag.PutInt("fluid", (int)FluidType.Water);
                save.pending[index] = ("pipe", tag, false);
            }

            return save;
        }

        internal void Restore(Vector3Int local, TileEntity tile)
        {
            int index = ArrayIndexing.ToIndex(local.x, local.y, local.z);
            if (pending == null || !pending.TryGetValue(index, out var record)) return;
            pending.Remove(index);
            if (pending.Count == 0) pending = null;
            if (record.Type != TileEntityRegistry.GetId(tile.BlockId))
            {
                Dirty = true;
                return;
            }

            try
            {
                tile.Load(record.Tag);
                tile.MarkSaved(true);
                // Recreating a live tile does not commit its unsaved changes.
                if (record.Dirty) tile.MarkDirty();
            }
            catch (InvalidDataException ex)
            {
                preserveOriginal = true;
                Debug.LogWarning($"Could not load {record.Type} at {tile.Position}. {ex.Message}");
            }
        }

        // Never let a stale record be applied to a newly placed block.
        internal void FinishRestore()
        {
            if (pending?.Count > 0) Dirty = true;
            pending = null;
        }

        // Also used when the chunk manager recreates tiles in a live chunk.
        internal void Capture(Chunk chunk)
        {
            foreach (var entry in chunk.TileEntities)
            {
                TileEntity tile = entry.Value;
                // A shared pipe segment marks only one tile dirty per affected chunk.
                // Capture every pipe's local share before the network is disconnected.
                if (!tile.IsDirty() && !tile.HasSavedData && !(tile is PipeTile pipe && pipe.FluidAmount > 0))
                    continue;
                var local = entry.Key;
                int index = ArrayIndexing.ToIndex(local.x, local.y, local.z);
                var tag = new CompoundTag();
                tile.Save(tag);
                if (!tag.Data.HasValues) continue;
                string type = TileEntityRegistry.GetId(tile.BlockId) ??
                              throw new InvalidOperationException($"Unregistered tile at {tile.Position}.");
                pending ??= new Dictionary<int, (string, CompoundTag, bool)>();
                pending[index] = (type, tag, tile.IsDirty());
            }
        }

        internal void Flush(string chunkPath, Chunk chunk)
        {
            if (!Dirty) return;
            string path = PathFor(chunkPath);
            try
            {
                Capture(chunk);
                if (preserveOriginal && File.Exists(path))
                    File.Copy(path, path + "." + Guid.NewGuid().ToString("N") + ".bak");

                if (pending != null && pending.Count > 0)
                    Write(path);
                else if (File.Exists(path))
                    File.Delete(path);

                foreach (var entry in chunk.TileEntities)
                {
                    Vector3Int local = entry.Key;
                    int index = ArrayIndexing.ToIndex(local.x, local.y, local.z);
                    entry.Value.MarkSaved(pending != null && pending.ContainsKey(index));
                }

                Dirty = false;
                preserveOriginal = false;
            }
            finally
            {
                // On failure live tiles stay dirty and the next save takes a fresh snapshot.
                pending = null;
            }
        }

        private void Write(string path)
        {
            var entries = new JArray();
            foreach (var entry in pending)
            {
                entries.Add(new JObject
                {
                    ["index"] = entry.Key,
                    ["type"] = entry.Value.Type,
                    ["data"] = entry.Value.Tag.Data
                });
            }

            var root = new JObject { ["version"] = Version, ["entities"] = entries };
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            using (var file = File.CreateText(temp))
            using (var writer = new JsonTextWriter(file) { Formatting = Formatting.Indented })
                root.WriteTo(writer);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}