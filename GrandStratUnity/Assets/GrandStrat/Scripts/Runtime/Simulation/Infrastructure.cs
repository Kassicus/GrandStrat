using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>Why a country can't put up a building in a province.</summary>
    public enum BuildBlock
    {
        None,

        /// <summary>The country doesn't hold the province, or there is no such province or building.</summary>
        NotHeld,
        NeedsCoast,
        NotResearched,
        AtMaxLevel,

        /// <summary>The province is already building something.</summary>
        Busy,

        /// <summary>The country has as many of these as it is allowed.</summary>
        CountryLimit,
        CannotAfford,
    }

    /// <summary>
    /// What stands in every province, and what is being built there.
    ///
    /// A province builds one thing at a time, and a building does nothing until it is finished.
    /// Buildings belong to the land: whoever takes a province takes what stands in it, though
    /// whatever was half built is lost.
    ///
    /// This knows nothing of money or research. <see cref="WorldEconomy"/> asks for both before it
    /// lets anything be built.
    /// </summary>
    public sealed class Infrastructure : IDisposable
    {
        /// <summary>How much output, in millions of dollars, earns one point from <see cref="EffectKind.ResearchPerOutput"/>.</summary>
        public const double OutputPerResearchPoint = 100000;

        readonly RuleSet rules;
        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly int provinceCount;
        readonly int buildingCount;

        // Per province.
        readonly int[] levels;      // province * buildingCount + building
        readonly int[] built;       // how many kinds of building stand there
        readonly int[] site;        // the building going up, or -1
        readonly double[] work;     // months of work done on it

        readonly List<int> finished = new List<int>();

        public Infrastructure(RuleSet rules, IReadOnlyList<ProvinceDefinition> provinces, Territory territory)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            if (provinces.Count != territory.ProvinceCount)
            {
                throw new ArgumentException(
                    $"There are {provinces.Count} provinces but the map has {territory.ProvinceCount}.", nameof(provinces));
            }

            provinceCount = provinces.Count;
            buildingCount = rules.buildings.Count;
            levels = new int[provinceCount * buildingCount];
            built = new int[provinceCount];
            work = new double[provinceCount];
            site = new int[provinceCount];
            for (int p = 0; p < provinceCount; p++) site[p] = -1;

            territory.OwnerChanged += OnOwnerChanged;
        }

        public RuleSet Rules => rules;
        public int BuildingCount => buildingCount;

        /// <summary>Goes up whenever something is started, finished or lost.</summary>
        public int Version { get; private set; }

        /// <summary>Raised with a province and a building when the building is finished.</summary>
        public event Action<int, int> Completed;

        /// <summary>Stops listening to the map. Call this when the game it belonged to is over.</summary>
        public void Dispose()
        {
            territory.OwnerChanged -= OnOwnerChanged;
        }

        // ---- What stands ----

        public int LevelOf(int province, int building)
        {
            return IsProvince(province) && IsBuilding(building) ? levels[province * buildingCount + building] : 0;
        }

        /// <summary>Whether anything at all stands in a province.</summary>
        public bool HasAny(int province) => IsProvince(province) && built[province] > 0;

        /// <summary>What a province's buildings add up to, for one kind of effect.</summary>
        public double EffectOfProvince(EffectKind kind, int province)
        {
            if (!HasAny(province)) return 0;

            double total = 0;
            int first = province * buildingCount;
            for (int b = 0; b < buildingCount; b++)
            {
                int level = levels[first + b];
                if (level == 0) continue;

                foreach (BuildingEffect effect in rules.buildings[b].effects)
                {
                    if (effect.kind == kind) total += effect.amount * level;
                }
            }

            return total;
        }

        /// <summary>The research points a province's buildings make each month.</summary>
        public double ResearchOfProvince(int province)
        {
            if (!HasAny(province)) return 0;

            return EffectOfProvince(EffectKind.Research, province) +
                   EffectOfProvince(EffectKind.ResearchPerOutput, province) * provinces[province].gdpMillionsUsd / OutputPerResearchPoint;
        }

        /// <summary>What the buildings in all the provinces a country holds add up to, for one kind of effect.</summary>
        public double EffectOf(EffectKind kind, int country)
        {
            if (!IsCountry(country)) return 0;

            double total = 0;
            foreach (int province in territory.ProvincesOf(country)) total += EffectOfProvince(kind, province);
            return total;
        }

        /// <summary>How many of a country's provinces have a building, or are putting one up.</summary>
        public int CountOf(int country, int building)
        {
            if (!IsCountry(country) || !IsBuilding(building)) return 0;

            int count = 0;
            foreach (int province in territory.ProvincesOf(country))
            {
                if (levels[province * buildingCount + building] > 0 || site[province] == building) count++;
            }

            return count;
        }

        // ---- What is being built ----

        /// <summary>The building going up in a province, or -1.</summary>
        public int BuildingIn(int province) => IsProvince(province) ? site[province] : -1;

        /// <summary>How far along it is, from 0 to 1.</summary>
        public double ProgressIn(int province)
        {
            if (!IsProvince(province) || site[province] < 0) return 0;
            return Math.Min(1, work[province] / MonthsOf(province, site[province]));
        }

        /// <summary>How many more months it needs, at the speed the province builds.</summary>
        public int MonthsLeftIn(int province)
        {
            if (!IsProvince(province) || site[province] < 0) return 0;

            double left = MonthsOf(province, site[province]) - work[province];
            return Math.Max(1, (int)Math.Ceiling(left / SpeedOf(province) - 1e-9));
        }

        /// <summary>
        /// If set, the share of its usual pace that everything a country builds goes up at, from 0
        /// to 1. The economy sets it, for countries short of what building takes.
        /// </summary>
        public Func<int, double> CountryPace { get; set; }

        /// <summary>
        /// How many months of work a province does in a month: one, more with roads and rails, and
        /// less when whoever holds it is short of what building takes.
        /// </summary>
        public double SpeedOf(int province)
        {
            double speed = 1 + Math.Max(0, EffectOfProvince(EffectKind.BuildSpeed, province)) / 100;
            if (CountryPace == null || !IsProvince(province)) return speed;

            double pace = CountryPace(territory.OwnerOf(province));
            return speed * Math.Min(1, Math.Max(0.05, pace));
        }

        /// <summary>What the next level of a building costs in a province. Nothing, if there is no next level.</summary>
        public double CostOf(int province, int building)
        {
            if (!IsProvince(province) || !IsBuilding(building)) return 0;

            BuildingType type = rules.buildings[building];
            int level = levels[province * buildingCount + building];
            if (level >= type.maxLevel) return 0;

            return (type.cost + type.costShare * provinces[province].gdpMillionsUsd) * (level + 1);
        }

        /// <summary>How many months of work the next level of a building takes.</summary>
        public int MonthsOf(int province, int building)
        {
            if (!IsProvince(province) || !IsBuilding(building)) return 0;

            BuildingType type = rules.buildings[building];
            int level = levels[province * buildingCount + building];
            if (level >= type.maxLevel) return 0;

            return Math.Max(1, type.months) * (level + 1);
        }

        /// <summary>Whether a country can start a building in a province, leaving money and research aside.</summary>
        public BuildBlock Check(int country, int province, int building)
        {
            if (!IsCountry(country) || !IsProvince(province) || !IsBuilding(building)) return BuildBlock.NotHeld;
            if (territory.OwnerOf(province) != country) return BuildBlock.NotHeld;

            BuildingType type = rules.buildings[building];
            if (type.coastal && !provinces[province].coastal) return BuildBlock.NeedsCoast;

            int level = levels[province * buildingCount + building];
            if (level >= type.maxLevel) return BuildBlock.AtMaxLevel;
            if (site[province] >= 0) return BuildBlock.Busy;
            if (type.countryLimit > 0 && level == 0 && CountOf(country, building) >= type.countryLimit) return BuildBlock.CountryLimit;

            return BuildBlock.None;
        }

        /// <summary>Starts a building, if <see cref="Check"/> finds nothing against it.</summary>
        public bool Begin(int country, int province, int building)
        {
            if (Check(country, province, building) != BuildBlock.None) return false;

            site[province] = building;
            work[province] = 0;
            Version++;
            return true;
        }

        /// <summary>A month of work is done everywhere something is going up.</summary>
        public void AdvanceMonth()
        {
            finished.Clear();
            for (int p = 0; p < provinceCount; p++)
            {
                int building = site[p];
                if (building < 0) continue;

                work[p] += SpeedOf(p);
                if (work[p] + 1e-9 < MonthsOf(p, building)) continue;

                site[p] = -1;
                work[p] = 0;
                if (levels[p * buildingCount + building]++ == 0) built[p]++;
                Version++;
                finished.Add(p);
                finished.Add(building);
            }

            // Told only once everything has moved on, so that a listener may start the next thing.
            for (int i = 0; i < finished.Count; i += 2) Completed?.Invoke(finished[i], finished[i + 1]);
        }

        // ---- Internals ----

        bool IsProvince(int province) => province >= 0 && province < provinceCount;

        bool IsBuilding(int building) => building >= 0 && building < buildingCount;

        bool IsCountry(int country) => country >= 0 && country < territory.CountryCount;

        void OnOwnerChanged(int province, int previous, int current)
        {
            if (!IsProvince(province) || site[province] < 0) return;

            // Nobody finishes what the last holder started.
            site[province] = -1;
            work[province] = 0;
            Version++;
        }
    }
}
