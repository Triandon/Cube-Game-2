using System.Collections.Generic;
using System.Globalization;
using Core.Block;
using Core.TileEntities;
using UnityEngine;

namespace Core.Blocks
{
    public class TreeLog : Block.Block
    {
        // Check the tree trunk tile for func
        public TreeLog(byte id, string name, MaterialProperties material, int top, int side, int bottom, int front = -1, byte dropItemId = 0) : base(id, name, material, top, side, bottom, front, dropItemId)
        {
            SetShape(BlockShapes.TreeTrunk);
            SetDefaultState(TreeTrunkTile.CreateSegmentState());
            isTransparent = true;
            isStrechy = true;
            isCentered = true;
        }
    }
}
