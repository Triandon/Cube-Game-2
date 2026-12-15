using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Core
{
    // A named collection of JSON values, created only while saving or loading.
    public sealed class CompoundTag
    {
        internal JObject Data { get; }

        public CompoundTag() : this(new JObject()) { }
        internal CompoundTag(JObject data) => Data = data;

        public bool Contains(string key) => Data.ContainsKey(key);
        public void PutInt(string key, int value) => Data[key] = value;
        public void PutLong(string key, long value) => Data[key] = value;
        public void PutFloat(string key, float value) => Data[key] = value;
        public void PutDouble(string key, double value) => Data[key] = value;
        public void PutBool(string key, bool value) => Data[key] = value;
        public void PutString(string key, string value) => Data[key] = value;
        public void PutCompound(string key, CompoundTag value) => Data[key] = value.Data;

        public int GetInt(string key, int fallback = 0) => Read(key, JTokenType.Integer, fallback);
        public long GetLong(string key, long fallback = 0) => Read(key, JTokenType.Integer, fallback);
        public float GetFloat(string key, float fallback = 0) => Read(key, JTokenType.Float, fallback);
        public double GetDouble(string key, double fallback = 0) => Read(key, JTokenType.Float, fallback);
        public bool GetBool(string key, bool fallback = false) => Read(key, JTokenType.Boolean, fallback);
        public string GetString(string key, string fallback = "") => Read(key, JTokenType.String, fallback);

        public CompoundTag GetCompound(string key)
        {
            if (Data[key] == null) return new CompoundTag();
            if (Data[key] is JObject child) return new CompoundTag(child);
            throw new InvalidDataException($"Expected a compound at '{key}'.");
        }

        public void PutList(string key, IEnumerable<CompoundTag> values)
        {
            var items = new JArray();
            foreach (CompoundTag value in values) items.Add(value.Data);
            Data[key] = items;
        }

        public IEnumerable<CompoundTag> GetList(string key)
        {
            if (Data[key] == null) yield break;
            if (!(Data[key] is JArray items)) throw new InvalidDataException($"Expected a list at '{key}'.");
            foreach (JToken item in items)
            {
                if (!(item is JObject child)) throw new InvalidDataException($"Expected a compound in '{key}'.");
                yield return new CompoundTag(child);
            }
        }

        private T Read<T>(string key, JTokenType type, T fallback)
        {
            JToken token = Data[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            if (token.Type != type && !(type == JTokenType.Float && token.Type == JTokenType.Integer))
                throw new InvalidDataException($"Expected {type} at '{key}'.");
            try
            {
                return token.Value<T>();
            }
            catch (Exception e) when (e is OverflowException || e is InvalidCastException)
            {
                throw new InvalidDataException($"Invalid value at '{key}'.", e);
            }
        }
    }
}