using System.Collections.Generic;
using Core;
using Core.Block;
using UnityEngine;

public class ChunkGenResult
{
    public Vector3Int coord;
    public byte[] blocks; //Chunk_Size^3
    public BlockStateContainer[] states;
    public Dictionary<int, int> blockDamage;
    internal TileEntitySave tileSave;
    public bool needsSaveUpdate;
    public MeshData meshData;
    public MeshUtilityCustom.ChunkMeshUploadData meshUploadData;
    public List<Vector3Int> blockEntityLocals;
    public bool isAllAir;
    public byte[] skyLight;
    public byte[] blockLight;
    public bool isMeshRebuild;
    public int meshRevision;
    
    //Tick system
    public List<Vector3Int> instantTickLocals;
    public List<Vector3Int> scheduledTickLocals;
    public List<Vector3Int> randomTickLocals;

    public ChunkGenResult(Vector3Int coord, byte[] blocks, BlockStateContainer[] states,MeshData meshData,
        List<Vector3Int> blockEntityLocals, bool isAllAir,List<Vector3Int> instantTickLocals = null,
        List<Vector3Int> scheduledTickLocals = null, List<Vector3Int> randomTickLocals = null,
        byte[] skyLight = null, byte[] blockLight = null)
    {
        this.coord = coord;
        this.blocks = blocks;
        this.states = states;
        this.meshData = meshData;
        this.blockEntityLocals = blockEntityLocals;
        this.isAllAir = isAllAir;
        this.instantTickLocals = instantTickLocals;
        this.scheduledTickLocals = scheduledTickLocals;
        this.randomTickLocals = randomTickLocals;
        this.skyLight = skyLight;
        this.blockLight = blockLight;
    }
}
