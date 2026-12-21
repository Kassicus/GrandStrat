using System;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// What every country has researched, and what it is working on.
    ///
    /// A technology does nothing by itself: it is what lets a country put up the buildings and raise
    /// the units that name it.
    ///
    /// A country works on one technology at a time. The points it earns each month go to that project;
    /// when there are enough, the technology is researched and whatever was left over is kept for the
    /// next one. Points aren't tied to a project, so changing course costs nothing. A country with no
    /// project saves its points, but only up to a limit, so research can't be stockpiled for years.
    /// </summary>
    public sealed class Research
    {
        readonly RuleSet rules;
        readonly int countryCount;
        readonly int technologyCount;

        // Per technology, per building and per kind of unit.
        readonly double[] cost;
        readonly int[][] requires;
        readonly int[] buildingTechnology;
        readonly int[] unitTechnology;

        // Per country.
        readonly bool[] researched;     // country * technologyCount + technology
        readonly int[] researchedCount;
        readonly int[] active;
        readonly double[] points;

        public Research(RuleSet rules, int countryCount)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.countryCount = Math.Max(0, countryCount);
            technologyCount = rules.technologies.Count;

            cost = new double[technologyCount];
            requires = new int[technologyCount][];
            for (int t = 0; t < technologyCount; t++)
            {
                Technology technology = rules.technologies[t];
                cost[t] = Math.Max(0, technology.cost);

                string[] ids = technology.requires ?? Array.Empty<string>();
                requires[t] = new int[ids.Length];
                for (int i = 0; i < ids.Length; i++) requires[t][i] = rules.IndexOfTechnology(ids[i]);
            }

            buildingTechnology = new int[rules.buildings.Count];
            for (int b = 0; b < buildingTechnology.Length; b++)
            {
                buildingTechnology[b] = rules.IndexOfTechnology(rules.buildings[b].technology);
            }

            unitTechnology = new int[rules.units.Count];
            for (int u = 0; u < unitTechnology.Length; u++)
            {
                unitTechnology[u] = rules.IndexOfTechnology(rules.units[u].technology);
            }

            researched = new bool[this.countryCount * technologyCount];
            researchedCount = new int[this.countryCount];
            points = new double[this.countryCount];
            active = new int[this.countryCount];
            for (int c = 0; c < active.Length; c++) active[c] = -1;
        }

        public RuleSet Rules => rules;
        public int TechnologyCount => technologyCount;

        /// <summary>Raised with a country and a technology when the country finishes researching it.</summary>
        public event Action<int, int> Completed;

        public bool IsResearched(int country, int technology)
        {
            return IsCountry(country) && IsTechnology(technology) && researched[country * technologyCount + technology];
        }

        public int ResearchedCount(int country) => IsCountry(country) ? researchedCount[country] : 0;

        /// <summary>The technology a country is working on, or -1.</summary>
        public int ActiveOf(int country) => IsCountry(country) ? active[country] : -1;

        /// <summary>The points a country has towards its project, or saved for the next one.</summary>
        public double PointsOf(int country) => IsCountry(country) ? points[country] : 0;

        public double CostOf(int technology) => IsTechnology(technology) ? cost[technology] : 0;

        /// <summary>Whether a country could start on a technology: it hasn't got it, and has everything it builds on.</summary>
        public bool IsAvailable(int country, int technology)
        {
            return IsCountry(country) && IsTechnology(technology) &&
                   !researched[country * technologyCount + technology] &&
                   MissingFor(country, technology) < 0;
        }

        /// <summary>The first technology a country still needs before it can start on this one, or -1.</summary>
        public int MissingFor(int country, int technology)
        {
            if (!IsCountry(country) || !IsTechnology(technology)) return -1;

            foreach (int required in requires[technology])
            {
                if (required >= 0 && !researched[country * technologyCount + required]) return required;
            }

            return -1;
        }

        /// <summary>Whether a country knows how to put up a building. Some need no research at all.</summary>
        public bool HasUnlocked(int country, int building)
        {
            if (!IsCountry(country) || building < 0 || building >= buildingTechnology.Length) return false;

            int technology = buildingTechnology[building];
            return technology < 0 || researched[country * technologyCount + technology];
        }

        /// <summary>Whether a country knows how to raise a kind of unit. Some need no research at all.</summary>
        public bool HasUnlockedUnit(int country, int unit)
        {
            if (!IsCountry(country) || unit < 0 || unit >= unitTechnology.Length) return false;

            int technology = unitTechnology[unit];
            return technology < 0 || researched[country * technologyCount + technology];
        }

        /// <summary>
        /// Sets a country to work on a technology, in place of whatever it was working on. If it has
        /// enough points saved, the technology is researched there and then.
        /// </summary>
        public bool Start(int country, int technology)
        {
            if (!IsAvailable(country, technology)) return false;

            active[country] = technology;
            FinishIfPaidFor(country);
            return true;
        }

        /// <summary>
        /// Gives a country research points. With no project to spend them on they are saved, but
        /// never past <paramref name="idleLimit"/>.
        /// </summary>
        public void Add(int country, double amount, double idleLimit = double.PositiveInfinity)
        {
            if (!IsCountry(country) || !(amount > 0)) return;

            if (active[country] < 0)
            {
                if (points[country] < idleLimit) points[country] = Math.Min(idleLimit, points[country] + amount);
                return;
            }

            points[country] += amount;
            FinishIfPaidFor(country);
        }

        /// <summary>
        /// What a country knows on the first day: the points are spent on technologies in the order
        /// they are listed, for as long as they last. Nothing is announced, and what is left is saved.
        /// </summary>
        public void GiveHeadStart(int country, double amount)
        {
            if (!IsCountry(country) || !(amount > 0)) return;

            points[country] += amount;

            bool progress = true;
            while (progress)
            {
                progress = false;
                for (int t = 0; t < technologyCount; t++)
                {
                    if (points[country] < cost[t] || !IsAvailable(country, t)) continue;

                    points[country] -= cost[t];
                    MarkResearched(country, t);
                    progress = true;
                }
            }
        }

        bool IsCountry(int country) => country >= 0 && country < countryCount;

        bool IsTechnology(int technology) => technology >= 0 && technology < technologyCount;

        void MarkResearched(int country, int technology)
        {
            researched[country * technologyCount + technology] = true;
            researchedCount[country]++;
            if (active[country] == technology) active[country] = -1;
        }

        void FinishIfPaidFor(int country)
        {
            int technology = active[country];
            if (technology < 0 || points[country] + 1e-9 < cost[technology]) return;

            points[country] = Math.Max(0, points[country] - cost[technology]);
            MarkResearched(country, technology);
            Completed?.Invoke(country, technology);
        }
    }
}
