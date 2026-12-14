using Core.Shapes.Baking;
using Core.Shapes.Data;
using UnityEngine;
using Vertex = MeshUtilityCustom.ChunkVertex;

namespace Core.Shapes.Generators
{
    internal static class CuboidGenerator
    {
        internal static BakedFace[] Generate(GeometryKey key)
        {
            // Round the near edge once and preserve exact widths even for odd thousandths.
            int x = (Vertex.CoordinateScale - key.Width) / 2;
            int z = (Vertex.CoordinateScale - key.Depth) / 2;
            int endX = x + key.Width, endZ = z + key.Depth;
            int h = key.Height, unit = Vertex.CoordinateScale;
            Vector3 min = new Vector3(x, 0, z), max = new Vector3(endX, h, endZ);
            if (!key.Centered)
            {
                switch (key.Facing)
                {
                    case ShapeFacing.Down: min.y = unit - h; max.y = unit; break;
                    case ShapeFacing.East:
                    case ShapeFacing.West:
                        min = new Vector3(key.Facing == ShapeFacing.East ? unit - h : 0, x, z);
                        max = min + new Vector3(h, key.Width, key.Depth);
                        break;
                    case ShapeFacing.North:
                    case ShapeFacing.South:
                        min = new Vector3(x, z, key.Facing == ShapeFacing.North ? unit - h : 0);
                        max = min + new Vector3(key.Width, key.Depth, h);
                        break;
                }
            }
            min /= unit;
            max /= unit;
            var faces = new BakedFace[6];
            int turns = key.Facing == ShapeFacing.North ? 1 : key.Facing == ShapeFacing.West ? 2 :
                key.Facing == ShapeFacing.South ? 3 : 0;
            Vector3 a = ShapeBaker.Rotate(min, turns), b = ShapeBaker.Rotate(max, turns);
            Vector3 lo = Vector3.Min(a, b), hi = Vector3.Max(a, b);
            for (int d = 0; d < faces.Length; d++)
            {
                var dir = ShapeBaker.Directions[d];
                var localDir = ShapeBaker.Rotate(dir, turns);
                var corners = VoxelData.GetFaceVertices(dir);
                var vertices = new BakedVertex[4];
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = min + Vector3.Scale(corners[i], max - min);
                    uint uv = PackUV(ShapeBaker.Rotate(p, turns), localDir, lo, hi, key);
                    vertices[i] = new BakedVertex(p, uv);
                }
                Vector3 corner = dir.x + dir.y + dir.z > 0 ? max : min;
                bool boundary = Vector3.Dot(corner, dir) == (dir.x + dir.y + dir.z > 0 ? 1 : 0);
                faces[d] = ShapeBaker.Face(vertices, dir, boundary, true);
            }
            return faces;
        }

        // Match the existing east-reference UV orientation for vertical placements.
        private static uint PackUV(Vector3 p, Vector3Int dir, Vector3 lo, Vector3 hi, GeometryKey key)
        {
            float u, v, width, height;
            if (dir.x != 0)
            {
                width = hi.z - lo.z;
                height = hi.y - lo.y;
                u = dir.x > 0 ? hi.z - p.z : p.z - lo.z;
                v = p.y - lo.y;
            }
            else if (dir.y != 0)
            {
                width = hi.z - lo.z;
                height = hi.x - lo.x;
                u = dir.y > 0 ? p.z - lo.z : hi.z - p.z;
                v = hi.x - p.x;
            }
            else
            {
                width = hi.x - lo.x;
                height = hi.y - lo.y;
                u = hi.x - p.x;
                v = p.y - lo.y;
            }
            if (key.Facing == ShapeFacing.Down) v = height - v;
            return key.StretchUV ? Vertex.PackUv(u / width, v / height) : Vertex.PackUv(u, v);
        }
    }
}