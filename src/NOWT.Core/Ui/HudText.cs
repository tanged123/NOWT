using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// Text rules for the HUD that need no game or Unity types, so they can be unit tested
    /// (tests/NOWT.Tests/HudTextTests.cs).
    /// </summary>
    internal static class HudText
    {
        private static readonly Regex NumUnit = new Regex(@"^\s*([-+]?[\d.,]+)\s*(.*)$");

        /// <summary>
        /// Splits a game reading such as "508 km/h" or "1,204ft" into its number and unit. A reading that does
        /// not start with a number comes back whole as the number, with an empty unit.
        /// </summary>
        public static (string number, string unit) SplitReading(string reading)
        {
            reading = reading ?? "";
            Match m = NumUnit.Match(reading);
            if (!m.Success) return (reading.Trim(), "");
            return (m.Groups[1].Value, m.Groups[2].Value.Trim());
        }

        /// <summary>How alarming a flight value is: 0 normal, 1 caution, 2 danger.</summary>
        public static int GLevel(float g) => g > 9f || g < -3f ? 2 : g > 7f ? 1 : 0;

        /// <inheritdoc cref="GLevel"/>
        public static int AoaLevel(float aoaDegrees) => aoaDegrees > 20f ? 2 : aoaDegrees > 14f ? 1 : 0;

        /// <inheritdoc cref="GLevel"/>
        public static int FuelLevel(float fraction) => fraction < 0.15f ? 2 : fraction < 0.3f ? 1 : 0;

        /// <summary>Whole dollars with thousands separators and a leading $: "$137,816,742", "-$415,000".</summary>
        public static string Money(double dollars)
        {
            string n = Math.Round(Math.Abs(dollars)).ToString("N0", CultureInfo.InvariantCulture);
            return (dollars < 0 && Math.Round(Math.Abs(dollars)) >= 1 ? "-$" : "$") + n;
        }

        /// <summary>Seconds a status line and a funds change may be apart and still count as one transaction.</summary>
        public const float ReceiptWindow = 2f;

        /// <summary>
        /// Whether a status line is the receipt for a funds change: it names an amount of money ("cost: $415.0k")
        /// and arrived within <see cref="ReceiptWindow"/> seconds of the change, either side.
        /// </summary>
        public static bool IsReceipt(string statusLine, float secondsApart) =>
            !string.IsNullOrEmpty(statusLine) && statusLine.IndexOf('$') >= 0 && Math.Abs(secondsApart) <= ReceiptWindow;

        /// <summary>A receipt line with the confirmed balance added: "Rearmed ... cost: $415.0k   Balance $137,816,742".</summary>
        public static string WithBalance(string statusLine, double balanceDollars) =>
            (statusLine ?? "").TrimEnd() + "   Balance " + Money(balanceDollars);
    }
}
