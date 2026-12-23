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
    /// Money and men also raise military units (see <see cref="Forces"/>), and money keeps them: every
    /// unit that has finished training is paid for each month, out of the treasury, before anything
    /// else can be bought with it. A soldier's pay follows what his country produces per head, so the
    /// same division costs a rich country far more than a poor one. A country that can't pay in full
    /// pays what it has, and its units lose readiness.
    ///
    /// Countries also need resources (see <see cref="Trade"/>): grain, oil, metals and rare earths.
    /// What a country doesn't make it buys from those with some to spare, and what it goes without
    /// costs it part of its income, its units' readiness, its pace of building or its research.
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
        readonly Forces forces;
        readonly Diplomacy diplomacy;
        readonly Fronts fronts;
        readonly WarAi warAi;
        readonly Trade trade;

        // Per country: what it has...
        readonly double[] treasury;
        readonly double[] manpower;
        readonly double[] paidShare;    // how much of last month's upkeep it paid, from 0 to 1
        readonly double[] owed;         // this month's upkeep, while the month is being worked out
        readonly double[] kept;         // how ready its units can be kept this month: paid for, and fuelled
        readonly List<int> newlyShort = new List<int>();
        readonly List<int> homes = new List<int>();     // where a standing army is put, a country at a time
        readonly Comparison<int> byPeople;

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
        /// <param name="resources">What each province yields. Without it nothing is needed, and there is no trade.</param>
        public WorldEconomy(IReadOnlyList<ProvinceDefinition> provinces, Territory territory, EconomySettings settings = null, RuleSet rules = null,
            ResourceMap resources = null)
        {
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            byPeople = MorePeopleFirst;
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
            paidShare = new double[countries];
            owed = new double[countries];
            kept = new double[countries];
            population = new long[countries];
            output = new double[countries];
            income = new double[countries];
            manpowerCap = new long[countries];
            researchRate = new double[countries];

            research = new Research(this.rules, countries);
            infrastructure = new Infrastructure(this.rules, provinces, territory);
            forces = new Forces(this.rules, provinces, territory, infrastructure, this.settings);
            diplomacy = new Diplomacy(countries);
            fronts = new Fronts(provinces, territory, forces, diplomacy, infrastructure, this.settings);
            warAi = new WarAi(provinces, territory, diplomacy, fronts, this.settings);
            trade = new Trade(this.rules, provinces, territory, infrastructure, forces, diplomacy, resources, this.settings,
                country => PopulationOf(country), country => OutputOf(country));
            if (trade.Active) infrastructure.CountryPace = country => trade.FactorOf(country, ShortageEffect.BuildSpeed);

            UpdateTotals();
            for (int c = 0; c < countries; c++)
            {
                paidShare[c] = 1;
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

        /// <summary>Every country's military units. Raise one with <see cref="TryRaise"/>, which also takes the money and the men.</summary>
        public Forces Forces => forces;

        /// <summary>Who is at war with whom.</summary>
        public Diplomacy Diplomacy => diplomacy;

        /// <summary>Every country's front lines, and the fighting along them.</summary>
        public Fronts Fronts => fronts;

        /// <summary>What every country makes, needs, buys and sells, and the routes it does it by.</summary>
        public Trade Trade => trade;

        /// <summary>
        /// Opens the routes the world starts with, and works out what they carry. No money moves.
        /// Call it once before the first day, and again after anything that changes what countries need.
        /// </summary>
        public void SettleTrade()
        {
            if (!trade.Active) return;

            trade.Settle();
            Changed?.Invoke();
        }

        /// <summary>
        /// The country a person is playing, or -1. Every other country that finds itself at war
        /// draws its own fronts and gives its own orders.
        /// </summary>
        public int PlayerCountry
        {
            get => warAi.Player;
            set => warAi.Player = value;
        }

        /// <summary>Raised when anything here changes: a month's income arrives, or something is bought, built, researched or raised.</summary>
        public event Action Changed;

        /// <summary>
        /// Raised with a country in the month it first fails to pay its units in full. It isn't raised
        /// again until the country has paid in full and then fallen short once more.
        /// </summary>
        public event Action<int> UpkeepShort;

        public int MonthsPassed { get; private set; }

        public int DaysPassed { get; private set; }

        /// <summary>Lets go of the map. Call this when the game this belonged to is over.</summary>
        public void Dispose()
        {
            fronts.Dispose();
            trade.Dispose();
            infrastructure.Dispose();
        }

        // ---- Countries ----

        /// <summary>The people living in the provinces a country holds.</summary>
        public long PopulationOf(int country) => IsCountry(country) ? Totals(population)[country] : 0;

        /// <summary>The yearly output of the provinces a country holds: its GDP.</summary>
        public double OutputOf(int country) => IsCountry(country) ? Totals(output)[country] : 0;

        /// <summary>What a country takes in over a year.</summary>
        public double IncomeOf(int country) => IsCountry(country) ? Totals(income)[country] : 0;

        /// <summary>What a country takes in each month: a twelfth of its yearly income, less whatever a shortage of food costs it.</summary>
        public double MonthlyIncomeOf(int country) => IncomeOf(country) / 12 * trade.FactorOf(country, ShortageEffect.Income);

        /// <summary>The money a country has in hand.</summary>
        public double TreasuryOf(int country) => IsCountry(country) ? treasury[country] : 0;

        /// <summary>The men a country can call on right now.</summary>
        public long ManpowerOf(int country) => IsCountry(country) ? (long)Math.Floor(manpower[country] + 1e-6) : 0;

        /// <summary>The number its manpower recovers to: those of its people who can serve, less those already serving.</summary>
        public long ManpowerCapOf(int country)
        {
            return IsCountry(country) ? Math.Max(0, Totals(manpowerCap)[country] - forces.MenOf(country)) : 0;
        }

        /// <summary>The research points a country makes each month, less whatever a shortage of materials costs it.</summary>
        public double ResearchRateOf(int country)
        {
            return IsCountry(country) ? Totals(researchRate)[country] * trade.FactorOf(country, ShortageEffect.Research) : 0;
        }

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

        // ---- Forces ----

        /// <summary>
        /// What one soldier costs a country each month, pay and keep together. It follows what the
        /// country produces per head, so it rises as the country grows richer.
        /// </summary>
        public double SoldierPayOf(int country)
        {
            if (!IsCountry(country)) return 0;

            UpdateTotals();
            if (population[country] <= 0) return 0;
            return Math.Max(0, settings.soldierPay) * output[country] / population[country] / 12;
        }

        /// <summary>What a kind of unit costs a country each month once it is ready: its equipment's running costs and its men's pay.</summary>
        public double UpkeepOfType(int country, int type)
        {
            if (!IsCountry(country) || !IsUnitType(type)) return 0;

            UnitType unit = rules.units[type];
            return unit.upkeep + unit.men * SoldierPayOf(country);
        }

        /// <summary>What a unit costs this month: nothing while it trains, a fraction while it is on leave.</summary>
        public double UpkeepOf(MilitaryUnit unit)
        {
            if (unit == null) return 0;

            switch (unit.Status)
            {
                case UnitStatus.Active: return UpkeepOfType(unit.Country, unit.Type);
                case UnitStatus.OnLeave: return UpkeepOfType(unit.Country, unit.Type) * Math.Min(1, Math.Max(0, settings.leaveUpkeep));
                default: return 0;
            }
        }

        /// <summary>What all a country's units cost it this month.</summary>
        public double UpkeepOf(int country)
        {
            if (!IsCountry(country)) return 0;

            double total = 0;
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (unit.Country == country) total += UpkeepOf(unit);
            }

            return total;
        }

        /// <summary>What a country has left of a month's income once its units are paid. Below nothing, it is living off its treasury.</summary>
        public double MonthlyBalanceOf(int country)
        {
            return IsCountry(country) ? MonthlyIncomeOf(country) - UpkeepOf(country) + trade.BalanceOf(country) : 0;
        }

        /// <summary>The share of its upkeep a country paid last month, from 0 to 1.</summary>
        public double PaidShareOf(int country) => IsCountry(country) ? paidShare[country] : 1;

        /// <summary>What it costs a country to raise a kind of unit: its equipment, and its men's pay for as long as they train.</summary>
        public double RaiseCostOf(int country, int type)
        {
            if (!IsCountry(country) || !IsUnitType(type)) return 0;

            UnitType unit = rules.units[type];
            return unit.cost + Math.Max(1, unit.months) * unit.men * SoldierPayOf(country);
        }

        /// <summary>
        /// What, if anything, stops a country raising a kind of unit in a province. Of several reasons
        /// it gives the one that will last longest: no research before no room at its bases, no room
        /// before no men, no men before no money.
        /// </summary>
        public RaiseBlock CheckRaise(int country, int province, int type)
        {
            RaiseBlock block = forces.Check(country, province, type);
            if (block == RaiseBlock.NotHeld || block == RaiseBlock.Occupied || block == RaiseBlock.NeedsCoast) return block;
            if (!research.HasUnlockedUnit(country, type)) return RaiseBlock.NotResearched;
            if (block != RaiseBlock.None) return block;

            if (ManpowerOf(country) < rules.units[type].men) return RaiseBlock.NoManpower;
            return CanAfford(country, RaiseCostOf(country, type)) ? RaiseBlock.None : RaiseBlock.CannotAfford;
        }

        /// <summary>
        /// Pays for a unit, takes its men from the country's manpower and starts its training in a
        /// province the country owns. The price covers the training, so the unit costs nothing more
        /// until it is ready.
        /// </summary>
        /// <returns>The new unit, or null if it couldn't be raised.</returns>
        public MilitaryUnit TryRaise(int country, int province, int type)
        {
            if (CheckRaise(country, province, type) != RaiseBlock.None) return null;

            double cost = RaiseCostOf(country, type);
            MilitaryUnit unit = forces.Begin(country, province, type);
            if (unit == null) return null;

            Take(country, cost, rules.units[type].men);
            Changed?.Invoke();
            return unit;
        }

        /// <summary>Sends a unit on leave, which cuts its upkeep and runs its readiness down, or calls it back.</summary>
        public bool SetLeave(MilitaryUnit unit, bool onLeave)
        {
            if (!forces.SetLeave(unit, onLeave)) return false;

            Changed?.Invoke();
            return true;
        }

        /// <summary>Breaks a unit up for good. Its men go back to the country's manpower; the money spent on it is gone.</summary>
        public bool Disband(MilitaryUnit unit)
        {
            if (unit == null) return false;

            int country = unit.Country, type = unit.Type;
            if (!forces.Disband(unit)) return false;

            if (IsCountry(country) && IsUnitType(type)) manpower[country] += Math.Max(0, rules.units[type].men);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Gives every country the army it had before the game began: the strongest it has room for
        /// and can keep on a share of its income, spread over its provinces, ready and at full
        /// readiness. They cost nothing to raise, and their men are already serving.
        /// </summary>
        /// <returns>How many units were mustered.</returns>
        public int MusterStandingArmies()
        {
            UpdateTotals();

            int mustered = 0;
            for (int c = 0; c < treasury.Length; c++) mustered += MusterFor(c);

            if (mustered > 0) Changed?.Invoke();
            return mustered;
        }

        int MusterFor(int country)
        {
            // One to a province that is the country's own, the most populous first, and round them
            // again if it has more units than provinces.
            homes.Clear();
            foreach (int province in territory.ProvincesOf(country))
            {
                if (!territory.IsOccupied(province)) homes.Add(province);
            }

            if (homes.Count == 0) return 0;
            homes.Sort(byPeople);

            // What it earns or spends on trade counts: an oil state keeps a bigger army than its
            // output alone would pay for, though never more than twice as big.
            double takings = MonthlyIncomeOf(country);
            double means = Math.Max(0, takings + Math.Min(takings, trade.BalanceOf(country)));
            double budget = means * Math.Max(0, settings.standingArmyBudget) - UpkeepOf(country);
            int count = 0;
            while (true)
            {
                int slots = (int)Math.Floor(forces.CapacityOf(country, Service.Army) + 1e-9) - forces.CountOf(country, Service.Army);
                if (slots <= 0) break;

                // As many of one kind as makes the strongest army out of the room, the money and the men
                // there are. What is left over goes round again, on something cheaper.
                int type = StandingUnit(country, homes[count % homes.Count], slots, budget, out int number);
                if (type < 0) break;

                int before = count;
                for (int i = 0; i < number; i++)
                {
                    if (forces.Muster(country, homes[count % homes.Count], type) == null) break;

                    manpower[country] = Math.Max(0, manpower[country] - rules.units[type].men);
                    budget -= UpkeepOfType(country, type);
                    count++;
                }

                if (count - before < number) break;
            }

            return count;
        }

        /// <summary>The more populous province first, and the earlier of two alike.</summary>
        int MorePeopleFirst(int a, int b)
        {
            int order = provinces[b].population.CompareTo(provinces[a].population);
            return order != 0 ? order : a.CompareTo(b);
        }

        /// <summary>
        /// The kind of army unit a country would muster, and how many: whichever kind it knows adds up
        /// to the most power within the room, the monthly upkeep and the men it has, and the cheaper
        /// of two that add up alike.
        /// </summary>
        /// <returns>The kind, or -1 if it can keep none.</returns>
        int StandingUnit(int country, int home, int slots, double limit, out int number)
        {
            int best = -1;
            double bestPower = 0, bestUpkeep = 0;
            number = 0;
            for (int type = 0; type < rules.units.Count; type++)
            {
                UnitType unit = rules.units[type];
                if (unit.service != Service.Army || !research.HasUnlockedUnit(country, type)) continue;
                if (forces.Check(country, home, type) != RaiseBlock.None) continue;

                double upkeep = UpkeepOfType(country, type);
                double fit = slots;
                if (upkeep > 0) fit = Math.Min(fit, Math.Floor((limit + 1e-9) / upkeep));
                if (unit.men > 0) fit = Math.Min(fit, Math.Floor((manpower[country] + 1e-6) / unit.men));
                if (!(fit >= 1)) continue;

                double power = fit * unit.power, cost = fit * upkeep;
                if (best >= 0 && (power < bestPower || (power == bestPower && cost >= bestUpkeep))) continue;

                best = type;
                number = (int)fit;
                bestPower = power;
                bestUpkeep = cost;
            }

            return best;
        }

        // ---- Time ----

        /// <summary>
        /// A day goes by: countries nobody is playing give their fronts their orders, units march,
        /// fronts fight, and the men lost come out of their countries' manpower.
        /// </summary>
        public void AdvanceDay()
        {
            warAi.AdvanceDay();
            fronts.AdvanceDay();

            if (fronts.FoughtToday)
            {
                for (int c = 0; c < manpower.Length; c++)
                {
                    double lost = fronts.LossesToday(c);
                    if (lost > 0) manpower[c] = Math.Max(0, manpower[c] - lost);
                }
            }

            DaysPassed++;
        }

        /// <summary>
        /// A month goes by: every country banks its income and pays its units, buys what it is short
        /// of from those with some to spare, its manpower recovers a little, its research moves on,
        /// a month's work is done on everything being built, and units train or gain and lose readiness.
        /// </summary>
        public void AdvanceMonth()
        {
            UpdateTotals();

            Array.Clear(owed, 0, owed.Length);
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (IsCountry(unit.Country)) owed[unit.Country] += UpkeepOf(unit);
            }

            int recovery = Math.Max(1, settings.manpowerRecoveryMonths);
            int bankMonths = Math.Max(0, settings.researchBankMonths);
            newlyShort.Clear();
            for (int c = 0; c < treasury.Length; c++)
            {
                // What it went short of last month is felt in what it takes in this month.
                treasury[c] += income[c] / 12 * trade.FactorOf(c, ShortageEffect.Income);

                // Units are paid first, with whatever there is.
                bool wasShort = paidShare[c] < 1;
                if (treasury[c] + 1e-9 * Math.Max(1, owed[c]) >= owed[c])
                {
                    treasury[c] = Math.Max(0, treasury[c] - owed[c]);
                    paidShare[c] = 1;
                }
                else
                {
                    paidShare[c] = Math.Max(0, treasury[c] / owed[c]);
                    treasury[c] = 0;
                    if (!wasShort) newlyShort.Add(c);
                }
            }

            // Then trade, with what is left: a country that can't pay its units can't buy fuel for them either.
            trade.AdvanceMonth(treasury);

            for (int c = 0; c < treasury.Length; c++)
            {
                kept[c] = Math.Min(paidShare[c], trade.FactorOf(c, ShortageEffect.Readiness));

                // Men who are serving aren't waiting to be called up.
                double most = Math.Max(0, manpowerCap[c] - forces.MenOf(c));
                if (manpower[c] < most)
                {
                    manpower[c] = Math.Min(most, manpower[c] + (double)manpowerCap[c] / recovery);
                }

                double rate = researchRate[c] * trade.FactorOf(c, ShortageEffect.Research);
                research.Add(c, rate, rate * bankMonths);
            }

            // Last, so that what is finished this month starts paying, and costing, next month.
            infrastructure.AdvanceMonth();
            forces.AdvanceMonth(kept);

            MonthsPassed++;
            for (int i = 0; i < newlyShort.Count; i++) UpkeepShort?.Invoke(newlyShort[i]);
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

        bool IsUnitType(int type) => type >= 0 && type < rules.units.Count;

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
