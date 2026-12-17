using System.Collections.Generic;
using Core.Block;
using Core.TileEntities;
using UnityEngine;

namespace Core.Items
{
    public class DebugLog : Item.Item
    {
        public DebugLog(int id, string itemName, bool isBlock, byte blockId, int textureIndex, int maxStackSize) : base(id, itemName, isBlock, blockId, textureIndex, maxStackSize)
        {
            
        }

        public override void OnBlockActivated(Vector3Int pos, BlockStateContainer state, Block.Block block, Transform player)
        {
            Debug.Log($"Block: {block}, Block id: {block.id}, Block Pos: {pos}");
            Debug.Log($"Player pos: {player.position}");
            Debug.Log($"Player transform: {player}");

            if (state != null)
            {
                Dictionary<string, BlockState> allStates = state.GetAllStates;

                foreach (KeyValuePair<string, BlockState> entry in allStates)
                {
                    Debug.Log($"State: {entry.Key}, Value: {entry.Value.value}");
                }
            }

            ChunkManager cm = Object.FindAnyObjectByType<ChunkManager>();
            TileEntity tile = cm.GetTileEntity(pos);
            
            if (tile is TankTile tank)
            {
                var storage = tank.Storage;

                Debug.Log(
                    $"===== TANK =====\n" +
                    $"Position: {pos}\n" +
                    $"Fluid: {storage.Fluid}\n" +
                    $"Stored: {storage.StoredAmount:0.###} L\n" +
                    $"Capacity: {storage.Capacity} L\n" +
                    $"Free space: {storage.FreeSpaceLeft:0.###} L\n" +
                    $"Fill: {storage.FillRatio:P1}\n" +
                    $"Pressure: {storage.OutletPressure:F4} bar\n" +
                    $"Storage type: {storage.Type}\n" +
                    $"Dirty: {tank.IsDirty()}");
            }
            else if (tile is PipeTile pipe)
            {
                Debug.Log(
                    $"===== PIPE =====\n" +
                    $"Position: {pos}\n" +
                    $"Fluid: {pipe.Fluid}\n" +
                    $"Stored: {pipe.FluidAmount:0.###} L\n" +
                    $"Capacity: {pipe.Capacity} L\n" +
                    $"Fill: {pipe.FillRatio:P1}\n" +
                    $"Pressure: {pipe.Pressure:F4} bar\n" +
                    $"Dirty: {pipe.IsDirty()}");

                var network = pipe.Network;

                if (network != null)
                {
                    Debug.Log(
                        $"===== FLUID NETWORK =====\n" +
                        $"Network ID: {network.NetworkId}\n" +
                        $"Fluid: {network.Fluid}\n" +
                        $"Pipes: {network.Pipes.Count}\n" +
                        $"Segments: {network.SegmentCount}\n" +
                        $"Stored: {network.StoredAmount:0.###} L\n" +
                        $"Capacity: {network.Capacity} L\n" +
                        $"Fill: {network.FillRatio:P1}\n" +
                        $"Peak pressure: {network.Pressure:F4} bar");
                }
                else
                {
                    Debug.Log("Pipe has no network yet.");
                }
            }

            if (tile != null)
            {
                Debug.Log($"Tile entity: {tile.GetType().Name}");
                Debug.Log($"Tile position: {tile.Position}");
                Debug.Log($"Tile block ID: {tile.BlockId}");
            }
        }
    }
}
