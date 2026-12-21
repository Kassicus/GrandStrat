using System;
using System.Globalization;

namespace GrandStrat.Map
{
    /// <summary>Turns facts about countries, provinces and cities into text for the HUD.</summary>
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

        /// <summary>
        /// An amount of money given in millions of US dollars, written short for the HUD: $21.4T, $53.5B, $178M, $950K.
        /// </summary>
        public static string Money(double millions)
        {
            double dollars = Math.Abs(millions) * 1e6;
            return (millions < 0 ? "-$" : "$") + Abbreviated(dollars, 1e3);
        }

        /// <summary>A number written short: 1.4B, 4.92M, 125K. Numbers under ten thousand are written in full.</summary>
        public static string Short(double value)
        {
            return (value < 0 ? "-" : string.Empty) + Abbreviated(Math.Abs(value), 1e4);
        }

        public static string Area(double squareKilometres)
        {
            if (squareKilometres <= 0) return Missing;
            return squareKilometres < 1 ? "Under 1 km²" : Number(squareKilometres) + " km²";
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

        /// <summary>A city's population, such as 2.1 million or 84,000. Rounded, since the source figures are estimates.</summary>
        public static string CityPopulation(long population)
        {
            if (population <= 0) return Missing;
            if (population >= 1000000) return Compact(population);

            double step = population >= 100000 ? 1000 : population >= 10000 ? 100 : 10;
            return Number(Math.Round(population / step) * step);
        }

        /// <summary>What a city is to its province and country, such as "Capital of France" or "Provincial capital".</summary>
        public static string CityRole(CityDefinition city, WorldMapData data)
        {
            if (city.capitalOf >= 0 && city.capitalOf < data.Count) return "Capital of " + data[city.capitalOf].name;
            return city.adminCapital ? "Provincial capital" : "City";
        }

        /// <summary>What kind of unit a province is, such as "State" or "Region". "Province" when the source doesn't say.</summary>
        public static string ProvinceType(ProvinceDefinition province)
        {
            return string.IsNullOrEmpty(province.type) ? "Province" : province.type;
        }

        /// <summary>A number to three figures with a letter for its size. Numbers below <paramref name="fullBelow"/> are written in full.</summary>
        static string Abbreviated(double value, double fullBelow)
        {
            // Just under a unit, three figures round up into it: 999,960 is 1M, not 1000K.
            const double roundsUp = 0.9995;
            if (value < fullBelow * roundsUp) return Number(value);

            double unit = value >= 1e12 * roundsUp ? 1e12 : value >= 1e9 * roundsUp ? 1e9 : value >= 1e6 * roundsUp ? 1e6 : 1e3;
            string letter = unit == 1e12 ? "T" : unit == 1e9 ? "B" : unit == 1e6 ? "M" : "K";

            double scaled = value / unit;
            string format = scaled >= 99.95 ? "0" : scaled >= 9.995 ? "0.#" : "0.##";
            return scaled.ToString(format, Culture) + letter;
        }

        static string Scaled(double value, double unit, string unitName)
        {
            double scaled = value / unit;
            string format = Math.Abs(scaled) >= 100 ? "0" : Math.Abs(scaled) >= 10 ? "0.#" : "0.##";
            return scaled.ToString(format, Culture) + " " + unitName;
        }
    }
}
