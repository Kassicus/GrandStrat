using System;
using System.Collections.Generic;

namespace GrandStrat.EditorTools
{
    /// <summary>The assumptions <see cref="ProvinceEconomyModel"/> works from.</summary>
    public sealed class ProvinceEconomyOptions
    {
        /// <summary>
        /// The listed places of a country hold at most this share of its people. The list counts whole
        /// urban areas, sometimes more than once, so without a limit it can exceed the country itself.
        /// </summary>
        public double maxUrbanShare = 0.85;

        /// <summary>
        /// The countryside's people are shared out by land^landExponent × townspeople^townExponent.
        /// Land counts for little: a province sixteen times the size of another holds twice the people
        /// for the same towns.
        /// </summary>
        public double landExponent = 0.25;

        /// <summary>See <see cref="landExponent"/>. Below one, so that villages gather around towns but less tightly than townspeople do.</summary>
        public double townExponent = 0.65;

        /// <summary>
        /// Land counts as if it held townspeople at this fraction of the country's average density, on
        /// top of those listed. This is what gives a province with no listed place its people.
        /// </summary>
        public double emptyLandShare = 0.01;

        /// <summary>The most people a square kilometre of countryside holds. The rest live in the country's other provinces.</summary>
        public double ruralDensityCap = 1500;

        /// <summary>Up to this latitude, north or south, land counts in full.</summary>
        public double temperateLatitude = 50;

        /// <summary>From this latitude on, land counts for <see cref="polarHabitability"/>.</summary>
        public double polarLatitude = 62;

        /// <summary>What polar land counts for, next to temperate land.</summary>
        public double polarHabitability = 0.02;

        /// <summary>What someone in the countryside produces, next to someone in a town.</summary>
        public double ruralProductivity = 0.5;
    }

    /// <summary>
    /// Estimates how many people live in each province and how much it produces.
    ///
    /// Natural Earth gives a population and an economy for each country but nothing for its states and
    /// provinces. What it does have is a list of towns and cities with their populations, so each
    /// country's totals are shared out among its provinces by where its towns are and how much land
    /// each province has. The results always add up to the country's own figures.
    /// </summary>
    public static class ProvinceEconomyModel
    {
        public sealed class Province
        {
            /// <summary>Index of the country the province starts in.</summary>
            public int country;
            public double areaKm2;
            /// <summary>Latitude of the middle of the province, in degrees.</summary>
            public double latitude;
            /// <summary>The people of the listed towns and cities who live in the province, added together.</summary>
            public double settlement;
        }

        public sealed class Result
        {
            /// <summary>People in each province.</summary>
            public long[] population;
            /// <summary>Each province's yearly output, in millions of US dollars.</summary>
            public double[] gdpMillionsUsd;
        }

        public static Result Estimate(
            IReadOnlyList<long> countryPopulation, IReadOnlyList<double> countryGdpMillionsUsd,
            IReadOnlyList<Province> provinces, ProvinceEconomyOptions options = null)
        {
            options ??= new ProvinceEconomyOptions();
            int count = provinces.Count;
            var result = new Result { population = new long[count], gdpMillionsUsd = new double[count] };

            var members = new List<int>[countryPopulation.Count];
            for (int p = 0; p < count; p++)
            {
                int country = provinces[p].country;
                if (country < 0 || country >= members.Length) continue;
                (members[country] ??= new List<int>()).Add(p);
            }

            var work = new Workspace(count);
            for (int c = 0; c < members.Length; c++)
            {
                if (members[c] == null) continue;

                double gdp = c < countryGdpMillionsUsd.Count ? Math.Max(0, countryGdpMillionsUsd[c]) : 0;
                ShareOut(members[c], Math.Max(0, countryPopulation[c]), gdp, provinces, options, work, result);
            }

            return result;
        }

        /// <summary>Scratch arrays, one entry per province, shared by every country's sums.</summary>
        sealed class Workspace
        {
            public readonly double[] towns, rural, land, weight;

            public Workspace(int count)
            {
                towns = new double[count];
                rural = new double[count];
                land = new double[count];
                weight = new double[count];
            }
        }

        static void ShareOut(
            List<int> members, long people, double gdp, IReadOnlyList<Province> provinces,
            ProvinceEconomyOptions options, Workspace work, Result result)
        {
            double[] towns = work.towns, rural = work.rural, land = work.land, weight = work.weight;

            // 1. Townspeople live where the listed places are.
            double listed = 0, landSum = 0;
            foreach (int p in members)
            {
                listed += Math.Max(0, provinces[p].settlement);
                land[p] = HabitableLand(provinces[p], options);
                landSum += land[p];
            }

            double townsTotal = Math.Min(listed, options.maxUrbanShare * people);
            double scale = listed > 0 ? townsTotal / listed : 0;
            double density = landSum > 0 ? people / landSum : 0;

            // 2. Everyone else lives in the countryside: more of them where there are towns, and more where there is land.
            foreach (int p in members)
            {
                towns[p] = Math.Max(0, provinces[p].settlement) * scale;
                weight[p] = Math.Pow(land[p], options.landExponent) *
                            Math.Pow(towns[p] + options.emptyLandShare * density * land[p], options.townExponent);
            }

            FillCountryside(members, people - townsTotal, provinces, options, weight, rural);

            foreach (int p in members) weight[p] = towns[p] + rural[p];
            RoundToWhole(members, weight, people, result.population);

            // 3. Output follows people, with townspeople producing more. A territory with an economy but
            // no population on record has its output spread over its land.
            double outputSum = 0;
            foreach (int p in members)
            {
                weight[p] = towns[p] + options.ruralProductivity * rural[p];
                outputSum += weight[p];
            }

            if (outputSum <= 0)
            {
                foreach (int p in members)
                {
                    weight[p] = landSum > 0 ? land[p] : 1;
                    outputSum += weight[p];
                }
            }

            foreach (int p in members) result.gdpMillionsUsd[p] = gdp * weight[p] / outputSum;
        }

        /// <summary>
        /// Shares the countryside's people out by weight, moving what a province has no room for to the
        /// others. A country with no room left anywhere (a city state) holds its people all the same.
        /// </summary>
        static void FillCountryside(
            List<int> members, double people, IReadOnlyList<Province> provinces, ProvinceEconomyOptions options, double[] weight, double[] rural)
        {
            foreach (int p in members) rural[p] = 0;
            if (people <= 0) return;

            var open = new List<int>(members);
            double left = people;
            while (open.Count > 0)
            {
                double weightSum = 0;
                foreach (int p in open) weightSum += weight[p];
                if (weightSum <= 0) break;

                // Fill every province whose share is more than it can hold, then share out what is left again.
                double handedOut = 0;
                int full = 0;
                for (int i = open.Count - 1; i >= 0; i--)
                {
                    int p = open[i];
                    double room = options.ruralDensityCap * provinces[p].areaKm2 - rural[p];
                    if (left * weight[p] / weightSum <= room) continue;

                    rural[p] += Math.Max(0, room);
                    handedOut += Math.Max(0, room);
                    open.RemoveAt(i);
                    full++;
                }

                left -= handedOut;
                if (full > 0) continue;

                foreach (int p in open) rural[p] += left * weight[p] / weightSum;
                return;
            }

            // Nothing left to go by: spread the rest over the land of whatever is still open, or of everything.
            List<int> targets = open.Count > 0 ? open : members;
            double area = 0;
            foreach (int p in targets) area += Math.Max(0, provinces[p].areaKm2);
            foreach (int p in targets) rural[p] += area > 0 ? left * Math.Max(0, provinces[p].areaKm2) / area : left / targets.Count;
        }

        /// <summary>A province's area, counted down towards the poles, where few people live.</summary>
        static double HabitableLand(Province province, ProvinceEconomyOptions options)
        {
            if (province.areaKm2 <= 0) return 0;

            double latitude = Math.Abs(province.latitude);
            double habitability = 1;
            if (latitude >= options.polarLatitude)
            {
                habitability = options.polarHabitability;
            }
            else if (latitude > options.temperateLatitude)
            {
                double t = (latitude - options.temperateLatitude) / (options.polarLatitude - options.temperateLatitude);
                habitability = 1 + t * (options.polarHabitability - 1);
            }

            return province.areaKm2 * habitability;
        }

        /// <summary>
        /// Turns shares into whole numbers that add up to exactly <paramref name="total"/>: everyone is
        /// rounded down, and the people left over go to the provinces that lost the largest fraction.
        /// </summary>
        static void RoundToWhole(List<int> members, double[] exact, long total, long[] whole)
        {
            double sum = 0;
            foreach (int p in members) sum += exact[p];
            if (sum <= 0 || total <= 0)
            {
                foreach (int p in members) whole[p] = 0;
                return;
            }

            // The shares add up to the total except for rounding in the arithmetic, which is scaled away here.
            double scale = total / sum;
            long given = 0;
            foreach (int p in members)
            {
                exact[p] *= scale;
                whole[p] = (long)Math.Floor(exact[p] + 1e-6);
                given += whole[p];
            }

            var order = new List<int>(members);
            order.Sort((a, b) =>
            {
                int byFraction = (exact[b] - whole[b]).CompareTo(exact[a] - whole[a]);
                return byFraction != 0 ? byFraction : a.CompareTo(b);
            });

            // Rounding down can only fall short, and by less than one person per province.
            for (int i = 0; given < total; i = (i + 1) % order.Count)
            {
                whole[order[i]]++;
                given++;
            }

            for (int i = order.Count - 1; given > total; i = (i + order.Count - 1) % order.Count)
            {
                if (whole[order[i]] == 0) continue;
                whole[order[i]]--;
                given--;
            }
        }
    }
}
