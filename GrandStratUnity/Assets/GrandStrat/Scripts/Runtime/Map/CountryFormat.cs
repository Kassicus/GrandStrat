using System;
using System.Globalization;

namespace GrandStrat.Map
{
    /// <summary>Turns country facts into text for the HUD.</summary>
    public static class CountryFormat
    {
        public const string Missing = "—";

        // The HUD is in English for now, so numbers are written the same way on every machine.
        static CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <summary>A whole number with thousands separators, such as 67,059,887.</summary>
        public static string Number(double value)
        {
            return Math.Round(value).ToString("N0", Culture);
        }

        /// <summary>A short number such as 67.1 million or 1.4 billion. Numbers under a million are written in full.</summary>
        public static string Compact(double value)
        {
            double magnitude = Math.Abs(value);
            if (magnitude >= 1e12) return Scaled(value, 1e12, "trillion");
            if (magnitude >= 1e9) return Scaled(value, 1e9, "billion");
            if (magnitude >= 1e6) return Scaled(value, 1e6, "million");
            return Number(value);
        }

        public static string Population(long population)
        {
            return population > 0 ? Compact(population) : Missing;
        }

        /// <summary>An amount of US dollars, such as $2.72 trillion or $40,494.</summary>
        public static string Dollars(double dollars)
        {
            return dollars > 0 ? "$" + Compact(dollars) : Missing;
        }

        public static string Area(double squareKilometres)
        {
            return squareKilometres > 0 ? Number(squareKilometres) + " km²" : Missing;
        }

        /// <summary>People per square kilometre.</summary>
        public static string Density(double peoplePerSquareKilometre)
        {
            if (peoplePerSquareKilometre <= 0) return Missing;
            string format = peoplePerSquareKilometre >= 100 ? "N0" : peoplePerSquareKilometre >= 10 ? "0.#" : "0.##";
            return peoplePerSquareKilometre.ToString(format, Culture) + " per km²";
        }

        /// <summary>A position such as 48.9°N 2.4°E.</summary>
        public static string Coordinates(float longitude, float latitude)
        {
            return Math.Abs(latitude).ToString("0.0", Culture) + "°" + (latitude >= 0 ? "N" : "S") + "  " +
                   Math.Abs(longitude).ToString("0.0", Culture) + "°" + (longitude >= 0 ? "E" : "W");
        }

        /// <summary>What kind of place a country is, such as "Sovereign state" or "Dependency of France".</summary>
        public static string Status(CountryDefinition country)
        {
            // Natural Earth also marks some states "Disputed" (Israel, Kosovo). A territory someone else
            // administers is the only case worth flagging here; recognition is a matter for the game's own data.
            switch (country.type)
            {
                case "Dependency":
                    return "Dependency of " + country.sovereign;
                case "Indeterminate":
                    return "Indeterminate status";
                case "Disputed" when country.isDependency:
                    return "Disputed territory";
                default:
                    return country.isDependency ? "Autonomous territory of " + country.sovereign : "Sovereign state";
            }
        }

        static string Scaled(double value, double unit, string unitName)
        {
            double scaled = value / unit;
            string format = Math.Abs(scaled) >= 100 ? "0" : Math.Abs(scaled) >= 10 ? "0.#" : "0.##";
            return scaled.ToString(format, Culture) + " " + unitName;
        }
    }
}
