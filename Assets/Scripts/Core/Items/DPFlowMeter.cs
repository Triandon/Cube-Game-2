using System;
using Core.Block;
using UnityEngine;

namespace Core.Items
{
    public class DPFlowMeter : Item.Item
    {
        public static event Action<Vector3Int> OnMesurment;
        
        public DPFlowMeter(int id, string itemName, bool isBlock, byte blockId, int textureIndex, int maxStackSize) : base(id, itemName, isBlock, blockId, textureIndex, maxStackSize)
        {
        }

        public override void OnBlockActivated(Vector3Int pos, BlockStateContainer state, Block.Block block, Transform player)
        {
            SendMeasurements(pos);
        }

        public void SendMeasurements(Vector3Int pos)
        {
            OnMesurment?.Invoke(pos);
        }
    }
}
