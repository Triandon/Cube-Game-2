using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Core.Block
{
    // Resources and JSON are only accessed during BuildThreadLookup. Workers read baked rules.
    public sealed class BlockModelSet
    {
        private readonly string name;
        private Rule[] variants = Array.Empty<Rule>();
        private Rule[] parts = Array.Empty<Rule>();
        private BlockModel fallback;

        internal BlockModelSet(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Expected a blockstate resource name.", nameof(name));
            this.name = name;
        }

        internal void Load()
        {
            try
            {
                Parse(Read("BlockStates/" + name), model => Read("Models/" + model));
            }
            catch (Exception ex) when (ex is JsonException || ex is FormatException || ex is ArgumentException)
            {
                Debug.LogError($"Blockstate '{name}': {ex.Message}");
            }
        }

        private static string Read(string path)
        {
            var asset = Resources.Load<TextAsset>("Blocks/" + path);
            if (asset == null)
                throw new FormatException($"Missing Blocks/{path}.json.");
            return asset.text;
        }

        // Only the base variant participates in the existing single-model hit tests.
        public BlockModel Resolve(BlockStateContainer state)
        {
            foreach (var variant in variants)
                if (variant.Matches(state))
                    return variant.Model;
            return fallback;
        }

        internal int PartCount => parts.Length;

        internal BlockModel ResolvePart(int index, BlockStateContainer state)
        {
            var part = parts[index];
            return part.Matches(state) ? part.Model : null;
        }

                private readonly struct Rule
        {
            public readonly BlockModel Model;
            public readonly Predicate<BlockStateContainer> Matches;

            public Rule(BlockModel model, Predicate<BlockStateContainer> matches)
            {
                Model = model;
                Matches = matches;
            }
        }

        internal void Parse(string json, Func<string, string> readModel)
        {
            var root = JObject.Parse(json, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            var tiles = new Dictionary<string, int>();
            if (root["textures"] != null)
                foreach (var tile in RequireObject(root["textures"]).Properties())
                    tiles.Add(tile.Name, Integer(tile.Value, 255));

            var sources = new Dictionary<string, BlockModel>();
            var baked = new Dictionary<(string, int, int, int, bool), BlockModel>();
            BlockModel Bake(JToken token)
            {
                var apply = RequireObject(token);
                if (apply["model"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)apply["model"]))
                    throw new FormatException($"Expected a model name at '{token.Path}'.");
                string model = (string)apply["model"];
                int x = Rotation(apply["x"]), y = Rotation(apply["y"]), z = Rotation(apply["z"]);
                if (apply["uvlock"] != null && apply["uvlock"].Type != JTokenType.Boolean)
                    throw new FormatException($"Expected a boolean uvlock at '{token.Path}'.");
                bool uvLock = (bool?)apply["uvlock"] ?? false;
                var key = (model, x, y, z, uvLock);
                if (baked.TryGetValue(key, out var result))
                    return result;

                if (!sources.TryGetValue(model, out var source))
                {
                    source = BlockModel.Parse(readModel(model), tiles);
                    sources.Add(model, source);
                }
                result = source.Rotate(x, y, z, uvLock);
                baked.Add(key, result);
                return result;
            }
            
            var choices = new List<Rule>();
            var additions = new List<Rule>();
            BlockModel defaultModel = null;
            if (root["variants"] != null)
            {
                foreach (var entry in RequireObject(root["variants"]).Properties())
                {
                    var model = Bake(entry.Value);
                    if (entry.Name == "")
                        defaultModel = model;
                    else
                        choices.Add(new Rule(model, Variant(entry.Name)));
                }
            }

            if (root["multipart"] != null)
            {
                if (!(root["multipart"] is JArray multipart))
                    throw new FormatException("Expected an array for multipart.");
                foreach (var token in multipart)
                {
                    var part = RequireObject(token);
                    if (part["apply"] == null)
                        throw new FormatException($"Missing apply at '{token.Path}'.");
                    additions.Add(new Rule(Bake(part["apply"]), part["when"] == null
                        ? _ => true : Condition(RequireObject(part["when"]))));
                }
            }
            
            if (choices.Count == 0 && additions.Count == 0 && defaultModel == null)
                throw new FormatException("Expected at least one variant or multipart entry.");
            variants = choices.ToArray();
            parts = additions.ToArray();
            fallback = defaultModel;
        }
        
        private static JObject RequireObject(JToken value) => value as JObject ??
                                                              throw new FormatException($"Expected an object at '{value.Path}'.");

        private static int Integer(JToken value, int max)
        {
            if (value.Type != JTokenType.Integer || !int.TryParse(value.ToString(), out int number) ||
                number < 0 || number > max)
                throw new FormatException($"Expected an integer in [0, {max}] at '{value.Path}'.");
            return number;
        }
        
        private static int Rotation(JToken value)
        {
            if (value == null) return 0;
            int angle = Integer(value, 270);
            if (angle % 90 != 0)
                throw new FormatException($"Expected a multiple of 90 degrees at '{value.Path}'.");
            return angle;
        }
        
                private static Predicate<BlockStateContainer> Variant(string key)
        {
            var fields = new JObject();
            foreach (string pair in key.Split(','))
            {
                int equals = pair.IndexOf('=');
                if (equals < 1 || equals == pair.Length - 1)
                    throw new FormatException($"Expected key=value in variant '{key}'.");
                fields.Add(pair.Substring(0, equals).Trim(), pair.Substring(equals + 1).Trim());
            }
            return Condition(fields);
        }

        // Compile conditions once. A missing property never matches, even for false.
        private static Predicate<BlockStateContainer> Condition(JObject fields)
        {
            var tests = new List<Predicate<BlockStateContainer>>();
            foreach (var field in fields.Properties())
            {
                string key = field.Name;
                JToken value = field.Value;
                if (key == "OR" || key == "AND")
                {
                    if (!(value is JArray group) || group.Count == 0)
                        throw new FormatException($"Expected non-empty condition array at '{value.Path}'.");
                    var children = new Predicate<BlockStateContainer>[group.Count];
                    for (int i = 0; i < children.Length; i++)
                        children[i] = Condition(RequireObject(group[i]));
                    tests.Add(Combine(children, key == "OR"));
                    continue;
                }

                string expected = value.Type switch
                {
                    JTokenType.Boolean => (bool)value ? "true" : "false",
                    JTokenType.String => (string)value,
                    JTokenType.Integer => value.ToString(Formatting.None),
                    JTokenType.Float => ((double)value).ToString(CultureInfo.InvariantCulture),
                    _ => throw new FormatException($"Expected a state value at '{value.Path}'.")
                };
                tests.Add(state => state?.GetState(key) == expected);
            }
            return Combine(tests.ToArray(), false);
        }

        private static Predicate<BlockStateContainer> Combine(Predicate<BlockStateContainer>[] tests, bool any)
        {
            if (tests.Length == 1) return tests[0];
            return state =>
            {
                foreach (var test in tests)
                    if (test(state) == any)
                        return any;
                return !any;
            };
        }
    }
}
