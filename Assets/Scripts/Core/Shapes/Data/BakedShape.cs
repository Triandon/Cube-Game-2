using System.Collections.Generic;
using UnityEngine;

namespace Core.Shapes.Data
{
    // Published only after all faces have been generated. Never mutate a shared template.
    public sealed class BakedShape
    {
        public readonly GeometryKey Key;
        public readonly Bounds Bounds;
        public readonly int EstimatedBytes;
        internal readonly BakedFace[] Faces;

        internal readonly int StaticIndex;

        // Different presets and settings can bake to identical complete output. Sharing
        // also requires identical UVs, normals, winding, culling and lighting semantics.
        internal sealed class ContentComparer : IEqualityComparer<BakedShape>
        {
            public int GetHashCode(BakedShape shape)
            {
                unchecked
                {
                    int hash = shape.Faces.Length;
                    foreach (var face in shape.Faces)
                    {
                        hash = hash * 31 + (int)face.PackedNormal;
                        foreach (var v in face.Vertices)
                            hash = hash * 31 + (int)(v.XY ^ v.PackedUV) + v.Z;
                    }
                    return hash;
                }
            }

            public bool Equals(BakedShape left, BakedShape right)
            {
                if (left.Faces.Length != right.Faces.Length) return false;
                for (int i = 0; i < left.Faces.Length; i++)
                {
                    var a = left.Faces[i];
                    var b = right.Faces[i];
                    if (a.PackedNormal != b.PackedNormal || a.TextureDirection != b.TextureDirection ||
                        a.LightDirection != b.LightDirection || a.BoundaryDirection != b.BoundaryDirection ||
                        a.Vertices.Length != b.Vertices.Length || a.Indices.Length != b.Indices.Length) return false;
                    for (int j = 0; j < a.Vertices.Length; j++)
                    {
                        var p = a.Vertices[j];
                        var q = b.Vertices[j];
                        if (p.XY != q.XY || p.Z != q.Z || p.PackedUV != q.PackedUV) return false;
                    }
                    for (int j = 0; j < a.Indices.Length; j++)
                        if (a.Indices[j] != b.Indices[j]) return false;
                }
                return true;
            }
        }

        internal BakedShape(GeometryKey key, BakedFace[] faces, int staticIndex)
        {
            StaticIndex = staticIndex;
            Key = key;
            Faces = faces;
            Vector3 min = faces[0].Min, max = faces[0].Max;
            // Conservative 64-bit managed object, array and alignment allowances.
            int bytes = 160 + faces.Length * 8;
            foreach (var face in faces)
            {
                min = Vector3.Min(min, face.Min);
                max = Vector3.Max(max, face.Max);
                bytes += 176 + 16 * face.Vertices.Length;
            }
            EstimatedBytes = bytes;
            Bounds bounds = new Bounds();
            bounds.SetMinMax(min / MeshUtilityCustom.ChunkVertex.CoordinateScale,
                max / MeshUtilityCustom.ChunkVertex.CoordinateScale);
            Bounds = bounds;
        }
    }
}
