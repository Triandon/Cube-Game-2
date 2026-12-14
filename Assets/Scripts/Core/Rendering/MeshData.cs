using System;
using System.Collections.Generic;
using Core;
using Core.Block;
using Core.Rendering;
using Core.Shapes;
using Core.Shapes.Baking;
using Core.Shapes.Data;
using UnityEngine;

//Todo In the lods, there CAN be a height bias for long distance chunks!

public class MeshData
{
    private readonly List<MeshUtilityCustom.ChunkVertex> vertices = new List<MeshUtilityCustom.ChunkVertex>();
    public readonly List<int> triangles = new List<int>();
    private Vector3 minPosition;
    private Vector3 maxPosition;
    private readonly Dictionary<int, int> blockVertexHeads;
    private readonly List<BlockCrackVertexData.VertexRange> blockVertexRanges;
    
    public MeshData(bool trackBlockVertices = false)
    {
        if (trackBlockVertices)
        {
            blockVertexHeads = new Dictionary<int, int>();
            blockVertexRanges = new List<BlockCrackVertexData.VertexRange>();
        }
    }

    public void RecordBlockVertices(int x, int y, int z, int firstVertex)
    {
        int count = VertexCount - firstVertex;
        if (blockVertexHeads == null || count == 0)
            return;
        int blockIndex = ArrayIndexing.ToIndex(x, y, z);
        int next = blockVertexHeads.TryGetValue(blockIndex, out int head) ? head : -1;
        blockVertexHeads[blockIndex] = blockVertexRanges.Count;
        blockVertexRanges.Add(new BlockCrackVertexData.VertexRange(firstVertex, count, next));
    }

    public BlockCrackVertexData CreateCrackVertexData(MeshUtilityCustom.ChunkVertex[] snapshot)
    {
        return blockVertexHeads == null ? null : new BlockCrackVertexData(snapshot,
            new Dictionary<int, int>(blockVertexHeads), blockVertexRanges.ToArray());
    }

    public int VertexCount => vertices.Count;

    private void Include(Vector3 min, Vector3 max)
    {
        if (vertices.Count == 0)
        {
            minPosition = min;
            maxPosition = max;
            return;
        }
        minPosition = Vector3.Min(minPosition, min);
        maxPosition = Vector3.Max(maxPosition, max);
    }
    
    public void AddVertex(Vector3 position, uint normal, uint uv, ushort atlasTile, byte light)
    {
        var vertex = new MeshUtilityCustom.ChunkVertex(position, normal, uv, atlasTile, light);
        var units = new Vector3(vertex.positionXY & 0xffffu, vertex.positionXY >> 16, vertex.positionZLightTile & 0xffffu);
        Include(units, units);
        vertices.Add(vertex);
    }

    internal void AppendFace(BakedFace face, int x, int y, int z, ushort tile, byte light)
    {
        const int scale = MeshUtilityCustom.ChunkVertex.CoordinateScale;
        var offset = new Vector3(x * scale, y * scale, z * scale);
        Include(face.Min + offset, face.Max + offset);
        uint xy = (uint)(x * scale) | ((uint)(y * scale) << 16);
        uint zLightTile = (uint)(z * scale) | ((uint)VoxelLight.GetSky(light) << 16) |
                          ((uint)VoxelLight.GetBlock(light) << 20) | ((uint)tile << 24);
        int start = vertices.Count;
        foreach (var vertex in face.Vertices)
            vertices.Add(new MeshUtilityCustom.ChunkVertex(vertex, xy, zLightTile, face.PackedNormal));
        foreach (byte index in face.Indices) triangles.Add(start + index);
    }

    public Bounds Bounds
    {
        get
        {
            if (vertices.Count == 0)
                return new Bounds(Vector3.zero, Vector3.zero);
            Bounds bounds = new Bounds();
            const float inverse = 1f / MeshUtilityCustom.ChunkVertex.CoordinateScale;
            bounds.SetMinMax(minPosition * inverse, maxPosition * inverse);
            return bounds;
        }
    }
    
    public MeshUtilityCustom.ChunkVertex[] CopyVertices() => vertices.ToArray();
}

public static class ChunkMeshGeneratorThreaded
{
    private const int CHUNK_SIZE = Chunk.CHUNK_SIZE;
    
    private struct MaskCell
    {
        public bool occluded;
        public int atlasIndex;
        public byte light;
    }
    
    public struct NeighborLODInfo
    {
        public int posX, negX;
        public int posY, negY;
        public int posZ, negZ;
    }
    
    public static MeshData GenerateMeshData(Func<int,int,int,byte> getBlock,
        Func<int, int, int, BlockStateContainer> getState, int lodScale, NeighborLODInfo neighbors,
        IReadOnlyCollection<Vector3Int> specialMeshBlocks = null,
        Func<int, int, int, byte> getSkyLight = null, Func<int, int, int, byte> getBlockLight = null,
        ShapeRegistry registry = null)
    {
        registry ??= ShapeRegistry.Current ?? throw new InvalidOperationException("Shape registry has not been initialized.");
        var stats = registry.Diagnostics?.Begin(lodScale);
        var mesh = new MeshData(lodScale == 1);

        if (lodScale == 1)
        {
            bool special = specialMeshBlocks != null && specialMeshBlocks.Count != 0;
            for (int d = 0; d < 6; d++)
            {
                Direction(getBlock, getState, getSkyLight, getBlockLight, ShapeBaker.Directions[d],
                    mesh, !special, registry.Options.enableStaticBaking ? ShapeRegistry.CubeFaces[d] : null, stats);
            }
            
            if (special)
                AppendStateDrivenMeshes(getBlock, getState, getSkyLight, getBlockLight, mesh, specialMeshBlocks, registry, stats);
        }
        else
        {
            var mask = new MaskCell[CHUNK_SIZE / lodScale, CHUNK_SIZE / lodScale];
            for (int d = 0; d < 6; d++)
                GreedyDirection(getBlock, getState, getSkyLight, getBlockLight, ShapeBaker.Directions[d],
                    mesh, mask, lodScale, neighbors, registry.Greedy, d, stats);
        }

        stats?.Finish();
        return mesh;
    }
    
    // LOD0 keeps full block-face detail: visible cube faces are emitted one block at a time
    // instead of being combined by the greedy merger used for higher LODs.
    private static void Direction(Func<int,int,int,byte> getBlock, Func<int, int, int, BlockStateContainer> getState,
        Func<int, int, int, byte> getSkyLight, Func<int, int, int, byte> getBlockLight,
        Vector3Int dir, MeshData mesh, bool assumeOpaqueCubeOnly, BakedFace cube, GeometryStatistics stats)
    {
        int initialVertices = mesh.VertexCount;
        for (int w = 0; w < CHUNK_SIZE; w++)
        {
            bool borderFace = w == (dir.x + dir.y + dir.z > 0 ? CHUNK_SIZE - 1 : 0);
            for (int u = 0; u < CHUNK_SIZE; u++)
            {
                for (int v = 0; v < CHUNK_SIZE; v++)
                {
                    int x = 0, y = 0, z = 0;
                    if (dir.x != 0)
                    {
                        x = w;
                        y = u;
                        z = v;
                    }
                    else if (dir.y != 0)
                    {
                        x = u;
                        y = w;
                        z = v;
                    }
                    else
                    {
                        x = u;
                        y = v;
                        z = w;
                    }

                    byte current = getBlock(x, y, z);
                    if (current == 0) continue;
                    byte neighbor = getBlock(x + dir.x, y + dir.y, z + dir.z);
                    Block currentBlock = null;
                    bool renderFace;

                    if (assumeOpaqueCubeOnly)
                    {
                        // A neighboring chunk can contain special blocks even if this one has none.
                        renderFace = neighbor == 0 || (borderFace && IsExposed(neighbor));
                    }
                    else
                    {
                        if (!IsOpaqueCube(current, out currentBlock))
                            continue;

                        renderFace = IsExposed(neighbor);
                    }

                    if (!renderFace)
                        continue;

                    currentBlock ??= GetBlockInfo(current);
                    if (currentBlock == null)
                        continue;

                    BlockStateContainer currentState = null;
                    if (ShouldReadFacingState(currentBlock, dir))
                    {
                        currentState = getState?.Invoke(x, y, z);
                    }

                    int atlasIdx = GetAtlasIndex(currentBlock, currentState, dir);
                    if (atlasIdx >= 0)
                    {
                        byte light = SampleFaceLight(getSkyLight, getBlockLight, x + dir.x, y + dir.y, z + dir.z, x, y, z);
                        int firstVertex = mesh.VertexCount;
                        if (cube != null) mesh.AppendFace(cube, x, y, z, (ushort)atlasIdx, light);
                        else AddQuadFromMask(u, v, 1, 1, w, dir, atlasIdx, mesh, 1, light);
                        mesh.RecordBlockVertices(x, y, z, firstVertex);
                    }
                }
            }
        }
        // One aggregate per direction, no per-cube diagnostics or cache calls.
        stats?.Cubes((mesh.VertexCount - initialVertices) / 4, cube != null);
    }
    
    private static void GreedyDirection(Func<int,int,int,byte> getBlock, Func<int, int, int, BlockStateContainer> getState,
        Func<int, int, int, byte> getSkyLight, Func<int, int, int, byte> getBlockLight, 
        Vector3Int dir, MeshData mesh,MaskCell[,] mask, int lodScale, NeighborLODInfo neighbors,
        GreedyQuadRegistry greedy, int direction, GeometryStatistics stats)
    {
        int neighborScale =
            dir == Vector3Int.right   ? neighbors.posX :
            dir == Vector3Int.left    ? neighbors.negX :
            dir == Vector3Int.up      ? neighbors.posY :
            dir == Vector3Int.down    ? neighbors.negY :
            dir == Vector3Int.forward ? neighbors.posZ :
            neighbors.negZ;
        
        int uMax = CHUNK_SIZE;
        int vMax = CHUNK_SIZE;
        int wMax = CHUNK_SIZE;

        int mSize = CHUNK_SIZE / lodScale;

        for (int w = 0; w < wMax; w += lodScale)
        {
            bool isBorderSlice =
                (dir == Vector3Int.left     && w == 0) ||
                (dir == Vector3Int.right    && w == wMax - lodScale) ||
                (dir == Vector3Int.down     && w == 0) ||
                (dir == Vector3Int.up       && w == wMax - lodScale) ||
                (dir == Vector3Int.back     && w == 0) ||
                (dir == Vector3Int.forward  && w == wMax - lodScale);

            
            // build mask for this slice
            for (int u = 0; u < uMax; u += lodScale)
            {
                int mu = u / lodScale;
                
                for (int v = 0; v < vMax; v += lodScale)
                {
                    int mv = v / lodScale;
                    
                    mask[mu, mv].occluded = false;
                    mask[mu, mv].atlasIndex = -1;
                    mask[mu, mv].light = 0;

                    int x = 0, y = 0, z = 0;
                    if (dir.x != 0)
                    {
                        x = w;
                        y = u;
                        z = v;
                    }
                    else if (dir.y != 0)
                    {
                        x = u;
                        y = w;
                        z = v;
                    }
                    else // z != 0
                    {
                        x = u;
                        y = v;
                        z = w;
                    }

                    byte current = SampleBlock(getBlock, x, y, z, lodScale);
                    
                    if (current == 0) continue;
                    // All occupied distant cells are cubes, including ramps and state-driven blocks.
                    
                    bool forceFace = isBorderSlice && neighborScale < lodScale;
                    
                    if (!forceFace && SampleLodFaceBlock(getBlock, x, y, z, dir, lodScale) != 0) continue;
                    var currentBlock = GetBlockInfo(current);
                    if (currentBlock == null) continue;
                    var currentState = ShouldReadFacingState(currentBlock, dir) ? getState?.Invoke(x, y, z) : null;
                    int atlasIdx = GetAtlasIndex(currentBlock, currentState, dir);
                    if (atlasIdx < 0) continue;
                    mask[mu, mv].occluded = true;
                    mask[mu, mv].atlasIndex = atlasIdx;
                    mask[mu, mv].light = forceFace
                        ? VoxelLight.Pack(VoxelLight.Max, VoxelLight.Min)
                        : SampleLodFaceLight(getSkyLight, getBlockLight, x, y, z, dir, lodScale);

                }
            }

            // Greedy merge the mask into quads
            for (int u = 0; u < mSize; u++)
            {
                for (int v = 0; v < mSize;)
                {
                    if (!mask[u, v].occluded)
                    {
                        v++;
                        continue;
                    }

                    int atlasIndex = mask[u, v].atlasIndex;
                    byte light = mask[u, v].light;

                    // extend width (v direction)
                    int width = 1;
                    while (v + width < mSize && mask[u, v + width].occluded &&
                           mask[u, v + width].atlasIndex == atlasIndex &&
                           mask[u, v + width].light == light)
                        width++;

                    // extend height (u direction)
                    int height = 1;
                    bool done = false;
                    while (u + height < mSize && !done)
                    {
                        for (int k = 0; k < width; k++)
                        {
                            if (!mask[u + height, v + k].occluded || mask[u + height, v + k].atlasIndex != atlasIndex ||
                                mask[u + height, v + k].light != light)
                            {
                                done = true;
                                break;
                            }
                        }

                        if (!done) height++;
                    }

                    // clear mask region
                    for (int du = 0; du < height; du++)
                        for (int dv = 0; dv < width; dv++)
                            mask[u + du, v + dv].occluded = false;

                    var template = greedy.Find(width, height, lodScale, direction);
                    stats?.Greedy(width, height, direction, template != null);
                    if (template == null)
                        AddQuadFromMask(u, v, width, height, w, dir, atlasIndex, mesh, lodScale, light);
                    else
                    {
                        int x = dir.x != 0 ? w : u * lodScale;
                        int y = dir.y != 0 ? w : (dir.x != 0 ? u : v) * lodScale;
                        int z = dir.z != 0 ? w : v * lodScale;
                        mesh.AppendFace(template, x, y, z, (ushort)atlasIndex, light);
                    }
                    
                    // advance v cursor
                    v += width;
                }
            }

        } // end w loop
    }

    private static bool IsOpaqueCube(byte id, out Block block)
    {
        block = id == 0 ? null : GetBlockInfo(id);
        return block != null && block.Shape == BlockShapes.Cube && !block.isTransparent;
    }

    private static bool IsExposed(byte neighborId)
    {
        if (neighborId == 0) return true;
        var block = GetBlockInfo(neighborId);
        return block != null && (block.Shape != BlockShapes.Cube || block.isTransparent);
    }

    private static string GetFrontTextureFacing(BlockStateContainer state)
    {
        string facing = state?.GetState(BlockStateKeys.DirectionalFacing);
        
        if (facing == DirectionalFacing.North ||
            facing == DirectionalFacing.South ||
            facing == DirectionalFacing.East ||
            facing == DirectionalFacing.West)
        {
            return facing;
        }

        return DirectionalFacing.North;
    }

    private static Block GetBlockInfo(byte blockId)
    {
        var tbi = BlockRegistry.ThreadBlockInfo;
        if (tbi != null && blockId < tbi.Length)
            return tbi[blockId];

        return BlockRegistry.GetBlock((int)blockId);
    }
    
    private static bool ShouldReadFacingState(Block block, Vector3Int dir)
    {
        if (block == null)
            return false;

        if (dir == Vector3Int.up || dir == Vector3Int.down)
            return false;

        return block.frontIndex >= 0;
    }

    private static int GetAtlasIndex(Block block, BlockStateContainer state, Vector3Int dir)
    {
        if (block == null)
            return -1;

        if (dir == Vector3Int.up)
            return block.topIndex;

        if (dir == Vector3Int.down)
            return block.bottomIndex;

        if (block.frontIndex < 0) return block.sideIndex;
        int atlasIndex = block.sideIndex;
        string facing = GetFrontTextureFacing(state);
        bool isFront =
            (dir == Vector3Int.forward && facing == "north") ||
            (dir == Vector3Int.back && facing == "south") ||
            (dir == Vector3Int.right && facing == "east") ||
            (dir == Vector3Int.left && facing == "west");

        if (isFront)
            atlasIndex = block.frontIndex;

        return atlasIndex;
    }
    
    private static void AppendModel(BlockModel model, Vector3Int localPos, MeshData mesh,
        Func<int, int, int, byte> getBlock, Func<int, int, int, byte> getSkyLight,
        Func<int, int, int, byte> getBlockLight)
    {
        if (model == null) return;
        int x = localPos.x, y = localPos.y, z = localPos.z;
        foreach (var face in model.faces)
        {
            Vector3Int dir = face.normal;
            if (face.onBoundary && !IsExposed(getBlock(x + dir.x, y + dir.y, z + dir.z)))
                continue;
            byte light = SampleCustomFaceLight(getSkyLight, getBlockLight, x, y, z, dir);
            int start = mesh.VertexCount;
            for (int i = 0; i < 4; i++)
                mesh.AddVertex((Vector3)localPos + face.positions[i], face.packedNormal, face.packedUvs[i], face.tile, light);
            mesh.triangles.Add(start);
            mesh.triangles.Add(start + 1);
            mesh.triangles.Add(start + 2);
            mesh.triangles.Add(start + 2);
            mesh.triangles.Add(start + 1);
            mesh.triangles.Add(start + 3);
        }
    }

    private static void AppendStateDrivenMeshes(
        Func<int, int, int, byte> getBlock,
        Func<int, int, int, BlockStateContainer> getState,
        Func<int, int, int, byte> getSkyLight,
        Func<int, int, int, byte> getBlockLight,
        MeshData mesh, IReadOnlyCollection<Vector3Int> specialMeshBlocks,
        ShapeRegistry registry, GeometryStatistics stats)
    {
        foreach (Vector3Int localPos in specialMeshBlocks)
        {
            int x = localPos.x;
            int y = localPos.y;
            int z = localPos.z;

            byte blockId = getBlock(x, y, z);
            if (blockId == 0)
                continue;

            BlockStateContainer state = getState?.Invoke(x, y, z);
            
            int firstVertex = mesh.VertexCount;
            Block block = GetBlockInfo(blockId);
            if (block == null || (!block.isTransparent && block.Shape == BlockShapes.Cube)) continue;
            var models = block.Models;
            if (models != null)
            {
                AppendModel(models.Resolve(state), localPos, mesh, getBlock, getSkyLight, getBlockLight);
                for (int part = 0; part < models.PartCount; part++)
                    AppendModel(models.ResolvePart(part, state), localPos, mesh, getBlock, getSkyLight, getBlockLight);
                // A valid rule set can deliberately emit zero faces. Never fall back to a cube.
                
                mesh.RecordBlockVertices(x, y, z, firstVertex);
                continue;
            }
            
            var shape = registry.Resolve(block, state, stats);
            // Missing geometry is visible, while fully occluded valid geometry stays invisible.
            if (shape == null && stats != null) stats.Invalid++;
            var faces = shape?.Faces ?? ShapeRegistry.CubeFaces;
            foreach (var face in faces)
            {
                var dir = face.BoundaryDirection;
                if (dir != Vector3Int.zero && !IsExposed(getBlock(x + dir.x, y + dir.y, z + dir.z)))
                    continue;
                
                int tile = shape == null ? 255 : GetAtlasIndex(block, state, face.TextureDirection);
                if (tile < 0) continue;
                byte light = SampleCustomFaceLight(getSkyLight, getBlockLight, x, y, z, face.LightDirection);
                mesh.AppendFace(face, x, y, z, (ushort)tile, light);
            }
            mesh.RecordBlockVertices(x, y, z, firstVertex);
        }


    }
    
    
    private static byte SampleBlock(
        Func<int,int,int,byte> getBlock,
        int x, int y, int z,
        int scale)
    {
        // search from TOP to BOTTOM
        for (int dy = scale - 1; dy >= 0; dy--)
        for (int dx = 0; dx < scale; dx++)
        for (int dz = 0; dz < scale; dz++)
        {
            byte b = getBlock(x + dx, y + dy, z + dz);
            if (b != 0)
                return b;
        }

        return 0;
    }
    
    private static byte SampleLodFaceBlock(
        Func<int, int, int, byte> getBlock,
        int x, int y, int z,
        Vector3Int dir,
        int scale)
    {
        GetLodFaceSampleBounds(x, y, z, dir, scale,
            out int startX, out int startY, out int startZ,
            out int sizeX, out int sizeY, out int sizeZ);

        for (int dx = 0; dx < sizeX; dx++)
        for (int dy = sizeY - 1; dy >= 0; dy--)
        for (int dz = 0; dz < sizeZ; dz++)
        {
            byte block = getBlock(startX + dx, startY + dy, startZ + dz);
            if (block != 0)
                return block;
        }

        return 0;
    }

    private static byte SampleLodFaceLight(
        Func<int, int, int, byte> getSkyLight,
        Func<int, int, int, byte> getBlockLight,
        int x, int y, int z,
        Vector3Int dir,
        int scale)
    {
        GetLodFaceSampleBounds(x, y, z, dir, scale,
            out int startX, out int startY, out int startZ,
            out int sizeX, out int sizeY, out int sizeZ);

        byte sky = VoxelLight.Min;
        byte block = VoxelLight.Min;
        for (int dx = 0; dx < sizeX; dx++)
        for (int dy = 0; dy < sizeY; dy++)
        for (int dz = 0; dz < sizeZ; dz++)
        {
            int sampleX = startX + dx;
            int sampleY = startY + dy;
            int sampleZ = startZ + dz;
            if (getSkyLight != null)
                sky = Math.Max(sky, getSkyLight(sampleX, sampleY, sampleZ));
            if (getBlockLight != null)
                block = Math.Max(block, getBlockLight(sampleX, sampleY, sampleZ));
        }

        if (getSkyLight == null)
            sky = VoxelLight.Max;

        return VoxelLight.Pack(sky, block);
    }

    private static void GetLodFaceSampleBounds(
        int x, int y, int z,
        Vector3Int dir,
        int scale,
        out int startX, out int startY, out int startZ,
        out int sizeX, out int sizeY, out int sizeZ)
    {
        // Sample the single plane directly outside the coarse cell. Its tangential
        // dimensions cover the entire LOD face, while its normal dimension stays
        // within the mesher's one-voxel padded chunk border.
        startX = x + (dir.x > 0 ? scale : dir.x < 0 ? -1 : 0);
        startY = y + (dir.y > 0 ? scale : dir.y < 0 ? -1 : 0);
        startZ = z + (dir.z > 0 ? scale : dir.z < 0 ? -1 : 0);
        sizeX = dir.x == 0 ? scale : 1;
        sizeY = dir.y == 0 ? scale : 1;
        sizeZ = dir.z == 0 ? scale : 1;
    }
    
    private static void AddQuadFromMask(int u, int v, int width, int height, int w, Vector3Int dir, int atlasIndex, MeshData mesh, int lodScale,
        byte light)
    {
        if (width <= 0 || height <= 0) return;

        Vector3[] faceVerts = VoxelData.GetFaceVertices(dir);
        if (faceVerts == null || faceVerts.Length != 4) return;

        int bu = u * lodScale;
        int bv = v * lodScale;
        int bw = w;

        int blockWidth = width * lodScale;
        int blockHeight = height * lodScale;
        
        Vector3 offset;

        int faceOffset = dir.x + dir.y + dir.z > 0 ? lodScale : 0;
        
        if (dir.x != 0)
            offset = new Vector3(bw + faceOffset, bu, bv);
        else if (dir.y != 0)
            offset = new Vector3(bu, bw + faceOffset, bv);
        else
            offset = new Vector3(bu, bv, bw + faceOffset);


        int baseIndex = mesh.VertexCount;
        
        uint packedNormal = MeshUtilityCustom.ChunkVertex.PackNormal(dir);
        ushort tileIndex = (ushort)atlasIndex;
        uint packedU = MeshUtilityCustom.ChunkVertex.PackUv(dir.z != 0 ? height : width, 0f);
        uint packedV = MeshUtilityCustom.ChunkVertex.PackUv(0f, dir.z != 0 ? width : height);

        // Emit complete CPU/GPU vertices directly, packing shared face attributes once.
        for (int i = 0; i < faceVerts.Length; i++)
        {
            Vector3 vert = faceVerts[i];
            Vector3 pos;
            
            if (dir.x != 0)
                pos = offset
                      + vert.y * Vector3.up * blockHeight
                      + vert.z * Vector3.forward * blockWidth;
            else if (dir.y != 0)
                pos = offset
                      + vert.x * Vector3.right * blockHeight
                      + vert.z * Vector3.forward * blockWidth;
            else // dir.z != 0
                pos = offset
                      + vert.x * Vector3.right * blockHeight
                      + vert.y * Vector3.up * blockWidth;
            
            uint uv = ((i & 1) != 0 ? packedU : 0u) | ((i & 2) != 0 ? packedV : 0u);
            mesh.AddVertex(pos, packedNormal, uv, tileIndex, light);
        }


        // VoxelData corners follow the same outward winding for all six directions.
        mesh.triangles.Add(baseIndex);
        mesh.triangles.Add(baseIndex + 1);
        mesh.triangles.Add(baseIndex + 2);
        mesh.triangles.Add(baseIndex + 2);
        mesh.triangles.Add(baseIndex + 1);
        mesh.triangles.Add(baseIndex + 3);
        
    }
    
    private static byte SampleFaceLight(Func<int, int, int, byte> getSkyLight, Func<int, int, int, byte> getBlockLight,
        int lightX, int lightY, int lightZ, int fallbackX, int fallbackY, int fallbackZ)
    {
        byte sky = getSkyLight != null ? getSkyLight(lightX, lightY, lightZ) : VoxelLight.Max;
        byte block = getBlockLight != null ? getBlockLight(lightX, lightY, lightZ) : VoxelLight.Min;

        if (sky == VoxelLight.Min && block == VoxelLight.Min)
        {
            sky = getSkyLight != null ? getSkyLight(fallbackX, fallbackY, fallbackZ) : VoxelLight.Max;
            block = getBlockLight != null ? getBlockLight(fallbackX, fallbackY, fallbackZ) : VoxelLight.Min;
        }

        return VoxelLight.Pack(sky, block);
    }
    
    // Custom faces are not necessarily located on a full voxel boundary. Sample
    // the cell outside the face first, just like a cube face, and fall back to the
    // custom block's own (transparent) light value for inset and sloped surfaces.
    private static byte SampleCustomFaceLight(
        Func<int, int, int, byte> getSkyLight,
        Func<int, int, int, byte> getBlockLight,
        int x, int y, int z,
        Vector3Int outwardDirection)
    {
        return SampleFaceLight(
            getSkyLight, getBlockLight,
            x + outwardDirection.x, y + outwardDirection.y, z + outwardDirection.z,
            x, y, z);
    }
    
}


