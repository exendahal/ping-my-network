using System.Diagnostics;
using PingMyNetwork.Models;

namespace PingMyNetwork.Helper.Utilities
{
    /// <summary>
    /// Logarithmic, auto-ranging scale for the speed meter.
    /// </summary>
    public static class SpeedScale
    {
        #region Variables

        /// <summary>
        /// Available scale maximums in Mbps.
        /// </summary>
        private static readonly double[] RANGES = [1000, 2500, 5000, 10000];

        /// <summary>
        /// Labelled marks for each range.
        /// </summary>
        private static readonly Dictionary<double, double[]> MARKS = new()
        {
            [1000] = [0, 5, 10, 50, 100, 250, 500, 1000],
            [2500] = [0, 10, 50, 100, 250, 500, 1000, 2500],
            [5000] = [0, 10, 50, 100, 500, 1000, 2500, 5000],
            [10000] = [0, 10, 100, 500, 1000, 2500, 5000, 10000],
        };

        #endregion

        #region Methods

        /// <summary>
        /// The initial scale maximum.
        /// </summary>
        public static double DefaultRange => RANGES[0];

        /// <summary>
        /// Returns the smallest range that fits the speed, never below the current one.
        /// </summary>
        /// <param name="mbps">The speed.</param>
        /// <param name="current">The range on screen.</param>
        /// <returns>The range to use.</returns>
        public static double RangeFor(double mbps, double current)
        {
            if (mbps <= current)
            {
                return current;
            }

            return RANGES.FirstOrDefault(range => range >= mbps, RANGES[^1]);
        }

        /// <summary>
        /// Returns the position of a speed on the dial.
        /// </summary>
        /// <param name="mbps">The speed.</param>
        /// <param name="range">The top of the scale.</param>
        /// <returns>0 to 1; above the top stays at 1.</returns>
        public static double FractionOf(double mbps, double range)
        {
            return Math.Clamp(Math.Log10(1 + Math.Max(0, mbps)) / Math.Log10(1 + range), 0, 1);
        }

        /// <summary>
        /// Returns the labelled marks for a range.
        /// </summary>
        /// <param name="range">The top of the scale.</param>
        /// <returns>The marks.</returns>
        public static IReadOnlyList<GaugeTick> Ticks(double range)
        {
            return [.. MARKS[range].Select(mbps => new GaugeTick((float)FractionOf(mbps, range), Label(mbps)))];
        }

        /// <summary>
        /// Formats a speed with precision based on its size.
        /// </summary>
        /// <param name="mbps">The speed.</param>
        /// <returns>The number.</returns>
        public static string Format(double mbps)
        {
            if (mbps < 1)
            {
                return mbps.ToString("0.00");
            }

            return mbps < 10 ? mbps.ToString("0.0") : mbps.ToString("N0");
        }

        /// <summary>
        /// Returns a mark label, such as "50" or "2.5G".
        /// </summary>
        /// <param name="mbps">The marked speed.</param>
        /// <returns>The label.</returns>
        private static string Label(double mbps)
        {
            return mbps >= 1000 ? $"{mbps / 1000:0.#}G" : mbps.ToString("0");
        }

        /// <summary>
        /// Checks ranging, placement and formatting in Debug builds.
        /// </summary>
        [Conditional("DEBUG")]
        public static void SelfCheck()
        {
            Debug.Assert(RangeFor(47, 1000) == 1000);
            Debug.Assert(RangeFor(1450, 1000) == 2500);
            Debug.Assert(RangeFor(3000, 1000) == 5000);
            Debug.Assert(RangeFor(40000, 1000) == 10000);
            Debug.Assert(RangeFor(300, 2500) == 2500);
            Debug.Assert(FractionOf(0, 1000) == 0);
            Debug.Assert(FractionOf(-1, 1000) == 0);
            Debug.Assert(FractionOf(1000, 1000) == 1);
            Debug.Assert(FractionOf(5000, 1000) == 1);
            Debug.Assert(FractionOf(0.5, 1000) is > 0 and < 0.1);
            Debug.Assert(Format(0.04) == (0.04).ToString("0.00"));
            Debug.Assert(Format(8.44) == (8.4).ToString("0.0"));
            Debug.Assert(Format(1450) == (1450.0).ToString("N0"));
            Debug.Assert(Ticks(2500)[^1].Label == "2.5G");
            Debug.Assert(Ticks(1000)[^1] is { Label: "1G", Fraction: 1f });
            Debug.Assert(MARKS.Keys.SequenceEqual(RANGES));
        }

        #endregion
    }
}
