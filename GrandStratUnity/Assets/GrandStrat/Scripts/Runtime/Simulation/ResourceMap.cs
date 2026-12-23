using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// What every province yields of every resource each month, before anything is built there and
    /// whoever holds it. Made once, when a game begins, from the rules' deposits.
    ///
    /// Nothing here is measured. The world is given as much of each resource as it needs, and a
    /// little over (the resource's abundance), and that is shared out: part of it wherever people
    /// live, the rest among the deposits by their shares. So the figures always fit the map they
    /// are made for, however its people and output are counted.
    /// </summary>
    public sealed class ResourceMap
    {
        readonly double[] yields;       // by province, then by resource
        readonly double[] totals;
        readonly int[] found;           // how many resources each province has any of

        public ResourceMap(int provinceCount, int resourceCount)
        {
            ProvinceCount = Math.Max(0, provinceCount);
            ResourceCount = Math.Max(0, resourceCount);
            yields = new double[ProvinceCount * ResourceCount];
            totals = new double[ResourceCount];
            found = new int[ProvinceCount];
        }

        public int ProvinceCount { get; }
        public int ResourceCount { get; }

        /// <summary>Goes up whenever a yield is changed.</summary>
        public int Version { get; private set; }

        /// <summary>What a province yields of a resource each month.</summary>
        public double YieldOf(int province, int resource)
        {
            return IsProvince(province) && IsResource(resource) ? yields[province * ResourceCount + resource] : 0;
        }

        public void SetYield(int province, int resource, double amount)
        {
            if (!IsProvince(province) || !IsResource(resource)) return;
            if (!(amount > 0)) amount = 0;

            int index = province * ResourceCount + resource;
            double before = yields[index];
            if (before == amount) return;

            yields[index] = amount;
            totals[resource] += amount - before;
            if (before <= 0 && amount > 0) found[province]++;
            else if (before > 0 && amount <= 0) found[province]--;
            Version++;
        }

        /// <summary>What all the provinces yield of a resource between them.</summary>
        public double TotalOf(int resource) => IsResource(resource) ? Math.Max(0, totals[resource]) : 0;

        /// <summary>Whether a province yields anything at all.</summary>
        public bool HasAny(int province) => IsProvince(province) && found[province] > 0;

        bool IsProvince(int province) => province >= 0 && province < ProvinceCount;

        bool IsResource(int resource) => resource >= 0 && resource < ResourceCount;

        /// <summary>Shares the world's resources out among the provinces of a map.</summary>
        /// <param name="countries">The countries the provinces belong to at the start; deposits name them by id.</param>
        /// <param name="problems">If given, filled with every deposit that could not be placed as written, in plain words.</param>
        public static ResourceMap Create(RuleSet rules, IReadOnlyList<ProvinceDefinition> provinces, IReadOnlyList<CountryDefinition> countries,
            List<string> problems = null)
        {
            if (provinces == null) throw new ArgumentNullException(nameof(provinces));

            int resourceCount = rules != null && rules.resources != null ? rules.resources.Count : 0;
            var map = new ResourceMap(provinces.Count, resourceCount);
            if (resourceCount == 0) return map;

            int countryCount = countries != null ? countries.Count : 0;
            var countryById = new Dictionary<string, int>(countryCount, StringComparer.Ordinal);
            for (int c = 0; c < countryCount; c++)
            {
                if (countries[c] != null && !string.IsNullOrEmpty(countries[c].id)) countryById[countries[c].id] = c;
            }

            // Each country's provinces, and how many people it has.
            var provincesOf = new List<int>[countryCount];
            var peopleOf = new double[countryCount];
            double people = 0;
            for (int p = 0; p < provinces.Count; p++)
            {
                int c = provinces[p].country;
                if (c < 0 || c >= countryCount) continue;

                (provincesOf[c] ?? (provincesOf[c] = new List<int>())).Add(p);
                peopleOf[c] += Math.Max(0, provinces[p].population);
                people += Math.Max(0, provinces[p].population);
            }

            var weights = new List<double>();
            var places = new List<int>();
            for (int r = 0; r < resourceCount; r++)
            {
                ResourceType resource = rules.resources[r];
                if (resource == null) continue;

                double need = 0;
                for (int p = 0; p < provinces.Count; p++) need += resource.NeedOf(provinces[p].population, provinces[p].gdpMillionsUsd);

                double total = need * Math.Max(0, resource.abundance);
                if (!(total > 0)) continue;

                // The deposits that can be placed, and what they add up to.
                var placed = new List<Deposit>();
                double shares = 0;
                for (int i = 0; rules.deposits != null && i < rules.deposits.Count; i++)
                {
                    Deposit deposit = rules.deposits[i];
                    if (deposit == null || deposit.resource != resource.id || !(deposit.share > 0)) continue;

                    if (deposit.country == null || !countryById.TryGetValue(deposit.country, out int c) || provincesOf[c] == null)
                    {
                        problems?.Add($"The deposit of {resource.name} in '{deposit.country}' is in a country that is not on the map.");
                        continue;
                    }

                    placed.Add(deposit);
                    shares += deposit.share;
                }

                // With no deposit anywhere, all of it is made wherever people live.
                double spread = placed.Count > 0 ? Math.Min(1, Math.Max(0, resource.spread)) : 1;
                if (spread > 0 && people > 0)
                {
                    for (int c = 0; c < countryCount; c++)
                    {
                        if (provincesOf[c] == null || !(peopleOf[c] > 0)) continue;

                        // Within a country it favours provinces with both people and land, so that a
                        // city on a few square kilometres isn't the country's granary.
                        weights.Clear();
                        foreach (int p in provincesOf[c])
                        {
                            weights.Add(Math.Sqrt(Math.Max(0, (double)provinces[p].population) * Math.Max(0, provinces[p].areaKm2)));
                        }

                        if (Sum(weights) <= 0)
                        {
                            weights.Clear();
                            foreach (int p in provincesOf[c]) weights.Add(Math.Max(0, provinces[p].population));
                        }

                        Share(map, r, total * spread * peopleOf[c] / people, provincesOf[c], weights);
                    }
                }

                foreach (Deposit deposit in placed)
                {
                    int c = countryById[deposit.country];
                    places.Clear();
                    if (deposit.provinces != null && deposit.provinces.Length > 0)
                    {
                        foreach (string name in deposit.provinces)
                        {
                            int before = places.Count;
                            foreach (int p in provincesOf[c])
                            {
                                if (string.Equals(provinces[p].name, name, StringComparison.OrdinalIgnoreCase) && !places.Contains(p)) places.Add(p);
                            }

                            if (places.Count == before)
                            {
                                problems?.Add($"The deposit of {resource.name} in '{deposit.country}' names the province '{name}', which that country doesn't have.");
                            }
                        }
                    }

                    // Nothing named, or none of what was named found: the whole country has it.
                    if (places.Count == 0) places.AddRange(provincesOf[c]);

                    weights.Clear();
                    foreach (int p in places) weights.Add(Math.Max(0, provinces[p].areaKm2));
                    Share(map, r, total * (1 - spread) * deposit.share / shares, places, weights);
                }
            }

            return map;
        }

        /// <summary>Adds an amount to provinces in proportion to their weights; equally, if none of them weighs anything.</summary>
        static void Share(ResourceMap map, int resource, double amount, List<int> places, List<double> weights)
        {
            if (!(amount > 0) || places.Count == 0) return;

            double sum = Sum(weights);
            for (int i = 0; i < places.Count; i++)
            {
                double part = sum > 0 ? weights[i] / sum : 1.0 / places.Count;
                if (part > 0) map.SetYield(places[i], resource, map.YieldOf(places[i], resource) + amount * part);
            }
        }

        static double Sum(List<double> values)
        {
            double sum = 0;
            for (int i = 0; i < values.Count; i++) sum += values[i];
            return sum;
        }
    }
}
