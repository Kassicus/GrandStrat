using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// What every country earns from the provinces it holds, what it has to spend, and what it has
    /// spent it on.
    ///
    /// Provinces are where everything comes from. Each has people and a yearly output; whoever holds it
    /// takes a share of that output as income each month and can call up a share of its people, unless
    /// the province is occupied: occupied land pays less and its people don't serve. So taking a
    /// province moves its wealth from one country to another, and holding on to what was taken is
    /// worth less than owning it outright.
    ///
    /// Money buys buildings (see <see cref="Infrastructure"/>), which make a province worth more or
    /// give its holder somewhere to base its forces. Most need a technology first, and a country's
    /// research (see <see cref="Research"/>) moves at a pace set by its output and by what it has built.
    ///
    /// Money is in millions of US dollars throughout.
    /// </summary>
    public sealed class WorldEconomy : IDisposable
    {
        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly EconomySettings settings;
        readonly RuleSet rules;
        readonly Research research;
        readonly Infrastructure infrastructure;

        // Per country: what it has...
        readonly double[] treasury;
        readonly double[] manpower;

        // ...and what its provinces add up to, worked out again whenever land changes hands or something is built.
        readonly long[] population;
        readonly double[] output;
        readonly double[] income;
        readonly long[] manpowerCap;
        readonly double[] researchRate;
        int totalsVersion = -1;
        int builtVersion = -1;
        bool totalsStale = true;

        /// <param name="rules">What can be researched and built. The game's own rules when left out.</param>
        public WorldEconomy(IReadOnlyList<ProvinceDefinition> provinces, Territory territory, EconomySettings settings = null, RuleSet rules = null)
        {
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            if (provinces.Count != territory.ProvinceCount)
            {
                throw new ArgumentException(
                    $"There are {provinces.Count} provinces but the map has {territory.ProvinceCount}.", nameof(provinces));
            }

            this.settings = settings ?? new EconomySettings();
            this.rules = rules ?? DefaultRules.Create();

            int countries = territory.CountryCount;
            treasury = new double[countries];
            manpower = new double[countries];
            population = new long[countries];
            output = new double[countries];
            income = new double[countries];
            manpowerCap = new long[countries];
            researchRate = new double[countries];

            research = new Research(this.rules, countries);
            infrastructure = new Infrastructure(this.rules, provinces, territory);

            UpdateTotals();
            for (int c = 0; c < countries; c++)
            {
                treasury[c] = income[c] / 12 * this.settings.startingTreasuryMonths;
                manpower[c] = manpowerCap[c];
                research.GiveHeadStart(c, researchRate[c] * this.settings.headStartMonths);
            }
        }

        public Territory Territory => territory;
        public EconomySettings Settings => settings;
        public RuleSet Rules => rules;

        /// <summary>What each country knows and is working on. Start a project with <see cref="TryResearch"/>.</summary>
        public Research Research => research;

        /// <summary>What stands in each province. Build with <see cref="TryBuild"/>, which also takes the money.</summary>
        public Infrastructure Infrastructure => infrastructure;

        /// <summary>Raised when anything here changes: a month's income arrives, or something is bought, built or researched.</summary>
        public event Action Changed;

        public int MonthsPassed { get; private set; }

        /// <summary>Lets go of the map. Call this when the game this belonged to is over.</summary>
        public void Dispose()
        {
            infrastructure.Dispose();
        }

        // ---- Countries ----

        /// <summary>The people living in the provinces a country holds.</summary>
        public long PopulationOf(int country) => IsCountry(country) ? Totals(population)[country] : 0;

        /// <summary>The yearly output of the provinces a country holds: its GDP.</summary>
        public double OutputOf(int country) => IsCountry(country) ? Totals(output)[country] : 0;

        /// <summary>What a country takes in over a year.</summary>
        public double IncomeOf(int country) => IsCountry(country) ? Totals(income)[country] : 0;

        /// <summary>What a country takes in each month.</summary>
        public double MonthlyIncomeOf(int country) => IncomeOf(country) / 12;

        /// <summary>The money a country has in hand.</summary>
        public double TreasuryOf(int country) => IsCountry(country) ? treasury[country] : 0;

        /// <summary>The men a country can call on right now.</summary>
        public long ManpowerOf(int country) => IsCountry(country) ? (long)Math.Floor(manpower[country] + 1e-6) : 0;

        /// <summary>The number its manpower recovers to.</summary>
        public long ManpowerCapOf(int country) => IsCountry(country) ? Totals(manpowerCap)[country] : 0;

        /// <summary>The research points a country makes each month.</summary>
        public double ResearchRateOf(int country) => IsCountry(country) ? Totals(researchRate)[country] : 0;

        // ---- Provinces ----

        /// <summary>A province's yearly output, with what its buildings add.</summary>
        public double OutputOfProvince(int province)
        {
            if (!IsProvince(province)) return 0;

            double bonus = infrastructure.EffectOfProvince(EffectKind.Output, province) / 100;
            return provinces[province].gdpMillionsUsd * Math.Max(0, 1 + bonus);
        }

        /// <summary>What a province pays whoever holds it over a year.</summary>
        public double IncomeOfProvince(int province)
        {
            if (!IsProvince(province)) return 0;
            return OutputOfProvince(province) * YieldOf(province) * settings.budgetShare;
        }

        /// <summary>How many men a province adds to its holder's manpower. None while it is occupied.</summary>
        public long ManpowerOfProvince(int province)
        {
            if (!IsProvince(province) || territory.IsOccupied(province)) return 0;

            double bonus = infrastructure.EffectOfProvince(EffectKind.Manpower, province) / 100;
            return (long)Math.Round(provinces[province].population * settings.manpowerShare * Math.Max(0, 1 + bonus));
        }

        /// <summary>The research points a province's buildings give whoever holds it each month. Less while it is occupied.</summary>
        public double ResearchOfProvince(int province)
        {
            if (!IsProvince(province)) return 0;
            return infrastructure.ResearchOfProvince(province) * YieldOf(province);
        }

        // ---- Spending ----

        public bool CanAfford(int country, double money, long men = 0)
        {
            if (!IsCountry(country)) return false;
            return treasury[country] + 1e-9 * Math.Max(1, money) >= money && ManpowerOf(country) >= men;
        }

        /// <summary>Takes money and men from a country, if it has both. Nothing is taken otherwise.</summary>
        public bool TrySpend(int country, double money, long men = 0)
        {
            CheckAmounts(money, men);
            if (!CanAfford(country, money, men)) return false;

            Take(country, money, men);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Gives a country money and men: a refund, a gift, the spoils of something.</summary>
        public void Grant(int country, double money, long men = 0)
        {
            CheckAmounts(money, men);
            if (!IsCountry(country)) return;

            treasury[country] += money;
            manpower[country] += men;
            Changed?.Invoke();
        }

        /// <summary>
        /// What, if anything, stops a country putting up a building in a province. Of several reasons
        /// it gives the one that will last longest: no coast before no research, no research before
        /// no money.
        /// </summary>
        public BuildBlock CheckBuild(int country, int province, int building)
        {
            BuildBlock block = infrastructure.Check(country, province, building);
            if (block == BuildBlock.NotHeld || block == BuildBlock.NeedsCoast) return block;
            if (!research.HasUnlocked(country, building)) return BuildBlock.NotResearched;
            if (block != BuildBlock.None) return block;

            return CanAfford(country, infrastructure.CostOf(province, building)) ? BuildBlock.None : BuildBlock.CannotAfford;
        }

        /// <summary>
        /// Pays for the next level of a building and starts work on it. The whole price is paid now,
        /// and it isn't returned if the province is lost before the building is finished.
        /// </summary>
        public bool TryBuild(int country, int province, int building)
        {
            if (CheckBuild(country, province, building) != BuildBlock.None) return false;

            double cost = infrastructure.CostOf(province, building);
            if (!infrastructure.Begin(country, province, building)) return false;

            Take(country, cost, 0);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Sets a country to research a technology, in place of whatever it was working on.</summary>
        public bool TryResearch(int country, int technology)
        {
            if (!research.Start(country, technology)) return false;

            Changed?.Invoke();
            return true;
        }

        // ---- Time ----

        /// <summary>
        /// A month goes by: every country banks its income, its manpower recovers a little, its
        /// research moves on, and a month's work is done on everything being built.
        /// </summary>
        public void AdvanceMonth()
        {
            UpdateTotals();
            int recovery = Math.Max(1, settings.manpowerRecoveryMonths);
            int bankMonths = Math.Max(0, settings.researchBankMonths);
            for (int c = 0; c < treasury.Length; c++)
            {
                treasury[c] += income[c] / 12;
                if (manpower[c] < manpowerCap[c])
                {
                    manpower[c] = Math.Min(manpowerCap[c], manpower[c] + (double)manpowerCap[c] / recovery);
                }

                research.Add(c, researchRate[c], researchRate[c] * bankMonths);
            }

            // Last, so that what is finished this month starts paying next month.
            infrastructure.AdvanceMonth();

            MonthsPassed++;
            Changed?.Invoke();
        }

        /// <summary>Works the countries' totals out again. Call this after changing the settings mid-game.</summary>
        public void Refresh()
        {
            totalsStale = true;
            UpdateTotals();
            Changed?.Invoke();
        }

        // ---- Internals ----

        bool IsCountry(int country) => country >= 0 && country < treasury.Length;

        bool IsProvince(int province) => province >= 0 && province < provinces.Count;

        double YieldOf(int province) => territory.IsOccupied(province) ? settings.occupiedYield : 1;

        static void CheckAmounts(double money, long men)
        {
            if (!(money >= 0)) throw new ArgumentOutOfRangeException(nameof(money), money, "An amount of money can't be negative.");
            if (men < 0) throw new ArgumentOutOfRangeException(nameof(men), men, "A number of men can't be negative.");
        }

        void Take(int country, double money, long men)
        {
            treasury[country] = Math.Max(0, treasury[country] - money);
            manpower[country] = Math.Max(0, manpower[country] - men);
        }

        T[] Totals<T>(T[] totals)
        {
            UpdateTotals();
            return totals;
        }

        void UpdateTotals()
        {
            if (!totalsStale && totalsVersion == territory.Version && builtVersion == infrastructure.Version) return;

            Array.Clear(population, 0, population.Length);
            Array.Clear(output, 0, output.Length);
            Array.Clear(income, 0, income.Length);
            Array.Clear(manpowerCap, 0, manpowerCap.Length);
            Array.Clear(researchRate, 0, researchRate.Length);

            for (int p = 0; p < provinces.Count; p++)
            {
                int owner = territory.OwnerOf(p);
                if (!IsCountry(owner)) continue;

                population[owner] += provinces[p].population;
                output[owner] += OutputOfProvince(p);
                income[owner] += IncomeOfProvince(p);
                manpowerCap[owner] += ManpowerOfProvince(p);
                researchRate[owner] += ResearchOfProvince(p);     // the buildings' part; the rest is added below
            }

            for (int c = 0; c < researchRate.Length; c++)
            {
                if (territory.ProvincesOf(c).Count == 0)
                {
                    researchRate[c] = 0;
                    continue;
                }

                // What a country can put into research follows the output that reaches it, which for
                // occupied land is less than what the land produces. Income is that, times the budget share.
                double reaching = settings.budgetShare > 0 ? income[c] / settings.budgetShare : output[c];
                researchRate[c] += settings.researchBase + settings.researchPerRootBillion * Math.Sqrt(Math.Max(0, reaching) / 1000);
            }

            totalsVersion = territory.Version;
            builtVersion = infrastructure.Version;
            totalsStale = false;
        }
    }
}
