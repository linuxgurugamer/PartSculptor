using System;

namespace PartSculptor
{
    // Dependency-free calculations exercised by the executable regression runner.
    // Module switchers own the native contents; PartSculptor applies an absolute
    // multiplier to those values, never to a previously scaled result.
    internal static class FuelSwitchMath
    {
        internal static bool FinitePositive(double value)
        {
            return value > 0 && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static bool Close(double a, double b)
        {
            return Math.Abs(a - b) <= Math.Max(1e-7, Math.Max(Math.Abs(a), Math.Abs(b)) * 1e-7);
        }

        internal static double GeneratedBudget(double cubicMetres, double utilizationPercent)
        {
            return !FinitePositive(cubicMetres) || !FinitePositive(utilizationPercent) || utilizationPercent > 100
                ? double.NaN
                : cubicMetres * 1000 * utilizationPercent / 100;
        }

        internal static double GeneratedCapacity(double litres, double sharePercent, double litresPerUnit)
        {
            if (!FinitePositive(litres) || !FinitePositive(litresPerUnit) || !FinitePositive(sharePercent) || sharePercent > 100)
            {
                return double.NaN;
            }
            // Leave a small guard against float rounding in external switchers.
            return litres * sharePercent / 100 / litresPerUnit * 0.99999;
        }

        internal static bool GeneratedSetupFits(double budget, double totalShare, double usedLitres)
        {
            return FinitePositive(budget) && FinitePositive(totalShare) && totalShare <= 100 &&
                FinitePositive(usedLitres) && usedLitres <= budget;
        }

        internal static double AbsoluteCapacity(double native, double tweak, double stretch)
        {
            return native * tweak * stretch;
        }

        // A retained, exactly matching variant baseline wins on reload.
        // New capacities supplied by a fuel switch are typically already
        // TweakScale-adjusted but not PartSculptor-adjusted.
        internal static double NativeCapacity(double live, double tweak,
            double saved, bool hasSaved, double previousStretch,
            double previousNative, bool sameLiveAsLastWritten)
        {
            if (hasSaved && FinitePositive(saved))
            {
                return saved;
            }

            if (sameLiveAsLastWritten && FinitePositive(previousNative))
            {
                return previousNative;
            }

            if (!FinitePositive(tweak))
            {
                tweak = 1;
            }

            return FinitePositive(previousNative) &&
                Close(live, previousNative * tweak * previousStretch)
                ? previousNative
                : live / tweak;
        }
    }
}
