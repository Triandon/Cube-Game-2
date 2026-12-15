using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    public static class FluidPhysics
    {
        public const float Gravity = 9.81f;
        public const float PascalPerBar = 100000f;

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
