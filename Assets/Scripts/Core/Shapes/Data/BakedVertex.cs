namespace Core.Shapes.Data
{
    public readonly struct BakedVertex
    {
        // Two unsigned 16-bit components, ready for a single packed offset addition.
        internal readonly uint XY;
        public ushort X => (ushort)XY;
        public ushort Y => (ushort)(XY >> 16);
        public readonly ushort Z;
        public readonly uint PackedUV;

        internal BakedVertex(global::UnityEngine.Vector3 position, uint uv)
        {
            XY = MeshUtilityCustom.ChunkVertex.PackCoordinate(position.x)
                 | MeshUtilityCustom.ChunkVertex.PackCoordinate(position.y) << 16;
            Z = (ushort)MeshUtilityCustom.ChunkVertex.PackCoordinate(position.z);
            PackedUV = uv;
        }

        internal global::UnityEngine.Vector3 Units => new(X, Y, Z);
    }
}