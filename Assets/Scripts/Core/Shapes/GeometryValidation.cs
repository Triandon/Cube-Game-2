#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using Core.Block;
using Core.Shapes.Cache;
using Core.Shapes.Data;
using UnityEngine;
using Vertex = MeshUtilityCustom.ChunkVertex;

namespace Core.Shapes
{
    // Also callable via -executeMethod Core.Shapes.GeometryValidation.Run in batch mode.
    public static class GeometryValidation
    {
        private static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException(message);
        }

        [UnityEditor.MenuItem("Tools/Geometry/Validate Baking")]
        public static void Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Run validation outside Play Mode.");
            Validate();
            Debug.Log("Geometry baking validation passed.");
        }

        internal static void Validate()
        {
            var registry = new ShapeRegistry(new GeometryOptions { enableGreedyTemplates = false });
            Check(MeshUtilityCustom.ChunkVertexStride == 16, "Vertex layout changed");
            Check(Vertex.PackUv(32, .125f) == (32000u | 125u << 16), "UV precision");
            Check(registry.Greedy.Count == 0, "Disabled greedy registry must be empty");
            Check(registry.Templates.Count > 100, "Incomplete startup library");
            foreach (var template in registry.Templates)
            {
                var generated = ShapeGenerator.Generate(template.Key);
                for (int i = 0; i < template.Faces.Length; i++)
                {
                    var face = template.Faces[i];
                    Check(face.PackedNormal != 0 && face.PackedNormal == generated.Faces[i].PackedNormal,
                        "Invalid packed normal");
                    for (int tri = 0; tri < face.Indices.Length; tri += 3)
                    {
                        Vector3 a = face.Vertices[face.Indices[tri]].Units;
                        Vector3 b = face.Vertices[face.Indices[tri + 1]].Units;
                        Vector3 c = face.Vertices[face.Indices[tri + 2]].Units;
                        Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                        Check(Vertex.PackNormal(n) == face.PackedNormal, $"Winding mismatch in {template.Key}");
                    }
                }
            }
            Check(registry.Duplicates > 0, "Expected shared templates for matching pole and trunk geometry");
            CheckCaching(registry);
            CheckMesh(registry);
        }

        private static void CheckCaching(ShapeRegistry registry)
        {
            var block = new Block.Block(254, "Test", null, 3, 4, 5);
            block.SetShape(ShapeDataBase.Slab);
            var slab = registry.Resolve(block, null, null);
            Check(slab.StaticIndex >= 0 && slab.Key.Height == 500, "Slab preset");
            block.SetShape(ShapeDataBase.Scaffolding);
            var state = new BlockStateContainer().With(BlockStateKeys.HeightState, "0.5");
            Check(registry.Resolve(block, state, null) == slab, "Shared geometry lookup");
            block.isStrechy = true;
            Check(registry.Resolve(block, state, null) != slab, "UV variants must be distinct");

            registry = new ShapeRegistry(new GeometryOptions { enableStaticBaking = false });
            state.SetState(BlockStateKeys.HeightState, "0.353");
            for (int i = 1; i < 100; i++) registry.Resolve(block, state, null);
            Check(registry.Adaptive.Count == 0, "Premature cache admission");
            var promoted = registry.Resolve(block, state, null);
            Check(registry.Adaptive.Count == 1 && registry.Resolve(block, state, null) == promoted,
                "Threshold must publish the generated shape");
            var cache = new AdaptiveShapeCache(new GeometryOptions { maximumAdaptiveMiB = 1, adaptiveCacheThreshold = 1 });
            var hot = new GeometryKey(GeometryType.Cuboid, height: 1);
            Parallel.For(0, 500, _ => cache.Resolve(hot, out bool hit));
            Check(cache.Count == 1, "Concurrent duplicate admission");
            for (int h = 2; h < 1000; h++) cache.Resolve(new GeometryKey(GeometryType.Cuboid, height: h), out _);
            int count = cache.Count;
            Check(cache.Bytes <= cache.Budget && cache.Bytes >= cache.Budget * .8, "Memory cap");
            cache.Maintain();
            cache.Resolve(hot, out bool retained);
            Check(cache.Count == count - 10 && retained, "Eviction should keep the frequently reused model");
        }

        private static void CheckMesh(ShapeRegistry registry)
        {
            const byte id = 254;
            var blocks = BlockRegistry.ThreadBlockInfo;
            var previous = blocks[id];
            try
            {
                var block = new Block.Block(id, "Geometry test", null, 1, 2, 3);
                blocks[id] = block;
                var position = new Vector3Int(31, 31, 31);
                byte Sample(int x, int y, int z) => x == 31 && y == 31 && z == 31 ? id : (byte)0;
                var cube = ChunkMeshGeneratorThreaded.GenerateMeshData(Sample, null, 1, default, registry: registry);
                Check(cube.VertexCount == 24 && cube.triangles.Count == 36 && cube.Bounds.max == Vector3.one * 32,
                    "Packed offset or cube bounds");
                var upload = MeshUtilityCustom.BuildUploadData(cube);
                upload.cracks.SetStage(ArrayIndexing.ToIndex(31, 31, 31), 3);
                Check(upload.vertices.All(v => v.CrackStage == 3), "Cube crack ranges");
                block.SetShape(ShapeDataBase.Ramp);
                var ramp = ChunkMeshGeneratorThreaded.GenerateMeshData(Sample, null, 1, default,
                    new[] { position }, registry: registry);
                Check(ramp.VertexCount == 18 && ramp.triangles.Count == 24, "Full-detail ramp");
                var baked = new ShapeRegistry(new GeometryOptions());
                baked.Greedy.Register(1, 1);
                for (int scale = 2; scale <= 16; scale *= 2)
                {
                    MeshData Mesh(ShapeRegistry library) => ChunkMeshGeneratorThreaded.GenerateMeshData(
                        Sample, null, scale, default, registry: library);
                    var a = Mesh(registry);
                    var b = Mesh(baked);
                    Check(a.VertexCount == 24 && a.CopyVertices().SequenceEqual(b.CopyVertices()) &&
                          a.triangles.SequenceEqual(b.triangles), $"Greedy fallback at scale {scale}");
                }
                Check(registry.GenerateReport().Contains("Greedy 1x1"), "Missing greedy diagnostics");
            }
            finally { blocks[id] = previous; }
        }
    }
}
#endif