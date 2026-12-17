using System.Linq;
using Core.Block;
using Core.Blocks;

namespace Core.TileEntities
{
    public static class TileEntityDataBase
    {
        public static readonly TileEntityType<SapplingTile> SapplingTile;
        public static readonly TileEntityType<Chest2Tile> Chest2;
        public static readonly TileEntityType<TreeTrunkTile> TreeTunkTile;
        public static readonly TileEntityType<PipeTile> PipeTile;
        public static readonly TileEntityType<TankTile> TankTile;

        static TileEntityDataBase()
        {
            SapplingTile = TileEntityRegistry.Register(
                "SapplingTile", () => new SapplingTile(), BlockDataBase.Sigma);

            Chest2 = TileEntityRegistry.Register(
                "chest2", () => new Chest2Tile(), BlockDataBase.Chest2);

            TreeTunkTile = TileEntityRegistry.Register(
                "tree_trunk", () => new TreeTrunkTile(), BlockDataBase.TreeTrunk);
            
            PipeTile = TileEntityRegistry.Register(
                "pipe", () => new PipeTile(), BlockRegistry.GetAllBlocks().OfType<PipeBlock>().ToArray());
            
            TankTile = TileEntityRegistry.Register(
                "tank", () => new TankTile(), BlockDataBase.TankBlock);
        }
        
        public static void Init() { }
        
        // Later make it more simmilar to block Data base
    }
}
