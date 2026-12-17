using System;
using UnityEngine;

namespace Core.NetworkManagment.Fluids
{
    public static class FluidPhysics
    {
        public const float Gravity = 9.81f;
        public const float PascalPerBar = 100000f;
        public const float Atmosphere = 1.01325f;
        public const float WaterVapourPressure = 0.023f;
        internal const double MinimumGauge = WaterVapourPressure - Atmosphere;
        
        public const int PipeLitres = 58;
        public const float SteelRating = 50f;
        public const double SteelRoughness = 0.000045; // absolute roughness, metres
        
        // One bloc = 1 meter
        internal const double Sill = 5.0 / 16;
        internal const double Bore = 6.0 / 16;
        internal const double BarPerMetre = 0.0981;
        internal const double SleepLitres = 0.1;
        internal const double WakeLitres = 0.2;

        public static float Density(FluidType fluid) => fluid == FluidType.Steam ? 0.6f : 1000f;

        internal static double Elevation(double meters) => meters * BarPerMetre;
        
        // Darcy-Weisbach head loss in metres per (L/s)^2 per metre. The bore sets
        // the flow area. The model's 58 L storage allowance is independent of it.
        internal static double Resistance(double depth, double roughness)
        {
            depth = Math.Min(Bore, Math.Max(0.001, depth));
            double area = Bore * depth;
            double perimeter = depth >= Bore ? 4 * Bore : Bore + 2 * depth;
            double diameter = 4 * area / perimeter;
            // Swamee-Jain at a representative turbulent Reynolds number of 100,000.
            double log = Math.Log10(roughness / (3.7 * diameter) + 5.74 / 31622.7766);
            double friction = 0.25 / (log * log);
            return friction / (2 * Gravity * diameter * area * area * 1e6);
        }

        // A partially exposed opening adds a local contraction loss. The
        // bore's own friction already uses the actual wetted cross-section.
        internal static double Conductance(double resistance, double wetFraction)
        {
            if (wetFraction <= 0) return 0;
            const double dischargeArea = 0.62 * Bore * Bore * 1000;
            double contraction = (1 / (wetFraction * wetFraction) - 1) /
                                 (2 * Gravity * dischargeArea * dischargeArea);
            return 1 / Math.Sqrt(resistance + contraction);
        }


        public static float CalculateHeightPressure(float heightDif, float density) =>
            density * Gravity * heightDif / PascalPerBar;

        public static float CalculateAvailablePressure(float sourcePressure, float pumpPressure,
            float destinationPressure, float heightDifference, float density) =>
            sourcePressure + pumpPressure - destinationPressure -
            CalculateHeightPressure(heightDifference, density);

        public static float CalculateFlowRate(float availablePressure, float resistance, float maxFlowRate)
        {
            if (availablePressure <= 0 || maxFlowRate <= 0) return 0;
            return resistance <= 0 ? maxFlowRate :
                Math.Min((float)Math.Sqrt(availablePressure / resistance), maxFlowRate);
        }

    }
}
