using Core.Block;
using Core.Items;
using UnityEngine;

namespace Core.Item
{
    public static class ItemDatabase
    {
        // Static items
        public static Item DebugLog;
        public static Item Chest2Item;
        public static Item PipeBlockItem;
        public static Item LogItem;
        public static Item StickItem;
        public static Item PlankItem;
        public static Item TreeTrunkItem;
        public static Item Sapling;
        public static Item TankBlock;
        public static Item DPFlowMeter;
        
        static ItemDatabase()
        {
            RegisterItems();
        }

        private static void RegisterItems()
        {
            //Grass item
            ItemRegistry.RegisterItem(new Item(id:1,itemName:"Grass_Item",isBlock:true,blockId:1,textureIndex:1,64));
        
            //Dirt Item
            ItemRegistry.RegisterItem(new Item(id:2,itemName:"Dirt_Item",isBlock:true,blockId:2,textureIndex:0,64));
        
            //Stone item
            ItemRegistry.RegisterItem(new Item(id:3,itemName:"Stone_Item",isBlock:true,blockId:3,textureIndex:3,120));
            
            //Sigma block
            ItemRegistry.RegisterItem(new Item(id:4,itemName:"Sigma_Item",isBlock:true,blockId:4,textureIndex:16,999999));
            
            //Chest Item
            ItemRegistry.RegisterItem(new Item(id:5, itemName:"Chest", isBlock:true, blockId:5, textureIndex:5,1));
            
            //Wood Item
            ItemRegistry.RegisterItem(new Item(id: 6, itemName:"Wood_Item", isBlock:true, blockId:6, textureIndex: 6, 64));
            
            //Snow Item
            ItemRegistry.RegisterItem(new Item(id: 7, itemName:"SnowBlock_Item", isBlock:true, blockId:7, textureIndex: 8, 64));
            
            //Sandstone Item
            ItemRegistry.RegisterItem(new Item(id: 8, itemName:"SandStoneBlock_Item", isBlock:true, blockId:8, textureIndex: 7, 64));
            
            //DeadGrass Item
            ItemRegistry.RegisterItem(new Item(id: 9, itemName:"DeadGrassBlock_Item", isBlock:true, blockId:9, textureIndex: 9, 64));
            
            // Crafting Table
            ItemRegistry.RegisterItem(new Item(10, itemName:"CraftingTable", isBlock:true, blockId:10, textureIndex:10, 1));
            
            //Crusher
            ItemRegistry.RegisterItem(new Item(11, itemName:"CrusherBlock", isBlock:true, blockId: 11, textureIndex: 13, maxStackSize: 1));
            
            //Slab
            ItemRegistry.RegisterItem(new Item(12, itemName:"SlabBlock", isBlock:true, blockId: 12, textureIndex: 12, maxStackSize: 64));
            
            //ScaffoldingBlock
            ItemRegistry.RegisterItem(new Item(13, itemName:"ScaffoldingBlock", isBlock:true, blockId: 13, textureIndex: 14, maxStackSize: 64));
            
            //Pole block
            ItemRegistry.RegisterItem(new Item(14, itemName:"PoleBlock", isBlock:true, blockId: 14, textureIndex: 16, maxStackSize: 64));
            
            //Human Head block
            ItemRegistry.RegisterItem(new Item(15, itemName: "HumanHeadBlock", isBlock: true, blockId: 15, textureIndex: 17, maxStackSize: 64));
            
            //Ramp block
            ItemRegistry.RegisterItem(new Item(16, itemName: "RampBlock", isBlock: true, blockId: 16, textureIndex: 21, maxStackSize: 64));
            
            // Corner Ramp block
            ItemRegistry.RegisterItem(new Item(17, itemName: "CornerRampBlock", isBlock: true, blockId: 17, textureIndex: 22, maxStackSize: 64));
            
            //Pyramid block
            ItemRegistry.RegisterItem(new Item(18, itemName: "PyramidBlock", isBlock: true, blockId: 18, textureIndex: 23, maxStackSize: 64));
            
            // Inverted Corner Ramp block
            ItemRegistry.RegisterItem(new Item(19, itemName: "InvertedCornerRampBlock", isBlock: true, blockId: 19, textureIndex: 24, maxStackSize: 64));
            
            //Light Block
            ItemRegistry.RegisterItem(new Item(20, "LightBlockItem", isBlock: true, blockId:20, 43, 64));
            
            //Roating Chest Item
            ItemRegistry.RegisterItem(new Item(id:21, itemName:"RotatingChestItem", isBlock:true, blockId:21, textureIndex:5,67));
            
            //Tree Log
            ItemRegistry.RegisterItem(new Item(id:22, itemName:"TreeLog", isBlock:true, blockId:22, textureIndex:6,64));
            
            //Tree leaf
            ItemRegistry.RegisterItem(new Item(id:23, itemName:"TreeLeaf", isBlock:true, blockId:23, textureIndex:48,64));
            
            //Debug log
            //Used to debug items
            DebugLog = new DebugLog(id: 24, itemName: "DebugLog", isBlock: false, 0, textureIndex: 46, maxStackSize: 1);
            ItemRegistry.RegisterItem(DebugLog);
            
            //Chest2
            Chest2Item = new Item(id: 25, itemName: "Chest2Item", isBlock: true, 24, textureIndex: 5, maxStackSize: 1);
            ItemRegistry.RegisterItem(Chest2Item);
            
            // Pipe Block Item
            PipeBlockItem = new Item(26, itemName: "PipeBlockItem", isBlock: true, blockId: 25, textureIndex: 6, maxStackSize: 64);
            ItemRegistry.RegisterItem(PipeBlockItem);
            
            // Log item
            LogItem = new Item(27, itemName: "LogItem", isBlock: false, blockId: 0, textureIndex: 45, maxStackSize: 64);
            ItemRegistry.RegisterItem(LogItem);
            
            // Stick Item
            StickItem = new Item(28, itemName: "StickItem", isBlock: false, blockId: 0, textureIndex: 46, maxStackSize: 64);
            ItemRegistry.RegisterItem(StickItem);
            
            // Plank Item
            PlankItem = new Item(29, itemName: "Plank", isBlock: false, blockId: 0, textureIndex: 44, maxStackSize: 64);
            ItemRegistry.RegisterItem(PlankItem);
            
            //Tree trunk
            TreeTrunkItem = new Item(30, itemName: "TreeTrunk", isBlock: true, BlockDataBase.TreeTrunk.id, textureIndex: 6, maxStackSize: 64);
            ItemRegistry.RegisterItem(TreeTrunkItem);
            
            // sapling
            Sapling = new Item(31, "Sapling", isBlock: true, BlockDataBase.SaplingBlock.id, textureIndex: 2,
                maxStackSize: 64);
            ItemRegistry.RegisterItem(Sapling);
            
            // Tank block
            TankBlock = new Item(32, "TankBlock", isBlock: true, BlockDataBase.TankBlock.id, textureIndex: 12,
                maxStackSize: 64);
            ItemRegistry.RegisterItem(TankBlock);
            
            //Dif perssure flow meterr
            DPFlowMeter = new DPFlowMeter(33, "DPFlowMeter", isBlock: false, 0, textureIndex: 77, maxStackSize: 1);
            ItemRegistry.RegisterItem(DPFlowMeter);
        }
    
        public static void Init(){}
    }
}
