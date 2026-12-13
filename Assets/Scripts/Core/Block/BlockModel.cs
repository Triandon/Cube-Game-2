using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core.Block
{
    // Baked once on the main thread. Chunk workers only read the resulting geometry.
    // Baked like a potato
    public sealed class BlockModel
    {
        private const int MissingTextureIndex = 255;
        public sealed class Face
        {
            public readonly Vector3Int normal;
            public readonly ushort tile;
            public readonly bool onBoundary;
            public readonly Vector3[] positions = new Vector3[4];
            public readonly Vector2[] uvs = new Vector2[4];
            public readonly uint[] packedUvs = new uint[4];
            public readonly uint packedNormal;

            internal Face(Face source, Rotation rotation, bool uvLock)
            {
                normal = Vector3Int.RoundToInt(rotation.Apply(source.normal, 0));
                packedNormal = MeshUtilityCustom.ChunkVertex.PackNormal(normal);
                tile = source.tile;
                // A quarter turn about the block center maps boundary planes to boundary planes.
                onBoundary = source.onBoundary;
                var from = VoxelData.GetFaceVertices(source.normal);
                var to = VoxelData.GetFaceVertices(normal);
                var fromUv = source.normal.y == 0 ? SideCorners : CapCorners;
                var toUv = normal.y == 0 ? SideCorners : CapCorners;
                for (int i = 0; i < 4; i++)
                {
                    positions[i] = rotation.Apply(source.positions[i], 1);
                    int uvIndex = i;
                    if (uvLock)
                    {
                        // Keep the authored UV rectangle and face rotation in the destination
                        // face's standard orientation, including transitions between caps and sides.
                        int dest = Array.IndexOf(to, rotation.Apply(from[i], 1));
                        uvIndex = Array.IndexOf(fromUv, toUv[dest]);
                    }
                    uvs[i] = source.uvs[uvIndex];
                    packedUvs[i] = source.packedUvs[uvIndex];
                }
            }
            
            internal Face(Vector3 min, Vector3 max, Vector3Int normal, int tile, float[] uv, int rotation)
            {
                this.normal = normal;
                this.tile = (ushort)tile;
                packedNormal = MeshUtilityCustom.ChunkVertex.PackNormal(normal);
                Vector3[] corners = VoxelData.GetFaceVertices(normal);
                for (int i = 0; i < 4; i++)
                {
                    positions[i] = min + Vector3.Scale(corners[i], max - min);
                    // Corners run clockwise from top left in the exported texture rectangle.
                    int corner = normal.y == 0 ? SideCorners[i] : CapCorners[i];
                    corner = (corner + 4 - rotation / 90) % 4;
                    float u = (corner == 1 || corner == 2 ? uv[2] : uv[0]) / 16f;
                    float v = 1f - (corner >= 2 ? uv[3] : uv[1]) / 16f;
                    uvs[i] = new Vector2(u, v);
                    packedUvs[i] = MeshUtilityCustom.ChunkVertex.PackUv(u, v);
                }
                float plane = Vector3.Dot(positions[0], normal);
                onBoundary = plane == (normal.x + normal.y + normal.z > 0 ? 1f : 0f);
            }
        }

        private static readonly int[] SideCorners = { 3, 2, 0, 1 };
        private static readonly int[] CapCorners = { 0, 3, 1, 2 };

        public readonly Face[] faces;
        private readonly Bounds[] boxes;

        private BlockModel(List<Face> faces, List<Bounds> boxes)
        {
            this.faces = faces.ToArray();
            this.boxes = boxes.ToArray();
        }
        
        internal readonly struct Rotation
        {
            private readonly int x, y, z;

            public Rotation(int x, int y, int z)
            {
                this.x = x;
                this.y = y;
                this.z = z;
            }

            // Exact quarter turns, X then Y then Z. Use extent 1 for points and 0 for normals.
            public Vector3 Apply(Vector3 v, float extent)
            {
                for (int i = 0; i < x; i += 90) v = new Vector3(v.x, extent - v.z, v.y);
                for (int i = 0; i < y; i += 90) v = new Vector3(v.z, v.y, extent - v.x);
                for (int i = 0; i < z; i += 90) v = new Vector3(extent - v.y, v.x, v.z);
                return v;
            }
        }

        internal BlockModel Rotate(int x, int y, int z, bool uvLock)
        {
            if (x == 0 && y == 0 && z == 0)
                return this;

            var rotation = new Rotation(x, y, z);
            var rotatedFaces = new List<Face>(faces.Length);
            foreach (var face in faces)
                rotatedFaces.Add(new Face(face, rotation, uvLock));

            var rotatedBoxes = new List<Bounds>(boxes.Length);
            foreach (var box in boxes)
            {
                Vector3 a = rotation.Apply(box.min, 1);
                Vector3 b = rotation.Apply(box.max, 1);
                var bounds = new Bounds();
                bounds.SetMinMax(Vector3.Min(a, b), Vector3.Max(a, b));
                rotatedBoxes.Add(bounds);
            }
            return new BlockModel(rotatedFaces, rotatedBoxes);
        }

        // JsonUtility maps these fields directly onto Blockbench's Java block-model export.
#pragma warning disable CS0649
        [Serializable] private class Document { public Element[] elements; }
        [Serializable] private class Element
        {
            public float[] from, to;
            public ElementRotation rotation;
            public FaceMap faces;
        }
        [Serializable] private class ElementRotation { public float angle; }
        [Serializable] private class FaceMap { public FaceData north, south, east, west, up, down; }
        [Serializable] private class FaceData { public string texture; public float[] uv; public int rotation; }
#pragma warning restore CS0649

        public static BlockModel Parse(string json, IReadOnlyDictionary<string, int> tiles)
        {
            var document = JsonUtility.FromJson<Document>(json);
            if (document?.elements == null || document.elements.Length == 0)
                throw new FormatException("Expected a block model with cuboid elements.");

            var faces = new List<Face>();
            var boxes = new List<Bounds>();
            foreach (var element in document.elements)
            {
                if (element?.from?.Length != 3 || element.to?.Length != 3 || element.faces == null)
                    throw new FormatException("Each element needs from, to and faces.");
                if (element.rotation != null && element.rotation.angle != 0f)
                    throw new FormatException("Rotated elements are unsupported. Export axis-aligned cuboids.");

                Vector3 min = new Vector3(element.from[0], element.from[1], element.from[2]) / 16f;
                Vector3 max = new Vector3(element.to[0], element.to[1], element.to[2]) / 16f;
                for (int axis = 0; axis < 3; axis++)
                    if (!(min[axis] >= 0f && min[axis] < max[axis] && max[axis] <= 1f))
                        throw new FormatException("Cuboids must have volume and fit within the 16-unit block.");

                int firstFace = faces.Count;
                Add(element.faces.north, Vector3Int.back);
                Add(element.faces.south, Vector3Int.forward);
                Add(element.faces.west, Vector3Int.left);
                Add(element.faces.east, Vector3Int.right);
                Add(element.faces.up, Vector3Int.up);
                Add(element.faces.down, Vector3Int.down);
                if (faces.Count == firstFace)
                    throw new FormatException("A cuboid has no textured faces.");
                boxes.Add(new Bounds((min + max) * 0.5f, max - min));

                void Add(FaceData data, Vector3Int normal)
                {
                    if (string.IsNullOrEmpty(data?.texture))
                        return;
                    if (!data.texture.StartsWith("#") || !tiles.TryGetValue(data.texture.Substring(1), out int tile))
                        tile = MissingTextureIndex;
                    float[] uv = data.uv;
                    if (uv == null || uv.Length == 0)
                        uv = DefaultUv(element.from, element.to, normal);
                    if (uv.Length != 4 || Array.Exists(uv, n => !(n >= 0f && n <= 16f)))
                        throw new FormatException("Face UV rectangles must have four coordinates in [0, 16].");
                    if (data.rotation < 0 || data.rotation > 270 || data.rotation % 90 != 0)
                        throw new FormatException("Face UV rotation must be 0, 90, 180 or 270 degrees.");
                    faces.Add(new Face(min, max, normal, tile, uv, data.rotation));
                }
            }
            return new BlockModel(faces, boxes);
        }

        private static float[] DefaultUv(float[] a, float[] b, Vector3Int normal)
        {
            if (normal == Vector3Int.up) return new[] { a[0], a[2], b[0], b[2] };
            if (normal == Vector3Int.down) return new[] { a[0], 16 - b[2], b[0], 16 - a[2] };
            if (normal == Vector3Int.back) return new[] { 16 - b[0], 16 - b[1], 16 - a[0], 16 - a[1] };
            if (normal == Vector3Int.forward) return new[] { a[0], 16 - b[1], b[0], 16 - a[1] };
            if (normal == Vector3Int.left) return new[] { a[2], 16 - b[1], b[2], 16 - a[1] };
            return new[] { 16 - b[2], 16 - b[1], 16 - a[2], 16 - a[1] };
        }

        public bool Contains(Vector3 localPoint)
        {
            foreach (var box in boxes)
                if (box.Contains(localPoint))
                    return true;
            return false;
        }

        public bool Raycast(Ray localRay, float maxDistance, ref Vector3Int normal)
        {
            bool hit = false;
            foreach (var box in boxes)
            {
                if (box.Contains(localRay.origin))
                    return true;
                if (!box.IntersectRay(localRay, out float distance) || distance > maxDistance || distance < 0f)
                    continue;

                maxDistance = distance;
                hit = true;
                Vector3 delta = localRay.GetPoint(distance) - box.center;
                Vector3 edge = box.extents;
                // On an entry edge choose a face that the ray is travelling into.
                float best = float.PositiveInfinity;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (delta[axis] * localRay.direction[axis] >= 0f)
                        continue;
                    float error = Mathf.Abs(edge[axis] - Mathf.Abs(delta[axis]));
                    if (error >= best) continue;
                    best = error;
                    normal = Vector3Int.zero;
                    normal[axis] = delta[axis] > 0 ? 1 : -1;
                }
            }
            return hit;
        }
    }
}
