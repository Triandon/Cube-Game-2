using System;
using Core.Shapes.Data;
using Vector3 = UnityEngine.Vector3;
using Vector3Int = UnityEngine.Vector3Int;

namespace Core.Shapes.Baking
{
    internal static class ShapeBaker
    {
        internal static readonly Vector3Int[] Directions =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up,
            Vector3Int.down, Vector3Int.forward, Vector3Int.back
        };

        // Triangles and quads use the same corner ordering as VoxelData.
        private static readonly byte[] Triangle = { 0, 1, 2 };
        private static readonly byte[] Quad = { 0, 1, 2, 2, 1, 3 };
        private static readonly byte[] ReversedQuad = { 0, 2, 1, 2, 3, 1 };

        // Subtract packed coordinates as signed integers before constructing the Unity vector.
        private static Vector3 Edge(in BakedVertex from, in BakedVertex to) =>
            new Vector3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);

        internal static BakedFace Face(BakedVertex[] vertices, Vector3Int direction,
            bool boundary, bool axisAligned = false)
        {
            Vector3 normal = Vector3.Cross(Edge(vertices[0], vertices[1]), Edge(vertices[0], vertices[2]));
            if (normal.sqrMagnitude == 0)
                throw new ArgumentException("Degenerate face after coordinate packing.");

            byte[] indices = vertices.Length == 3 ? Triangle : Quad;
            if (axisAligned)
            {
                if (Vector3.Dot(normal, direction) < 0) indices = ReversedQuad;
                normal = direction;
            }
            else normal = normal.normalized;

            return new BakedFace(vertices, indices, normal, direction, direction,
                boundary ? direction : Vector3Int.zero);
        }

        internal static Vector3 Rotate(Vector3 p, int turns)
        {
            switch (turns)
            {
                case 1: return new Vector3(p.z, p.y, 1 - p.x);
                case 2: return new Vector3(1 - p.x, p.y, 1 - p.z);
                case 3: return new Vector3(1 - p.z, p.y, p.x);
                default: return p;
            }
        }

        internal static Vector3Int Rotate(Vector3Int dir, int turns)
        {
            for (int i = 0; i < turns; i++) dir = new Vector3Int(dir.z, dir.y, -dir.x);
            return dir;
        }
    }
}