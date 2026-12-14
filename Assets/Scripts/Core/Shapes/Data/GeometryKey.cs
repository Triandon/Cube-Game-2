using System;

namespace Core.Shapes.Data
{
    public enum GeometryType : byte { Cuboid, Ramp, CornerRamp, InvertedCornerRamp, Pyramid }
    public readonly struct GeometryKey : IEquatable<GeometryKey>
    {
        public readonly GeometryType Type;
        public readonly ushort Width, Height, Depth;
        public readonly ShapeFacing Facing;
        public readonly bool StretchUV, Centered;

        public GeometryKey(GeometryType type, int width = 1000, int height = 1000, int depth = 1000,
            ShapeFacing facing = ShapeFacing.Up, bool stretchUV = false, bool centered = false)
        {
            Type = type;
            Width = checked((ushort)width);
            Height = checked((ushort)height);
            Depth = checked((ushort)depth);
            Facing = facing;
            StretchUV = stretchUV;
            Centered = centered;
        }

        public bool Equals(GeometryKey other) =>
            Type == other.Type && Width == other.Width && Height == other.Height && Depth == other.Depth &&
            Facing == other.Facing && StretchUV == other.StretchUV && Centered == other.Centered;

        public override bool Equals(object obj) => obj is GeometryKey key && Equals(key);
        public override int GetHashCode()
        {
            unchecked
            {
                int dimensions = (Width * 1009 + Height) * 1009 + Depth;
                return dimensions * 397 ^ ((int)Type << 5 | (int)Facing << 2 |
                                           (StretchUV ? 2 : 0) | (Centered ? 1 : 0));
            }
        }

        public override string ToString() =>
            $"{Type} {Width}x{Height}x{Depth} {Facing} {(StretchUV ? "stretch" : "crop")}{(Centered ? " centered" : "")}";
        
    }
}
