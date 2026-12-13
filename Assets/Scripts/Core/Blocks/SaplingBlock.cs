using Core.Block;

namespace Core.Blocks
{
    public class SaplingBlock : Block.Block
    {
        public SaplingBlock(byte id) : base(id, "SaplingBlock", MaterialDatabase.Wood, 2, 6, 6)
        {
            SetBlockStateModel("sapling");
        }
    }
}
