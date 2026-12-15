using System;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    public static class FluidPhysics
    {
        public const float Gravity = 9.81f;
        public const float PascalPerBar = 100000f;
        public const float Atmosphere = 1.01325f;
        public const int PipeLitres = 400;
        public const float SteelRating = 50f;
        public const float WaterVapourPressure = 0.023f; // absolute bar, about 20 C
        internal const double MinimumGauge = WaterVapourPressure - Atmosphere;
        
        // One bloc = 1 meter
        
        // Darcy-Weisbach with area 0.4 m², diameter 0.714 m and friction factor 0.02.
        // The squared flow rate is in litres/s, not cubic metres/s.
        internal const double ResistancePerMetre = 8.75e-10;

        public static float Density(FluidType fluid) => fluid == FluidType.Steam ? 0.6f : 1000f;

        internal static double Elevation(double meters) => meters * 0.0981;

        public static float CalculateHeightPressure(float heightDif, float density) =>
            density * Gravity * heightDif / PascalPerBar;

        public static float CalculateAvailablePressure(float sourcePressure, float pumpPressure,
            float destinationPressure, float heightDifference, float density) =>
            sourcePressure + pumpPressure - destinationPressure -
            CalculateHeightPressure(heightDifference, density);

        public static float CalculateFlowRate(float availablePressure, float resistance, float maxFlowRate)
        {
            if (availablePressure <= 0 || maxFlowRate <= 0) return 0;
            return resistance <= 0
                ? maxFlowRate
                : Math.Min((float)Math.Sqrt(availablePressure / resistance), maxFlowRate);
        }

    }
}
