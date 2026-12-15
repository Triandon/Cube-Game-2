using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    public static class FluidPhysics
    {
        public const float Gravity = 9.81f;
        public const float PascalPerBar = 100000f;
        public const float Atmosphere = 1.01325f;
        
        // One bloc = 1 meter

        public static float Density(FluidType fluid) => fluid == FluidType.Steam ? 0.6f : 1000f;

        private const float Clearance = 0.02f;

        public static float StoragePressure(float fillRatio) =>
            Atmosphere * ((0.5f + Clearance) / (1f + Clearance - fillRatio) - 1f);

        public static float FillAtPressure(float gaugeBar) =>
            gaugeBar <= StoragePressure(0f)
                ? 0f
                : Mathf.Clamp01(1f + Clearance - (0.5f + Clearance) * Atmosphere / (Atmosphere * gaugeBar));

        public static float CalculateHeightPressure(float heightDif, float density)
        {
            return (density * Gravity * heightDif) / PascalPerBar;
        }
        
        public static float CalculateAvailablePressure(
            float sourcePressure,
            float pumpPressure,
            float destinationPressure,
            float heightDifference,
            float density)
        {
            float heightPressure = CalculateHeightPressure(
                heightDifference, density);

            return sourcePressure
                   + pumpPressure
                   - destinationPressure
                   - heightPressure;
        }

        public static float CalculateFlowRate(float availablePressure,
            float resistance, float maxFlowRate)
        {
            if (availablePressure <= 0f)
                return 0f;

            if (resistance <= 0f)
                return maxFlowRate;

            float flowRate = Mathf.Sqrt(
                availablePressure / resistance);

            return Mathf.Min(flowRate, maxFlowRate);
        }

    }
}
