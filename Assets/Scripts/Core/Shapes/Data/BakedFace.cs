using UnityEngine;

namespace Core.Shapes.Data
{
    public sealed class BakedFace
    {
        internal readonly BakedVertex[] Vertices;
        internal readonly byte[] Indices;
        public readonly uint PackedNormal;
        public readonly Vector3Int TextureDirection, LightDirection, BoundaryDirection;
        internal readonly Vector3 Min, Max;

        internal BakedFace(BakedVertex[] vertices, byte[] indices, Vector3 normal,
            Vector3Int texture, Vector3Int light, Vector3Int boundary)
        {
            Vertices = vertices;
            Indices = indices;
            PackedNormal = MeshUtilityCustom.ChunkVertex.PackNormal(normal);
            TextureDirection = texture;
            LightDirection = light;
            BoundaryDirection = boundary;
            Vector3 min = vertices[0].Units, max = min;
            for (int i = 1; i < vertices.Length; i++)
            {
                min = Vector3.Min(min, vertices[i].Units);
                max = Vector3.Max(max, vertices[i].Units);
            }
            Min = min;
            Max = max;
        }
    }
}
