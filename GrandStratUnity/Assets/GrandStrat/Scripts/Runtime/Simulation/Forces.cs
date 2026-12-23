using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>Why a country can't raise a unit in a province.</summary>
    public enum RaiseBlock
    {
        None,

        /// <summary>The country doesn't hold the province, or there is no such province or unit.</summary>
        NotHeld,

        /// <summary>The country holds the province but took it from someone else. Units are raised at home.</summary>
        Occupied,
        NeedsCoast,
        NotResearched,

        /// <summary>The country's bases have no room for another unit of this service.</summary>
        NoCapacity,
        NoManpower,
        CannotAfford,
    }

    /// <summary>
    /// Every country's military units: where they are, and what state they are in.
    ///
    /// A unit is raised in a province its country owns, trains for some months, and is then ready.
    /// To stay ready it has to be paid for every month. A country can send a unit on leave, which
    /// cuts what it costs and lets its readiness run down; called back, it costs the full amount at
    /// once and takes longer to recover than it took to fade. A unit whose country can't pay goes
    /// the same way, as far as the shortfall.
    ///
    /// How many units a country can keep depends on its bases: each service has its own capacity.
    /// Only the army has any without building, and that grows with the country's own people, so a
    /// large country keeps a large army.
    ///
    /// This knows nothing of money, manpower or research. <see cref="WorldEconomy"/> asks for all
    /// three before it lets a unit be raised, and says each month how much of the upkeep was paid.
    /// </summary>
    public sealed class Forces
    {
        const int Services = 3;

        readonly RuleSet rules;
        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly Infrastructure infrastructure;
        readonly EconomySettings settings;
        readonly int provinceCount;
        readonly int countryCount;
        readonly int typeCount;

        readonly List<MilitaryUnit> units = new List<MilitaryUnit>();
        readonly List<MilitaryUnit>[] stationed;    // per province; null where there has never been a unit
        readonly int[] count;                       // country * Services + service
        readonly int[] raised;                      // country * typeCount + type: how many it has ever raised
        readonly long[] men;                        // per country
        readonly double[] ownPeople;                // per country: the people in the provinces it holds that are its own
        int peopleVersion = -1;                     // the territory's version when they were last counted
        readonly List<MilitaryUnit> finished = new List<MilitaryUnit>();
        int nextId = 1;

        public Forces(RuleSet rules, IReadOnlyList<ProvinceDefinition> provinces, Territory territory, Infrastructure infrastructure, EconomySettings settings = null)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            this.infrastructure = infrastructure ?? throw new ArgumentNullException(nameof(infrastructure));
            if (provinces.Count != territory.ProvinceCount)
            {
                throw new ArgumentException(
                    $"There are {provinces.Count} provinces but the map has {territory.ProvinceCount}.", nameof(provinces));
            }

            this.settings = settings ?? new EconomySettings();
            provinceCount = provinces.Count;
            countryCount = territory.CountryCount;
            typeCount = rules.units.Count;

            stationed = new List<MilitaryUnit>[provinceCount];
            count = new int[countryCount * Services];
            raised = new int[countryCount * typeCount];
            men = new long[countryCount];
            ownPeople = new double[countryCount];
        }

        public RuleSet Rules => rules;

        /// <summary>Every unit there is, in the order they were raised.</summary>
        public IReadOnlyList<MilitaryUnit> Units => units;

        /// <summary>Goes up whenever a unit is raised, changes state or is disbanded.</summary>
        public int Version { get; private set; }

        /// <summary>Raised with a unit when it finishes training.</summary>
        public event Action<MilitaryUnit> Ready;

        /// <summary>Raised with a unit when it is sent on leave, called back or disbanded.</summary>
        public event Action<MilitaryUnit> Changed;

        // ---- What there is ----

        /// <summary>The units stationed in a province, whoever they belong to.</summary>
        public IReadOnlyList<MilitaryUnit> UnitsIn(int province)
        {
            if (!IsProvince(province) || stationed[province] == null) return Array.Empty<MilitaryUnit>();
            return stationed[province];
        }

        /// <summary>How many units a country has, counting those still training.</summary>
        public int CountOf(int country)
        {
            if (!IsCountry(country)) return 0;

            int total = 0;
            for (int s = 0; s < Services; s++) total += count[country * Services + s];
            return total;
        }

        /// <summary>How many units of one service a country has, counting those still training.</summary>
        public int CountOf(int country, Service service)
        {
            return IsCountry(country) && IsService(service) ? count[country * Services + (int)service] : 0;
        }

        /// <summary>
        /// How many units of a service a country can keep. The navy and the air force have the room
        /// their bases make. The army has that and the room its people make without a base.
        /// </summary>
        public double CapacityOf(int country, Service service)
        {
            if (!IsCountry(country)) return 0;

            switch (service)
            {
                case Service.Army: return ArmyRoomWithoutBases(country) + infrastructure.EffectOf(EffectKind.ArmyCapacity, country);
                case Service.Navy: return infrastructure.EffectOf(EffectKind.NavalCapacity, country);
                case Service.AirForce: return infrastructure.EffectOf(EffectKind.AirCapacity, country);
                default: return 0;
            }
        }

        /// <summary>
        /// The army units a country can keep before it builds a base: a few however small it is, and
        /// more for the square root of its own people. A part of a unit is no unit.
        /// </summary>
        public double ArmyRoomWithoutBases(int country)
        {
            if (!IsCountry(country)) return 0;

            double millions = OwnPeopleOf(country) / 1e6;
            double room = Math.Max(0, settings.armyCapacity) + Math.Max(0, settings.armyCapacityPerRootMillion) * Math.Sqrt(millions);
            return Math.Floor(room + 1e-9);
        }

        /// <summary>The people in the provinces a country holds that were its own from the start. Those it occupies do not serve.</summary>
        double OwnPeopleOf(int country)
        {
            if (peopleVersion != territory.Version)
            {
                Array.Clear(ownPeople, 0, ownPeople.Length);
                for (int p = 0; p < provinceCount; p++)
                {
                    int owner = territory.OwnerOf(p);
                    if (IsCountry(owner) && !territory.IsOccupied(p)) ownPeople[owner] += Math.Max(0, provinces[p].population);
                }

                peopleVersion = territory.Version;
            }

            return ownPeople[country];
        }

        /// <summary>The men serving in a country's units.</summary>
        public long MenOf(int country) => IsCountry(country) ? men[country] : 0;

        /// <summary>How hard a unit would fight today: what its kind can do, times its readiness.</summary>
        public double PowerOf(MilitaryUnit unit)
        {
            if (unit == null || unit.Status == UnitStatus.Training || unit.Status == UnitStatus.Disbanded) return 0;
            return rules.units[unit.Type].power * unit.Readiness;
        }

        /// <summary>What all a country's units add up to.</summary>
        public double PowerOf(int country)
        {
            if (!IsCountry(country)) return 0;

            double total = 0;
            foreach (MilitaryUnit unit in units)
            {
                if (unit.Country == country) total += PowerOf(unit);
            }

            return total;
        }

        /// <summary>What a country's army adds up to: the units that can hold a front, as ready as they are today.</summary>
        public double ArmyPowerOf(int country)
        {
            if (!IsCountry(country)) return 0;

            double total = 0;
            foreach (MilitaryUnit unit in units)
            {
                if (unit.Country == country && IsArmy(unit)) total += PowerOf(unit);
            }

            return total;
        }

        /// <summary>A unit's name: "3rd Infantry Division".</summary>
        public string NameOf(MilitaryUnit unit)
        {
            if (unit == null || unit.Type < 0 || unit.Type >= typeCount) return string.Empty;
            return Ordinal(unit.Number) + " " + TitleCase(rules.units[unit.Type].name);
        }

        /// <summary>A number as it is said in a name: 1st, 2nd, 3rd, 11th, 21st.</summary>
        public static string Ordinal(int number)
        {
            int tens = Math.Abs(number) % 100, ones = Math.Abs(number) % 10;
            string ending = tens >= 11 && tens <= 13 ? "th" : ones == 1 ? "st" : ones == 2 ? "nd" : ones == 3 ? "rd" : "th";
            return number.ToString(CultureInfo.InvariantCulture) + ending;
        }

        // ---- Raising, leave and disbanding ----

        /// <summary>Whether a country can raise a kind of unit in a province, leaving money, men and research aside.</summary>
        public RaiseBlock Check(int country, int province, int type)
        {
            if (!IsCountry(country) || !IsProvince(province) || !IsType(type)) return RaiseBlock.NotHeld;
            if (territory.OwnerOf(province) != country) return RaiseBlock.NotHeld;
            if (territory.IsOccupied(province)) return RaiseBlock.Occupied;

            UnitType unit = rules.units[type];
            if (unit.coastal && !provinces[province].coastal) return RaiseBlock.NeedsCoast;
            if (!IsService(unit.service)) return RaiseBlock.NoCapacity;
            if (CountOf(country, unit.service) + 1 > CapacityOf(country, unit.service) + 1e-9) return RaiseBlock.NoCapacity;

            return RaiseBlock.None;
        }

        /// <summary>Raises a unit, if <see cref="Check"/> finds nothing against it. It starts by training.</summary>
        /// <returns>The new unit, or null.</returns>
        public MilitaryUnit Begin(int country, int province, int type)
        {
            if (Check(country, province, type) != RaiseBlock.None) return null;

            UnitType kind = rules.units[type];
            int number = ++raised[country * typeCount + type];
            var unit = new MilitaryUnit(nextId++, type, country, province, number, Math.Max(1, kind.months));

            units.Add(unit);
            (stationed[province] ?? (stationed[province] = new List<MilitaryUnit>())).Add(unit);
            count[country * Services + (int)kind.service]++;
            men[country] += Math.Max(0, kind.men);
            Version++;
            return unit;
        }

        /// <summary>
        /// Puts a unit in the field that is ready at once: an army that was there before the game began.
        /// It needs what <see cref="Check"/> asks of any unit.
        /// </summary>
        /// <returns>The new unit, or null.</returns>
        public MilitaryUnit Muster(int country, int province, int type)
        {
            MilitaryUnit unit = Begin(country, province, type);
            if (unit == null) return null;

            unit.MonthsLeft = 0;
            unit.Status = UnitStatus.Active;
            unit.Readiness = 1;
            return unit;
        }

        /// <summary>Moves a unit to another province.</summary>
        internal void Relocate(MilitaryUnit unit, int province)
        {
            if (unit == null || !IsProvince(province) || unit.Province == province || unit.Status == UnitStatus.Disbanded) return;

            if (IsProvince(unit.Province)) stationed[unit.Province]?.Remove(unit);
            (stationed[province] ?? (stationed[province] = new List<MilitaryUnit>())).Add(unit);
            unit.Province = province;
            Version++;
        }

        /// <summary>Takes readiness off a unit that has been fighting, down to the lowest a unit can have.</summary>
        /// <returns>How much it lost.</returns>
        internal double Wear(MilitaryUnit unit, double amount)
        {
            if (unit == null || !(amount > 0) || unit.Status == UnitStatus.Training || unit.Status == UnitStatus.Disbanded) return 0;

            double lost = Math.Min(amount, Math.Max(0, unit.Readiness - Clamp01(settings.lowestReadiness)));
            if (lost <= 0) return 0;

            unit.Readiness -= lost;
            Version++;
            return lost;
        }

        /// <summary>How many men a unit of a kind has.</summary>
        internal int MenIn(MilitaryUnit unit) => unit != null && IsType(unit.Type) ? Math.Max(0, rules.units[unit.Type].men) : 0;

        /// <summary>Whether a unit belongs to the army, which is the only service that holds a front.</summary>
        public bool IsArmy(MilitaryUnit unit) => unit != null && IsType(unit.Type) && rules.units[unit.Type].service == Service.Army;

        /// <summary>Sends a unit on leave, or calls it back. Only a unit that has finished training can go.</summary>
        public bool SetLeave(MilitaryUnit unit, bool onLeave)
        {
            if (unit == null) return false;

            UnitStatus from = onLeave ? UnitStatus.Active : UnitStatus.OnLeave;
            if (unit.Status != from) return false;

            unit.Status = onLeave ? UnitStatus.OnLeave : UnitStatus.Active;
            Version++;
            Changed?.Invoke(unit);
            return true;
        }

        /// <summary>Breaks a unit up for good. Its place at its country's bases is free again.</summary>
        public bool Disband(MilitaryUnit unit)
        {
            if (unit == null || unit.Status == UnitStatus.Disbanded || !units.Remove(unit)) return false;

            UnitType kind = rules.units[unit.Type];
            if (IsProvince(unit.Province)) stationed[unit.Province]?.Remove(unit);
            count[unit.Country * Services + (int)kind.service]--;
            men[unit.Country] -= Math.Max(0, kind.men);

            unit.Status = UnitStatus.Disbanded;
            unit.Readiness = 0;
            unit.MonthsLeft = 0;
            Version++;
            Changed?.Invoke(unit);
            return true;
        }

        // ---- Time ----

        /// <summary>
        /// A month goes by: units in training train, and the rest move towards the readiness their
        /// state allows, losing it faster than they gain it.
        /// </summary>
        /// <param name="paid">For each country, the share of its upkeep it paid this month. Paid in full where left out.</param>
        public void AdvanceMonth(IReadOnlyList<double> paid = null)
        {
            if (units.Count == 0) return;

            double gain = Math.Max(0, settings.readinessGain);
            double loss = Math.Max(0, settings.readinessLoss);
            double lowest = Clamp01(settings.lowestReadiness);
            double leave = Clamp01(settings.leaveReadiness);

            finished.Clear();
            foreach (MilitaryUnit unit in units)
            {
                if (unit.Status == UnitStatus.Training)
                {
                    if (--unit.MonthsLeft > 0) continue;

                    unit.MonthsLeft = 0;
                    unit.Status = UnitStatus.Active;
                    unit.Readiness = 1;
                    finished.Add(unit);
                    continue;
                }

                double share = paid != null && unit.Country < paid.Count ? Clamp01(paid[unit.Country]) : 1;
                double target = Math.Max(lowest, Math.Min(unit.Status == UnitStatus.OnLeave ? leave : 1, share));

                if (unit.Readiness < target) unit.Readiness = Math.Min(target, unit.Readiness + gain);
                else if (unit.Readiness > target) unit.Readiness = Math.Max(target, unit.Readiness - loss);
            }

            Version++;

            // Told only once everything has moved on, so that a listener may raise or disband.
            for (int i = 0; i < finished.Count; i++) Ready?.Invoke(finished[i]);
        }

        // ---- Internals ----

        bool IsProvince(int province) => province >= 0 && province < provinceCount;

        bool IsCountry(int country) => country >= 0 && country < countryCount;

        bool IsType(int type) => type >= 0 && type < typeCount;

        static bool IsService(Service service) => service >= 0 && (int)service < Services;

        static double Clamp01(double value) => value > 0 ? Math.Min(1, value) : 0;

        /// <summary>A unit's kind as it reads in a name: "Infantry division" becomes "Infantry Division".</summary>
        static string TitleCase(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;

            var title = new StringBuilder(name.Length);
            bool start = true;
            foreach (char c in name)
            {
                title.Append(start ? char.ToUpperInvariant(c) : c);
                start = c == ' ' || c == '-';
            }

            return title.ToString();
        }
    }
}
