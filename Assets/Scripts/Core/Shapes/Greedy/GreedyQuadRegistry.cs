using System;
using System.Collections.Generic;
using Core.Shapes.Baking;
using Core.Shapes.Data;
using UnityEngine;

namespace Core.Shapes
{
    // Sizes are measured in mask cells. Scale changes position extents, never UV repetition.
    internal sealed class GreedyQuadRegistry
    {
        private readonly Dictionary<int, BakedFace[]> templates = new Dictionary<int, BakedFace[]>();
        internal int Count => templates.Count * 6;
        internal IEnumerable<KeyValuePair<int, BakedFace[]>> Templates => templates;
        internal static int Index(int w, int h, int scale) => (scale << 16) | (w << 8) | h;

        internal void Register(int width, int height)
        {
            if (width < 1 || height < 1 || width > Chunk.CHUNK_SIZE / 2 || height > Chunk.CHUNK_SIZE / 2)
                throw new ArgumentOutOfRangeException(nameof(width));
            for (int scale = 2; scale <= 16 && Math.Max(width, height) * scale <= Chunk.CHUNK_SIZE; scale *= 2)
            {
                int id = Index(width, height, scale);
                if (!templates.ContainsKey(id)) templates.Add(id, BakeFaces(width, height, scale));
            }
        }

        internal BakedFace Find(int width, int height, int scale, int direction)
        {
            return templates.Count != 0 && templates.TryGetValue(Index(width, height, scale), out var faces)
                ? faces[direction] : null;
        }

        internal static BakedFace[] BakeFaces(int width, int height, int scale)
        {
            var faces = new BakedFace[6];
            for (int d = 0; d < faces.Length; d++)
            {
                var dir = ShapeBaker.Directions[d];
                var corners = VoxelData.GetFaceVertices(dir);
                var size = new Vector3(dir.x != 0 ? 1 : height,
                    dir.y != 0 ? 1 : dir.x != 0 ? height : width, dir.z != 0 ? 1 : width) * scale;
                var vertices = new BakedVertex[4];
                for (int i = 0; i < 4; i++)
                {
                    float u = (i & 1) * (dir.z != 0 ? height : width);
                    float v = (i >> 1) * (dir.z != 0 ? width : height);
                    vertices[i] = new BakedVertex(Vector3.Scale(corners[i], size),
                        MeshUtilityCustom.ChunkVertex.PackUv(u, v));
                }
                faces[d] = ShapeBaker.Face(vertices, dir, true, true);
            }
            return faces;
        }
    }
}