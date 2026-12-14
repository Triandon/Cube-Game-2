using System;
using System.Collections.Generic;
using Core.TileEntities;
using UnityEngine;

namespace Core.Block
{
    public class Block
    {
        public byte id;
        public string blockName;
        
        public MaterialProperties Material { get; }
        public int MaxHp => Material.MaxHp;

        public int topIndex;
        public int sideIndex;
        public int bottomIndex;
        public int frontIndex;

        public byte dropItemId;
    
        public List<BlockState> states = new List<BlockState>();
        private BlockStateContainer deufaltState = new BlockStateContainer();

        public float hardness = 1f;
        public bool isTransparent = false;
        public bool isStrechy = false;
        public bool isCentered = false;
        public int shapeIndex = (int)BlockShapes.Cube;

        public BlockShapes Shape => (BlockShapes)shapeIndex;

        public void SetShape(BlockShapes shape)
        {
            shapeIndex = (int)shape;
        }
        
        public BlockModelSet Models { get; private set; }

        public void SetBlockStateModel(string name)
        {
            Models = new BlockModelSet(name);
            isTransparent = true;
        }
        
        public virtual bool HasBlockEntity => false;
        public virtual bool HasTileEntity => TileEntityRegistry.HasTileEntity(id);
        public virtual TileEntity CreateTileEntity() => TileEntityRegistry.Create(id);
        public virtual bool HasInstantTick => false;
        public virtual bool HasScheduledTick => false;
        public virtual bool HasRandomTick => false;

        public virtual byte LightLevel { get; set; } = VoxelLight.Min;

        public Block(byte id, string name, MaterialProperties material,int top, int side, int bottom, int front = -1, byte dropItemId = 0)
        {
            this.id = id;
            this.blockName = name;
            Material = material;
            this.topIndex = top;
            this.sideIndex = side;
            this.bottomIndex = bottom;
            this.frontIndex = front;
            this.dropItemId = dropItemId;
        }

        public byte GetBlocksItemDrop()
        {
            byte id = dropItemId;
            if (id == 0)
                return 0;

            return id;
        }

        //Legacy now use SetDeufaltState
        public void AddState(string stateName, string value)
        {
            var existing = states.Find(s => s.stateName == stateName);
            if (existing != null)
                existing.value = value;
            else
                states.Add(new BlockState(stateName, value));
            
            deufaltState.SetState(stateName, value);
        }

        // Stores the template once the block is registered
        protected void SetDefaultState(BlockStateContainer state)
        {
            deufaltState = state?.Copy() ?? new BlockStateContainer();

            states.Clear();
            foreach (KeyValuePair<string, BlockState> entry in deufaltState.GetAllStates)
            {
                states.Add(new BlockState(entry.Key, entry.Value.value));   
            }
        }

        // Copies the SetDefaultSate template, every time the block is placed/modified
        public BlockStateContainer CreateDefaultState()
        {
            return deufaltState.Copy();
        }
    
        public string GetState(string stateName)
        {
            var existing = states.Find(s => s.stateName == stateName);
            return existing != null ? existing.value : null;
        }

        public bool HasStates => states.Count > 0;

        public bool HasDefinedState(string stateName)
        {
            return deufaltState.HasState(stateName);
        }
        
        //Events
        
        // Called once a block is placed!
        public virtual void OnPlaced(
            Vector3Int position, BlockStateContainer state, Transform player)
        {
            OnPlaced(position, state, player, null);
        }

        public virtual void OnPlaced(
            Vector3Int position, BlockStateContainer state, Transform player, Vector3Int? placementFace)
        {
            
        }
        
        public virtual BlockStateContainer GetStateForPlacement(BlockPlacementContext context)
        {
            // Blocks opt into placement-dependent behavior by overriding this method.
            return HasStates ? CreateDefaultState() : null;
        }
        
        protected static string GetHorizontalFacingTowardPlayer(Transform player)
        {
            if (player == null)
                return DirectionalFacing.North;

            Vector3 forward = -player.transform.forward;

            if (Mathf.Abs(forward.x) > Mathf.Abs(forward.z))
                return forward.x > 0 ? DirectionalFacing.East : DirectionalFacing.West;

            return forward.z > 0 ? DirectionalFacing.North : DirectionalFacing.South;
        }

        
        // Called when a block is activated (right clicked)
        public virtual bool OnActivated(
            Vector3Int position, BlockStateContainer state, Block block, Transform player, ChunkManager cm)
        {
            // true => interaction  false => default behavior
            return false;
        }

        // Called when a block is LEFT-Clicked
        public virtual void OnClicked(
            Vector3Int position, BlockStateContainer state, Block block,Transform player)
        {
            //Debug.Log("Block clicked with block: " + block + " and with id: " + block.id);
        }

        // When a block is mined, aka replaced with air blockId: 0
        public virtual void OnMined(
            Vector3Int position, BlockStateContainer state, Transform player
        )
        {
            
        }

        // Called every frame (REALLY! Not recommended!)
        public virtual void OnInstantTick(Vector3Int position, ChunkManager chunkManager)
        {
            
        }

        // Called from the queued tick scheduler. Delta is the time since this block's last scheduled call.
        public virtual void OnScheduledTick(Vector3Int position, float deltaTime, ChunkManager chunkManager)
        {
            
        }

        // Called on random intervals (Not recommended)
        public virtual void OnRandomTick(Vector3Int position, ChunkManager chunkManager)
        {
            
        }
    
    }

    public readonly struct BlockPlacementContext
    {
        public Vector3Int Pos { get; }
        public Transform Player { get; }
        public Vector3Int? PlacementFace { get; }
        
        public BlockPlacementContext(Vector3Int position, Transform player, Vector3Int? placementFace)
        {
            Pos = position;
            Player = player;
            PlacementFace = placementFace;
        }
    }
}
