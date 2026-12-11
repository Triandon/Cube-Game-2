using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core.Block
{
    // Texture keys are the slots referenced by the exported faces, without the leading '#'.
    // One block can bind the same model to different atlas tiles than another block.
    public sealed class BlockModelSet
    {
        private readonly string defaultModel;
        private readonly Dictionary<string, int> tiles = new Dictionary<string, int>();
        private readonly Dictionary<string, string> variants = new();
        private readonly Dictionary<string, BlockModel> loaded = new();
        private string stateKey;

        public BlockModelSet(string model, params (string slot, int tile)[] textures)
        {
            defaultModel = model;
            foreach (var texture in textures)
            {
                if ((uint)texture.tile >= 256)
                    throw new ArgumentOutOfRangeException(nameof(textures), "BlockAtlas has 256 tiles.");
                tiles.Add(texture.slot, texture.tile);
            }
        }

        public BlockModelSet WithVariant(string key, string value, string model)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("A variant needs a state key.", nameof(key));
            if (stateKey != null && stateKey != key)
                throw new ArgumentException("Variants of a model set must use the same state key.");
            stateKey = key;
            variants.Add(value, model);
            return this;
        }

        internal void Load()
        {
            Load(defaultModel);
            foreach (string name in variants.Values)
                Load(name);
        }

        private void Load(string name)
        {
            if (loaded.ContainsKey(name))
                return;

            string path = "Blocks/Models/" + name;
            try
            {
                var asset = Resources.Load<TextAsset>(path);
                if (asset == null)
                    throw new FormatException("Resource is missing.");
                loaded.Add(name, BlockModel.Parse(asset.text, tiles));
            }
            catch (Exception ex) when (ex is FormatException || ex is ArgumentException)
            {
                Debug.LogError($"Block model '{path}': {ex.Message}");
                loaded.Add(name, null);
            }
        }

        public BlockModel Resolve(BlockStateContainer state)
        {
            string value = stateKey == null ? null : state?.GetState(stateKey);
            if (value != null && variants.TryGetValue(value, out string name) &&
                loaded.TryGetValue(name, out var variant) && variant != null)
                return variant;

            loaded.TryGetValue(defaultModel, out var model);
            return model;
        }
        
    }
}
