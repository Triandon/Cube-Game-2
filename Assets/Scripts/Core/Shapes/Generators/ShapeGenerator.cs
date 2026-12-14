using System;
using Core.Shapes.Baking;
using Core.Shapes.Data;
using Core.Shapes.Generators;
using UnityEngine;

namespace Core.Shapes
{
    // One generator for startup, dynamic requests and adaptive admission.
    internal static class ShapeGenerator
    {
        internal static BakedShape Generate(GeometryKey key, int staticIndex = -1)
        {
            if (key.Width == 0 || key.Height == 0 || key.Depth == 0 ||
                key.Width > 1000 || key.Height > 1000 || key.Depth > 1000)
                throw new ArgumentOutOfRangeException(nameof(key));
            var faces = key.Type == GeometryType.Cuboid
                ? CuboidGenerator.Generate(key) : GeneratePolyhedron(key);
            if (faces == null || faces.Length == 0)
                throw new ArgumentException("Empty shape.");
            return new BakedShape(key, faces, staticIndex);
        }

        // Corner IDs are binary (x + 2*z + 4*y), 8 is the pyramid apex.
        // Keep each face's original UV order. Only boundary faces participate in neighbor culling.
        private static BakedFace[] GeneratePolyhedron(GeometryKey key)
        {
            int turns = key.Facing <= ShapeFacing.West ? (int)key.Facing : 0;
            BakedFace Face(Vector3Int dir, bool cull, int a, int b, int c, int d = -1)
            {
                var vertices = new BakedVertex[d < 0 ? 3 : 4];
                for (int i = 0; i < vertices.Length; i++)
                {
                    int id = i == 0 ? a : i == 1 ? b : i == 2 ? c : d;
                    var p = id == 8 ? new Vector3(.5f, 1, .5f) :
                        new Vector3(id & 1, id >> 2, (id >> 1) & 1);
                    vertices[i] = new BakedVertex(ShapeBaker.Rotate(p, turns),
                        MeshUtilityCustom.ChunkVertex.PackUv(i & 1, i >> 1));
                }
                return ShapeBaker.Face(vertices, ShapeBaker.Rotate(dir, turns), cull);
            }

            var bottom = Face(Vector3Int.down, true, 0, 1, 2, 3);
            switch (key.Type)
            {
                case GeometryType.Ramp:
                    return new[] { bottom,
                        Face(Vector3Int.forward, true, 2, 3, 6, 7),
                        Face(Vector3Int.left, true, 0, 2, 6),
                        Face(Vector3Int.right, true, 1, 7, 3),
                        Face(Vector3Int.up, false, 0, 6, 1, 7) };
                case GeometryType.CornerRamp:
                    return new[] { bottom,
                        Face(Vector3Int.left, false, 0, 2, 7),
                        Face(Vector3Int.up, false, 0, 7, 1),
                        Face(Vector3Int.right, false, 1, 7, 3),
                        Face(Vector3Int.forward, false, 2, 3, 7) };
                case GeometryType.InvertedCornerRamp:
                    return new[] { bottom,
                        Face(Vector3Int.up, false, 5, 6, 7),
                        Face(Vector3Int.right, false, 1, 5, 3, 7),
                        Face(Vector3Int.forward, false, 2, 3, 6, 7),
                        Face(Vector3Int.back, false, 0, 5, 1),
                        Face(Vector3Int.left, false, 0, 2, 6),
                        Face(Vector3Int.up, false, 0, 6, 5) };
                case GeometryType.Pyramid:
                    return new[] { bottom,
                        Face(Vector3Int.back, false, 0, 8, 1),
                        Face(Vector3Int.right, false, 1, 8, 3),
                        Face(Vector3Int.forward, false, 3, 8, 2),
                        Face(Vector3Int.left, false, 2, 8, 0) };
                default: throw new ArgumentException("Unknown geometry generator.");
            }
        }
    }
}