using System;
using System.Collections.Generic;
using GrandStrat.Map;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// What every country makes and needs of each resource, and the routes by which the short buy
    /// from those with some to spare.
    ///
    /// A province yields what the <see cref="ResourceMap"/> gives it, more with works built there
    /// and less while it is occupied. A country needs what its people, its output and its units'
    /// machines call for. It uses its own first; only what is left over is for sale.
    ///
    /// A route is a standing arrangement between a seller and a buyer for one resource. What it
    /// carries is worked out again each month: what the buyer is still short of, as far as the
    /// seller has it to spare and the buyer has the money. A route costs more the further apart
    /// the two countries are, and buyers fill their cheapest routes first. The month is settled
    /// in a few passes, each letting every buyer take a fifth more of what it wants, so that when
    /// there isn't enough to go round the buyers share it instead of the best placed taking it all.
    /// Countries at war don't trade with each other.
    ///
    /// Every country's ministers buy wherever is cheapest, opening routes as they need them and
    /// closing those that have carried nothing for months, unless it has been told to buy for
    /// itself: then it buys only by the routes it opens, which is what a player who wants to
    /// choose their own sellers does.
    ///
    /// A country that goes without part of what it needs loses part of what the resource is for:
    /// see <see cref="ShortageEffect"/>.
    /// </summary>
    public sealed class Trade : IDisposable
    {
        /// <summary>A country with less than this share of what it needs of something counts as short of it.</summary>
        public const double ShortBelow = 0.95;

        /// <summary>How many passes a month's trade is settled in. In each, every buyer may take this much more of what it wants.</summary>
        public const int Rounds = 5;

        const double Epsilon = 1e-9;
        const double EarthRadiusKm = 6371;

        readonly RuleSet rules;
        readonly IReadOnlyList<ProvinceDefinition> provinces;
        readonly Territory territory;
        readonly Infrastructure infrastructure;
        readonly Forces forces;
        readonly Diplomacy diplomacy;
        readonly ResourceMap map;
        readonly EconomySettings settings;
        readonly Func<int, double> peopleOf, outputOf;
        readonly int countryCount, resourceCount;

        // By country, then by resource.
        readonly double[] production, need, imports, exports, supply;
        readonly bool[] isShort;

        // By country.
        readonly double[] balance, equipment;
        readonly bool[] automatic;
        readonly int[] hub, hubBefore;
        readonly double[] distance;     // between the hubs of two countries, or not a number where it has yet to be worked out

        // By resource.
        readonly double[] worldAtStart, worldNow;

        readonly List<TradeRoute> routes = new List<TradeRoute>();
        readonly Dictionary<long, TradeRoute> byKey = new Dictionary<long, TradeRoute>();
        readonly List<Link> links = new List<Link>();
        readonly Comparison<Link> cheapest;
        readonly double[] demand, spare, wanted, richest;

        int figuresTerritory = -1, figuresBuilt = -1, figuresForces = -1, figuresMap = -1;
        bool figuresStale = true;

        /// <summary>A way a sale could go: by a route there is, or by one a buyer's ministers could open.</summary>
        struct Link
        {
            public int exporter, importer;
            public double price;
            public TradeRoute route;
        }

        /// <param name="map">What each province yields. Without it nothing is needed, and there is no trade.</param>
        /// <param name="peopleOf">The people in the provinces a country holds.</param>
        /// <param name="outputOf">The yearly output of the provinces a country holds.</param>
        public Trade(RuleSet rules, IReadOnlyList<ProvinceDefinition> provinces, Territory territory, Infrastructure infrastructure, Forces forces,
            Diplomacy diplomacy, ResourceMap map, EconomySettings settings, Func<int, double> peopleOf, Func<int, double> outputOf)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.provinces = provinces ?? throw new ArgumentNullException(nameof(provinces));
            this.territory = territory ?? throw new ArgumentNullException(nameof(territory));
            this.infrastructure = infrastructure ?? throw new ArgumentNullException(nameof(infrastructure));
            this.forces = forces ?? throw new ArgumentNullException(nameof(forces));
            this.diplomacy = diplomacy ?? throw new ArgumentNullException(nameof(diplomacy));
            this.settings = settings ?? new EconomySettings();
            this.peopleOf = peopleOf ?? throw new ArgumentNullException(nameof(peopleOf));
            this.outputOf = outputOf ?? throw new ArgumentNullException(nameof(outputOf));
            this.map = map;

            if (map != null && map.ProvinceCount != provinces.Count)
            {
                throw new ArgumentException($"The resources are for {map.ProvinceCount} provinces but the map has {provinces.Count}.", nameof(map));
            }

            countryCount = territory.CountryCount;
            resourceCount = map != null && rules.resources != null ? Math.Min(map.ResourceCount, rules.resources.Count) : 0;

            int cells = countryCount * resourceCount;
            production = new double[cells];
            need = new double[cells];
            imports = new double[cells];
            exports = new double[cells];
            supply = new double[cells];
            isShort = new bool[cells];
            for (int i = 0; i < cells; i++) supply[i] = 1;

            balance = new double[countryCount];
            equipment = new double[countryCount];
            automatic = new bool[countryCount];
            hub = new int[countryCount];
            hubBefore = new int[countryCount];
            demand = new double[countryCount];
            spare = new double[countryCount];
            wanted = new double[countryCount];
            richest = new double[countryCount];
            distance = new double[resourceCount > 0 ? countryCount * countryCount : 0];
            for (int i = 0; i < distance.Length; i++) distance[i] = double.NaN;
            for (int c = 0; c < countryCount; c++)
            {
                automatic[c] = true;
                hub[c] = -1;
            }

            worldAtStart = new double[resourceCount];
            worldNow = new double[resourceCount];
            cheapest = CompareLinks;

            if (Active)
            {
                UpdateFigures();
                Array.Copy(worldNow, worldAtStart, resourceCount);
                diplomacy.WarDeclared += OnWarDeclared;
            }
        }

        /// <summary>Whether there is anything to make, need or trade.</summary>
        public bool Active => resourceCount > 0;

        public int ResourceCount => resourceCount;

        /// <summary>Goes up whenever a route opens or closes, and whenever what the routes carry is worked out again.</summary>
        public int Version { get; private set; }

        /// <summary>Every route that is open.</summary>
        public IReadOnlyList<TradeRoute> Routes => routes;

        public event Action<TradeRoute> RouteOpened;

        public event Action<TradeRoute, RouteEnd> RouteClosed;

        /// <summary>Raised with a country and a resource in the month the country first has less of it than it needs.</summary>
        public event Action<int, int> ShortageBegan;

        /// <summary>Raised with a country and a resource in the month the country has enough of it again.</summary>
        public event Action<int, int> ShortageEnded;

        public void Dispose()
        {
            if (Active) diplomacy.WarDeclared -= OnWarDeclared;
        }

        // ---- What countries make and need ----

        /// <summary>What a province yields of a resource each month: more with works, less while it is occupied.</summary>
        public double YieldOfProvince(int province, int resource)
        {
            if (!IsResource(resource) || province < 0 || province >= provinces.Count) return 0;

            double yield = map.YieldOf(province, resource);
            if (yield <= 0) return 0;

            double works = infrastructure.EffectOfProvince(EffectKind.Extraction, province) / 100;
            double held = territory.IsOccupied(province) ? Math.Max(0, settings.occupiedYield) : 1;
            return yield * Math.Max(0, 1 + works) * held;
        }

        /// <summary>What a country's provinces yield of a resource each month.</summary>
        public double ProductionOf(int country, int resource) => IsCell(country, resource) ? Figures(production)[Cell(country, resource)] : 0;

        /// <summary>What a country needs of a resource each month.</summary>
        public double NeedOf(int country, int resource) => IsCell(country, resource) ? Figures(need)[Cell(country, resource)] : 0;

        /// <summary>What a country bought of a resource last month.</summary>
        public double ImportsOf(int country, int resource) => IsCell(country, resource) ? imports[Cell(country, resource)] : 0;

        /// <summary>What a country sold of a resource last month.</summary>
        public double ExportsOf(int country, int resource) => IsCell(country, resource) ? exports[Cell(country, resource)] : 0;

        /// <summary>What a country makes beyond its own needs and has not sold.</summary>
        public double SpareOf(int country, int resource)
        {
            if (!IsCell(country, resource)) return 0;

            int cell = Cell(country, resource);
            return Math.Max(0, Figures(production)[cell] - need[cell] - exports[cell]);
        }

        /// <summary>The share of what it needs of a resource that a country had last month, from 0 to 1.</summary>
        public double SupplyOf(int country, int resource) => IsCell(country, resource) ? supply[Cell(country, resource)] : 1;

        /// <summary>Whether a country had noticeably less of a resource last month than it needs.</summary>
        public bool IsShort(int country, int resource) => IsCell(country, resource) && isShort[Cell(country, resource)];

        /// <summary>
        /// What is left of something a shortage hurts, from 1 for a country with all it needs down
        /// to 1 less the resource's penalty for one with none.
        /// </summary>
        public double FactorOf(int country, ShortageEffect effect)
        {
            if (!Active || !IsCountry(country)) return 1;

            double factor = 1;
            for (int r = 0; r < resourceCount; r++)
            {
                ResourceType resource = rules.resources[r];
                if (resource == null || resource.effect != effect) continue;

                double missing = 1 - Clamp01(supply[Cell(country, r)]);
                factor *= 1 - Clamp01(resource.penalty) * missing;
            }

            return Math.Max(0, factor);
        }

        /// <summary>What trade brought a country last month, less what it cost it, in millions of dollars.</summary>
        public double BalanceOf(int country) => Active && IsCountry(country) ? balance[country] : 0;

        // ---- Prices ----

        /// <summary>
        /// What a unit of a resource sells for before shipping. It rises as the world makes less
        /// of it than it did at the start, and falls as the world makes more.
        /// </summary>
        public double PriceOf(int resource)
        {
            if (!IsResource(resource)) return 0;

            double price = Math.Max(0, rules.resources[resource].price);
            double elasticity = Math.Max(0, settings.priceElasticity);
            double before = worldAtStart[resource], now = Figures(worldNow)[resource];
            if (elasticity <= 0 || before <= 0) return price;

            double lowest = Math.Max(0, settings.lowestPrice), highest = Math.Max(lowest, settings.highestPrice);
            double scarcity = now > 0 ? Math.Pow(before / now, elasticity) : highest;
            return price * Math.Min(highest, Math.Max(lowest, scarcity));
        }

        /// <summary>What a buyer pays a seller for a unit of a resource, shipping included.</summary>
        public double PriceBetween(int exporter, int importer, int resource) => PriceOf(resource) * ShippingBetween(exporter, importer);

        /// <summary>What shipping multiplies a price by between two countries: 1 for neighbours whose hubs touch, and more with distance.</summary>
        double ShippingBetween(int exporter, int importer)
        {
            return 1 + Math.Max(0, settings.shippingPer10000Km) * DistanceBetween(exporter, importer) / 10000;
        }

        /// <summary>How far apart two countries are for trade, in kilometres: from the richest province of one to that of the other.</summary>
        public double DistanceBetween(int a, int b)
        {
            if (!Active || !IsCountry(a) || !IsCountry(b) || a == b) return 0;

            UpdateFigures();
            if (hub[a] < 0 || hub[b] < 0) return 0;

            int cell = a * countryCount + b;
            if (double.IsNaN(distance[cell]))
            {
                distance[cell] = distance[b * countryCount + a] = Kilometres(provinces[hub[a]].labelLonLat, provinces[hub[b]].labelLonLat);
            }

            return distance[cell];
        }

        /// <summary>The province a country's trade leaves from and arrives at: its richest. -1 if it has no land.</summary>
        public int HubOf(int country)
        {
            if (!Active || !IsCountry(country)) return -1;

            UpdateFigures();
            return hub[country];
        }

        // ---- Routes ----

        /// <summary>Whether a country's ministers open and close its routes for it. They do unless it is told otherwise.</summary>
        public bool IsAutomatic(int country) => !IsCountry(country) || automatic[country];

        public void SetAutomatic(int country, bool value)
        {
            if (!IsCountry(country) || automatic[country] == value) return;

            automatic[country] = value;
            Version++;
        }

        /// <summary>The route by which one country sells a resource to another, or null.</summary>
        public TradeRoute Find(int exporter, int importer, int resource)
        {
            if (!IsCell(exporter, resource) || !IsCountry(importer)) return null;
            return byKey.TryGetValue(Key(exporter, importer, resource), out TradeRoute route) ? route : null;
        }

        /// <summary>Fills a list with the routes a country buys or sells by.</summary>
        public void GetRoutesOf(int country, List<TradeRoute> results)
        {
            results.Clear();
            foreach (TradeRoute route in routes)
            {
                if (route.Exporter == country || route.Importer == country) results.Add(route);
            }
        }

        /// <summary>
        /// Fills a list with the countries a buyer could open a route to for a resource: those with
        /// some to spare that it isn't at war with and doesn't already buy it from, cheapest first.
        /// </summary>
        public void GetSellers(int importer, int resource, List<int> results)
        {
            results.Clear();
            if (!IsCell(importer, resource)) return;

            for (int e = 0; e < countryCount; e++)
            {
                if (SpareOf(e, resource) > Epsilon && CheckOpen(e, importer, resource) == RouteBlock.None) results.Add(e);
            }

            results.Sort((a, b) =>
            {
                int byPrice = PriceBetween(a, importer, resource).CompareTo(PriceBetween(b, importer, resource));
                return byPrice != 0 ? byPrice : a.CompareTo(b);
            });
        }

        /// <summary>What, if anything, stops a route being opened.</summary>
        public RouteBlock CheckOpen(int exporter, int importer, int resource)
        {
            if (!IsCell(exporter, resource) || !IsCountry(importer) || exporter == importer) return RouteBlock.Invalid;
            if (territory.ProvincesOf(exporter).Count == 0 || territory.ProvincesOf(importer).Count == 0) return RouteBlock.Invalid;
            if (diplomacy.AtWar(exporter, importer)) return RouteBlock.AtWar;
            return byKey.ContainsKey(Key(exporter, importer, resource)) ? RouteBlock.AlreadyOpen : RouteBlock.None;
        }

        /// <summary>Opens a route. It carries nothing until the month is next worked out.</summary>
        /// <returns>The route, or null if <see cref="CheckOpen"/> finds something against it.</returns>
        public TradeRoute Open(int exporter, int importer, int resource)
        {
            if (CheckOpen(exporter, importer, resource) != RouteBlock.None) return null;

            var route = new TradeRoute(exporter, importer, resource) { Price = PriceBetween(exporter, importer, resource) };
            routes.Add(route);
            byKey.Add(Key(exporter, importer, resource), route);
            Version++;
            RouteOpened?.Invoke(route);
            return route;
        }

        /// <summary>Closes a route for good. What it carried is missed from the next month on.</summary>
        public bool Close(TradeRoute route) => End(route, RouteEnd.Closed);

        // ---- Time ----

        /// <summary>
        /// Opens the routes the world starts with and works out what they carry, as though a month
        /// had passed. No money moves and nobody is told of a shortage.
        /// </summary>
        public void Settle()
        {
            if (!Active) return;
            Run(null);
        }

        /// <summary>
        /// A month's trade: every route carries what it can, buyers pay sellers out of the money
        /// they have, ministers look for new sellers and give up on routes that carry nothing.
        /// </summary>
        /// <param name="treasury">What each country has to spend. Payments are taken from it and added to it.</param>
        public void AdvanceMonth(double[] treasury)
        {
            if (!Active) return;
            if (treasury == null || treasury.Length < countryCount) throw new ArgumentException("There has to be a treasury for every country.", nameof(treasury));

            Run(treasury);
        }

        void Run(double[] treasury)
        {
            UpdateFigures();
            EndBrokenRoutes();

            Array.Clear(balance, 0, balance.Length);
            Array.Clear(imports, 0, imports.Length);
            Array.Clear(exports, 0, exports.Length);
            foreach (TradeRoute route in routes) route.Amount = 0;

            for (int r = 0; r < resourceCount; r++)
            {
                for (int c = 0; c < countryCount; c++)
                {
                    int cell = Cell(c, r);
                    wanted[c] = demand[c] = Math.Max(0, need[cell] - production[cell]);
                    spare[c] = Math.Max(0, production[cell] - need[cell]);
                }

                // Every way a sale could go: the routes there are...
                double price = PriceOf(r);
                links.Clear();
                foreach (TradeRoute route in routes)
                {
                    if (route.Resource != r) continue;

                    route.Price = price * ShippingBetween(route.Exporter, route.Importer);
                    links.Add(new Link { exporter = route.Exporter, importer = route.Importer, price = route.Price, route = route });
                }

                // ...and those the ministers of a country that is short could open, to anyone with some to spare.
                for (int i = 0; i < countryCount; i++)
                {
                    if (!automatic[i] || demand[i] <= Epsilon) continue;
                    if (treasury != null && treasury[i] <= Epsilon) continue;

                    for (int e = 0; e < countryCount; e++)
                    {
                        if (spare[e] <= Epsilon || CheckOpen(e, i, r) != RouteBlock.None) continue;
                        links.Add(new Link { exporter = e, importer = i, price = price * ShippingBetween(e, i) });
                    }
                }

                // The cheapest first, a fifth of what each buyer wants at a time.
                links.Sort(cheapest);
                for (int round = 1; round <= Rounds; round++)
                {
                    for (int k = 0; k < links.Count; k++)
                    {
                        Link link = links[k];
                        int e = link.exporter, i = link.importer;
                        double allowed = wanted[i] * round / Rounds - (wanted[i] - demand[i]);
                        double amount = Math.Min(Math.Min(allowed, demand[i]), spare[e]);
                        if (treasury != null && link.price > 0) amount = Math.Min(amount, Math.Max(0, treasury[i]) / link.price);
                        if (!(amount > Epsilon)) continue;

                        if (link.route == null)
                        {
                            link.route = Open(e, i, r);
                            if (link.route == null) continue;

                            links[k] = link;
                        }

                        double value = amount * link.price;
                        link.route.Amount += amount;
                        demand[i] -= amount;
                        spare[e] -= amount;
                        imports[Cell(i, r)] += amount;
                        exports[Cell(e, r)] += amount;
                        balance[i] -= value;
                        balance[e] += value;

                        if (treasury != null)
                        {
                            treasury[i] = Math.Max(0, treasury[i] - value);
                            treasury[e] += value;
                        }
                    }
                }

                for (int c = 0; c < countryCount; c++)
                {
                    int cell = Cell(c, r);
                    double had = production[cell] + imports[cell] - exports[cell];
                    bool enough = need[cell] <= Epsilon || need[cell] - had <= Epsilon * Math.Max(1, need[cell]);
                    supply[cell] = enough ? 1 : Clamp01(had / need[cell]);
                }
            }

            if (treasury != null) GiveUpIdleRoutes();
            TellOfShortages(treasury != null);
            Version++;
        }

        /// <summary>Ends the routes of countries that are at war with each other or have no land left.</summary>
        void EndBrokenRoutes()
        {
            for (int i = routes.Count - 1; i >= 0; i--)
            {
                TradeRoute route = routes[i];
                if (territory.ProvincesOf(route.Exporter).Count == 0 || territory.ProvincesOf(route.Importer).Count == 0) End(route, RouteEnd.Gone);
                else if (diplomacy.AtWar(route.Exporter, route.Importer)) End(route, RouteEnd.War);
            }
        }

        void GiveUpIdleRoutes()
        {
            int patience = Math.Max(1, settings.idleRouteMonths);
            for (int i = routes.Count - 1; i >= 0; i--)
            {
                TradeRoute route = routes[i];
                route.IdleMonths = route.Amount > Epsilon ? 0 : route.IdleMonths + 1;
                if (route.IdleMonths >= patience && automatic[route.Importer]) End(route, RouteEnd.Idle);
            }
        }

        void TellOfShortages(bool tell)
        {
            for (int c = 0; c < countryCount; c++)
            {
                for (int r = 0; r < resourceCount; r++)
                {
                    int cell = Cell(c, r);
                    bool now = supply[cell] < ShortBelow;
                    if (now == isShort[cell]) continue;

                    isShort[cell] = now;
                    if (!tell) continue;

                    if (now) ShortageBegan?.Invoke(c, r);
                    else ShortageEnded?.Invoke(c, r);
                }
            }
        }

        bool End(TradeRoute route, RouteEnd end)
        {
            if (route == null || route.IsClosed) return false;
            if (!byKey.TryGetValue(Key(route.Exporter, route.Importer, route.Resource), out TradeRoute known) || known != route) return false;

            route.IsClosed = true;
            routes.Remove(route);
            byKey.Remove(Key(route.Exporter, route.Importer, route.Resource));
            Version++;
            RouteClosed?.Invoke(route, end);
            return true;
        }

        void OnWarDeclared(int attacker, int defender)
        {
            for (int i = routes.Count - 1; i >= 0; i--)
            {
                TradeRoute route = routes[i];
                bool between = (route.Exporter == attacker && route.Importer == defender) || (route.Exporter == defender && route.Importer == attacker);
                if (between) End(route, RouteEnd.War);
            }
        }

        // ---- Internals ----

        bool IsCountry(int country) => country >= 0 && country < countryCount;

        bool IsResource(int resource) => resource >= 0 && resource < resourceCount;

        bool IsCell(int country, int resource) => IsCountry(country) && IsResource(resource);

        int Cell(int country, int resource) => country * resourceCount + resource;

        long Key(int exporter, int importer, int resource) => ((long)exporter * countryCount + importer) * resourceCount + resource;

        static double Clamp01(double value) => value > 0 ? Math.Min(1, value) : 0;

        static int CompareLinks(Link a, Link b)
        {
            int byPrice = a.price.CompareTo(b.price);
            if (byPrice != 0) return byPrice;
            return a.importer != b.importer ? a.importer.CompareTo(b.importer) : a.exporter.CompareTo(b.exporter);
        }

        T[] Figures<T>(T[] figures)
        {
            UpdateFigures();
            return figures;
        }

        /// <summary>Works out again what every country makes and needs, when anything they follow from has changed.</summary>
        void UpdateFigures()
        {
            if (!Active) return;

            bool land = figuresStale || figuresTerritory != territory.Version || figuresBuilt != infrastructure.Version || figuresMap != map.Version;
            bool units = figuresStale || figuresForces != forces.Version;
            if (!land && !units) return;

            if (land)
            {
                Array.Clear(production, 0, production.Length);
                Array.Clear(worldNow, 0, worldNow.Length);
                Array.Copy(hub, hubBefore, countryCount);
                for (int c = 0; c < countryCount; c++) hub[c] = -1;

                for (int p = 0; p < provinces.Count; p++)
                {
                    int owner = territory.OwnerOf(p);
                    if (!IsCountry(owner)) continue;

                    double output = provinces[p].gdpMillionsUsd;
                    if (hub[owner] < 0 || output > richest[owner])
                    {
                        hub[owner] = p;
                        richest[owner] = output;
                    }

                    if (!map.HasAny(p)) continue;
                    for (int r = 0; r < resourceCount; r++)
                    {
                        double yield = YieldOfProvince(p, r);
                        if (yield <= 0) continue;

                        production[Cell(owner, r)] += yield;
                        worldNow[r] += yield;
                    }
                }

                // Distances are between hubs, so they are forgotten when any country's hub has moved.
                for (int c = 0; c < countryCount; c++)
                {
                    if (hub[c] == hubBefore[c]) continue;

                    for (int i = 0; i < distance.Length; i++) distance[i] = double.NaN;
                    break;
                }
            }

            if (units)
            {
                Array.Clear(equipment, 0, equipment.Length);
                double leave = Clamp01(settings.leaveUpkeep);
                foreach (MilitaryUnit unit in forces.Units)
                {
                    if (!IsCountry(unit.Country) || unit.Type < 0 || unit.Type >= rules.units.Count) continue;

                    double running = Math.Max(0, rules.units[unit.Type].upkeep);
                    if (unit.Status == UnitStatus.Active) equipment[unit.Country] += running;
                    else if (unit.Status == UnitStatus.OnLeave) equipment[unit.Country] += running * leave;
                }
            }

            // Marked fresh before asking after people and output, which may ask after figures of ours.
            figuresTerritory = territory.Version;
            figuresBuilt = infrastructure.Version;
            figuresMap = map.Version;
            figuresForces = forces.Version;
            figuresStale = false;

            for (int c = 0; c < countryCount; c++)
            {
                bool hasLand = territory.ProvincesOf(c).Count > 0;
                double people = hasLand ? peopleOf(c) : 0, output = hasLand ? outputOf(c) : 0;
                for (int r = 0; r < resourceCount; r++)
                {
                    ResourceType resource = rules.resources[r];
                    need[Cell(c, r)] = hasLand && resource != null ? resource.NeedOf(people, output, equipment[c]) : 0;
                }
            }
        }

        /// <summary>The distance between two points given as (longitude, latitude) in degrees, round the globe.</summary>
        static double Kilometres(UnityEngine.Vector2 a, UnityEngine.Vector2 b)
        {
            const double ToRadians = Math.PI / 180;
            double latA = a.y * ToRadians, latB = b.y * ToRadians;
            double dLat = latB - latA, dLon = (b.x - a.x) * ToRadians;
            double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(latA) * Math.Cos(latB) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }
    }
}
