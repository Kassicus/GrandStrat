using System.Collections.Generic;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    /// <summary>
    /// What countries make, need, buy and sell. West holds A, a million people making 12,000.
    /// East holds B and D, two and a half million making 25,200. Mid holds C, a hundred thousand
    /// making 6,000. A tenth of output is income: 100, 210 and 50 a month.
    /// </summary>
    public class TradeTests
    {
        const int A = TestMap.A, B = TestMap.B, C = TestMap.C, D = TestMap.D;
        const int West = TestMap.West, East = TestMap.East, Mid = TestMap.Mid;
        const int Militia = TestRules.Militia;
        const double Tiny = 1e-9;

        Territory territory;
        EconomySettings settings;
        List<ProvinceDefinition> provinces;
        RuleSet rules;
        ResourceMap map;
        WorldEconomy economy;
        List<(TradeRoute route, RouteEnd end)> closed;
        List<(int country, int resource, bool began)> shortages;

        [SetUp]
        public void SetUp()
        {
            territory = TestMap.CreateTerritory();
            provinces = TestRules.Provinces();

            // Round numbers, as in the other tests of the economy, with nothing added for shipping
            // and prices that stay where they are.
            settings = new EconomySettings
            {
                budgetShare = 0.1,
                occupiedYield = 0.5,
                manpowerShare = 0.01,
                manpowerRecoveryMonths = 10,
                startingTreasuryMonths = 0,
                researchBase = 1,
                researchPerRootBillion = 0,
                researchBankMonths = 3,
                headStartMonths = 0,
                armyCapacityPerRootMillion = 0,
                shippingPer10000Km = 0,
                priceElasticity = 0,
                idleRouteMonths = 3,
            };
        }

        [TearDown]
        public void TearDown()
        {
            economy?.Dispose();
            economy = null;
        }

        // Ten for every million people: West needs 10, East 25 and Mid 1. Short of it, a country builds more slowly.
        static ResourceType Ore(double price = 2)
        {
            return new ResourceType { id = "ore", name = "Ore", price = price, perMillionPeople = 10, effect = ShortageEffect.BuildSpeed, penalty = 0.5, abundance = 1 };
        }

        // Four for every million people: West needs 4, East 10 and Mid 0.4. Short of it, a country takes in less.
        static ResourceType Grain()
        {
            return new ResourceType { id = "grain", name = "Grain", price = 1, perMillionPeople = 4, effect = ShortageEffect.Income, penalty = 0.5, abundance = 1 };
        }

        // Half a unit for every billion of output: West needs 6, East 12.6 and Mid 3. Short of it, units can't be kept ready.
        static ResourceType Fuel(double perUpkeepMillion = 0)
        {
            return new ResourceType
            {
                id = "fuel", name = "Fuel", price = 3, perBillionOutput = 0.5, perUpkeepMillion = perUpkeepMillion,
                effect = ShortageEffect.Readiness, penalty = 1, abundance = 1,
            };
        }

        // One for every billion of output: West needs 12, East 25.2 and Mid 6. Short of them, research slows.
        static ResourceType Rare()
        {
            return new ResourceType { id = "rare", name = "Rare earths", price = 5, perBillionOutput = 1, effect = ShortageEffect.Research, penalty = 0.5, abundance = 1 };
        }

        /// <summary>The rules of the world, with these resources and nothing of any of them anywhere yet.</summary>
        void World(params ResourceType[] resources)
        {
            rules = TestRules.Create();
            rules.resources.AddRange(resources);
            map = new ResourceMap(provinces.Count, resources.Length);
        }

        /// <summary>Sets what the provinces yield of the first resource.</summary>
        void Yields(double a, double b, double c, double d)
        {
            map.SetYield(A, 0, a);
            map.SetYield(B, 0, b);
            map.SetYield(C, 0, c);
            map.SetYield(D, 0, d);
        }

        void Start()
        {
            economy?.Dispose();
            economy = new WorldEconomy(provinces, territory, settings, rules, map);
            closed = new List<(TradeRoute, RouteEnd)>();
            shortages = new List<(int, int, bool)>();
            economy.Trade.RouteClosed += (route, end) => closed.Add((route, end));
            economy.Trade.ShortageBegan += (country, resource) => shortages.Add((country, resource, true));
            economy.Trade.ShortageEnded += (country, resource) => shortages.Add((country, resource, false));
            economy.SettleTrade();
        }

        void Months(int count)
        {
            for (int month = 0; month < count; month++) economy.AdvanceMonth();
        }

        Trade Trade => economy.Trade;

        // ---- Making and needing ----

        [Test]
        public void WithoutAMapOfResources_NothingIsNeededAndNothingIsLost()
        {
            World(Ore());
            economy = new WorldEconomy(provinces, territory, settings, rules);
            economy.SettleTrade();
            Months(2);

            Assert.IsFalse(Trade.Active);
            Assert.AreEqual(0, Trade.Routes.Count);
            Assert.AreEqual(0, Trade.NeedOf(West, 0));
            Assert.AreEqual(1, Trade.SupplyOf(West, 0));
            Assert.AreEqual(1, Trade.FactorOf(West, ShortageEffect.BuildSpeed));
            Assert.AreEqual(200, economy.TreasuryOf(West), Tiny);
        }

        [Test]
        public void ACountry_MakesWhatItsProvincesYield()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            Assert.IsTrue(Trade.Active);
            Assert.AreEqual(30, Trade.ProductionOf(West, 0), Tiny);
            Assert.AreEqual(10, Trade.ProductionOf(East, 0), Tiny);
            Assert.AreEqual(0, Trade.ProductionOf(Mid, 0), Tiny);
            Assert.AreEqual(6, Trade.YieldOfProvince(B, 0), Tiny);
        }

        [Test]
        public void AnOccupiedProvince_YieldsLess()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            territory.SetOwner(D, West);

            Assert.AreEqual(2, Trade.YieldOfProvince(D, 0), Tiny);
            Assert.AreEqual(32, Trade.ProductionOf(West, 0), Tiny);
            Assert.AreEqual(6, Trade.ProductionOf(East, 0), Tiny);
        }

        [Test]
        public void ACountry_NeedsWhatItsPeopleAndOutputCallFor()
        {
            World(Ore(), Rare());
            Start();

            Assert.AreEqual(10, Trade.NeedOf(West, 0), Tiny);
            Assert.AreEqual(25, Trade.NeedOf(East, 0), Tiny);
            Assert.AreEqual(1, Trade.NeedOf(Mid, 0), Tiny);
            Assert.AreEqual(12, Trade.NeedOf(West, 1), Tiny);
            Assert.AreEqual(25.2, Trade.NeedOf(East, 1), Tiny);
        }

        [Test]
        public void TheEquipmentOfACountrysUnits_AddsToWhatItNeeds()
        {
            World(Fuel(perUpkeepMillion: 1));
            Yields(100, 100, 100, 0);
            Start();
            Assert.AreEqual(6, Trade.NeedOf(West, 0), Tiny);

            // A militia brigade's equipment costs 2 a month to run.
            economy.Grant(West, economy.RaiseCostOf(West, Militia));
            MilitaryUnit unit = economy.TryRaise(West, A, Militia);
            Assert.AreEqual(6, Trade.NeedOf(West, 0), Tiny, "Units in training have yet to be given their machines.");

            Months(2);
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(8, Trade.NeedOf(West, 0), Tiny);

            economy.SetLeave(unit, true);
            Assert.AreEqual(6 + 2 * settings.leaveUpkeep, Trade.NeedOf(West, 0), Tiny);
        }

        // ---- Buying and selling ----

        [Test]
        public void TheShort_BuyFromThoseWithSomeToSpare()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            Assert.AreEqual(2, Trade.Routes.Count);
            TradeRoute toEast = Trade.Find(West, East, 0), toMid = Trade.Find(West, Mid, 0);
            Assert.IsNotNull(toEast);
            Assert.IsNotNull(toMid);
            Assert.AreEqual(15, toEast.Amount, Tiny);
            Assert.AreEqual(1, toMid.Amount, Tiny);
            Assert.AreEqual(2, toEast.Price, Tiny);
            Assert.AreEqual(30, toEast.Value, Tiny);

            Assert.AreEqual(15, Trade.ImportsOf(East, 0), Tiny);
            Assert.AreEqual(16, Trade.ExportsOf(West, 0), Tiny);
            Assert.AreEqual(4, Trade.SpareOf(West, 0), Tiny);
            Assert.AreEqual(1, Trade.SupplyOf(East, 0), Tiny);
            Assert.AreEqual(1, Trade.SupplyOf(Mid, 0), Tiny);
            Assert.AreEqual(1, Trade.SupplyOf(West, 0), Tiny);
        }

        [Test]
        public void ASeller_KeepsWhatItNeedsItself()
        {
            World(Ore());
            Yields(12, 6, 0, 4);
            Start();

            Assert.AreEqual(2, Trade.ExportsOf(West, 0), Tiny);
            Assert.AreEqual(1, Trade.SupplyOf(West, 0), Tiny);
            Assert.AreEqual(0, Trade.SpareOf(West, 0), Tiny);
            Assert.Less(Trade.SupplyOf(East, 0) + Trade.SupplyOf(Mid, 0), 2);
        }

        [Test]
        public void SettlingAgain_ChangesNothing()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            economy.SettleTrade();

            Assert.AreEqual(2, Trade.Routes.Count);
            Assert.AreEqual(15, Trade.Find(West, East, 0).Amount, Tiny);
            Assert.AreEqual(0, economy.TreasuryOf(West), "Settling moves no money.");
        }

        [Test]
        public void EachMonth_TheBuyerPaysTheSeller()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            Months(1);

            Assert.AreEqual(100 + 32, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(210 - 30, economy.TreasuryOf(East), Tiny);
            Assert.AreEqual(50 - 2, economy.TreasuryOf(Mid), Tiny);
            Assert.AreEqual(32, Trade.BalanceOf(West), Tiny);
            Assert.AreEqual(-30, Trade.BalanceOf(East), Tiny);
            Assert.AreEqual(0, Trade.BalanceOf(West) + Trade.BalanceOf(East) + Trade.BalanceOf(Mid), Tiny, "Trade moves money; it makes none.");
        }

        [Test]
        public void TheMonthlyBalance_CountsWhatTradeBringsInAndCosts()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            Assert.AreEqual(132, economy.MonthlyBalanceOf(West), Tiny, "Known from the day the routes are settled.");
            Assert.AreEqual(180, economy.MonthlyBalanceOf(East), Tiny);
        }

        [Test]
        public void ABuyer_GetsOnlyWhatItCanPayFor()
        {
            World(Ore(price: 20));
            Yields(30, 6, 0, 4);
            Start();
            Assert.AreEqual(15, Trade.Find(West, East, 0).Amount, Tiny);

            Months(1);

            // East has 210 to spend, and 15 units would cost 300.
            Assert.AreEqual(10.5, Trade.Find(West, East, 0).Amount, Tiny);
            Assert.AreEqual(0, economy.TreasuryOf(East), Tiny);
            Assert.AreEqual(20.5 / 25, Trade.SupplyOf(East, 0), Tiny);
            Assert.AreEqual(100 + 210 + 20, economy.TreasuryOf(West), Tiny);
        }

        /// <summary>Puts West at the left, Mid ten degrees along the equator and East just beyond it, and makes shipping cost something.</summary>
        void SpreadOut()
        {
            settings.shippingPer10000Km = 0.4;
            provinces[A].labelLonLat = new Vector2(0, 0);
            provinces[C].labelLonLat = new Vector2(10, 0);
            provinces[B].labelLonLat = new Vector2(12, 0);
            provinces[D].labelLonLat = new Vector2(13, 0);
        }

        [Test]
        public void ABuyer_BuysFromItsNearestSellerFirst()
        {
            World(Ore());
            Yields(20, 6, 11, 4);
            SpreadOut();
            Start();

            // West and Mid each have ten to spare, and East wants fifteen. Mid is next door to it.
            Assert.AreEqual(10, Trade.Find(Mid, East, 0).Amount, Tiny);
            Assert.AreEqual(5, Trade.Find(West, East, 0).Amount, Tiny);
            Assert.Less(Trade.Find(Mid, East, 0).Price, Trade.Find(West, East, 0).Price);
        }

        [Test]
        public void WhenThereIsNotEnoughToGoRound_TheBuyersShareIt()
        {
            World(Ore());
            Yields(18, 6, 0, 4);
            Start();

            // West has eight to spare. East wants fifteen and Mid one.
            double east = Trade.ImportsOf(East, 0), mid = Trade.ImportsOf(Mid, 0);
            Assert.AreEqual(8, east + mid, Tiny, "All of it is sold.");
            Assert.Greater(mid, 0, "Nobody is left with nothing.");
            Assert.Less(mid, 1, "And nobody takes all it wants while another goes without.");
            Assert.LessOrEqual(System.Math.Abs(east / 15 - mid / 1), 0.2 + Tiny, "Each has about the same share of what it wanted.");
        }

        [Test]
        public void WhenACheaperSellerAppears_MinistersBuyThereInstead()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            SpreadOut();
            Start();
            Assert.AreEqual(15, Trade.Find(West, East, 0).Amount, Tiny);

            // Mid, next door to East, strikes ore.
            map.SetYield(C, 0, 21);
            Months(1);

            Assert.AreEqual(15, Trade.Find(Mid, East, 0).Amount, Tiny);
            Assert.AreEqual(0, Trade.Find(West, East, 0).Amount, Tiny, "The old route is still open, and carries nothing.");
        }

        [Test]
        public void ACountryThatBuysForItself_BuysOnlyWhereItHasARoute()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            SpreadOut();
            Start();
            Trade.SetAutomatic(East, false);

            map.SetYield(C, 0, 21);
            Months(1);

            Assert.IsNull(Trade.Find(Mid, East, 0), "Nobody opened that route for it.");
            Assert.AreEqual(15, Trade.Find(West, East, 0).Amount, Tiny);
        }

        [Test]
        public void Shipping_AddsToThePriceWithDistance()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            settings.shippingPer10000Km = 0.4;
            provinces[B].labelLonLat = new Vector2(60, 0);
            provinces[D].labelLonLat = new Vector2(0, 0);
            Start();

            // East's trade leaves from B, its richest province: sixty degrees round the equator from A.
            Assert.AreEqual(6671.7, Trade.DistanceBetween(West, East), 1);
            Assert.AreEqual(2 * (1 + 0.4 * 0.66717), Trade.PriceBetween(West, East, 0), 1e-4);
            Assert.AreEqual(2, Trade.PriceOf(0), Tiny);
            Assert.AreEqual(Trade.PriceBetween(West, East, 0), Trade.Find(West, East, 0).Price, Tiny);
        }

        [Test]
        public void ThePrice_RisesAsTheWorldRunsShort_AndFallsInAGlut()
        {
            World(Ore());
            settings.priceElasticity = 2;
            Yields(36, 0, 0, 0);
            Start();
            Assert.AreEqual(2, Trade.PriceOf(0), Tiny, "The world makes exactly what it did at the start.");

            map.SetYield(A, 0, 30);
            Assert.AreEqual(2 * 1.44, Trade.PriceOf(0), 1e-9);

            map.SetYield(A, 0, 45);
            Assert.AreEqual(2 * 0.64, Trade.PriceOf(0), 1e-9);

            map.SetYield(A, 0, 1);
            Assert.AreEqual(2 * settings.highestPrice, Trade.PriceOf(0), 1e-9, "However short the world runs, the price stops somewhere.");

            map.SetYield(A, 0, 3600);
            Assert.AreEqual(2 * settings.lowestPrice, Trade.PriceOf(0), 1e-9);
        }

        // ---- Routes ----

        [Test]
        public void War_CutsTheRoutesBetweenTheTwo()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            TradeRoute route = Trade.Find(West, East, 0);

            economy.Diplomacy.DeclareWar(East, West);

            Assert.IsNull(Trade.Find(West, East, 0));
            Assert.IsTrue(route.IsClosed);
            Assert.AreEqual(1, closed.Count);
            Assert.AreSame(route, closed[0].route);
            Assert.AreEqual(RouteEnd.War, closed[0].end);
            Assert.IsNotNull(Trade.Find(West, Mid, 0), "Mid is at war with nobody.");

            Months(2);
            Assert.IsNull(Trade.Find(West, East, 0), "Nobody sells to a country it is fighting.");
            Assert.AreEqual(0.4, Trade.SupplyOf(East, 0), Tiny);
        }

        [Test]
        public void Peace_LetsTradeStartAgain()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            economy.Diplomacy.DeclareWar(East, West);
            Months(1);

            economy.Diplomacy.MakePeace(East, West);
            Months(1);

            Assert.IsNotNull(Trade.Find(West, East, 0));
            Assert.AreEqual(1, Trade.SupplyOf(East, 0), Tiny);
        }

        [Test]
        public void ACountryThatBuysForItself_OpensItsOwnRoutes()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            economy = new WorldEconomy(provinces, territory, settings, rules, map);
            Assert.IsTrue(Trade.IsAutomatic(East));
            Trade.SetAutomatic(East, false);
            economy.SettleTrade();

            Assert.IsNull(Trade.Find(West, East, 0));
            Assert.IsNotNull(Trade.Find(West, Mid, 0));
            Assert.AreEqual(0.4, Trade.SupplyOf(East, 0), Tiny);

            Assert.AreEqual(RouteBlock.None, Trade.CheckOpen(West, East, 0));
            TradeRoute route = Trade.Open(West, East, 0);
            Assert.IsNotNull(route);
            Assert.AreEqual(RouteBlock.AlreadyOpen, Trade.CheckOpen(West, East, 0));
            Assert.IsNull(Trade.Open(West, East, 0));

            economy.SettleTrade();
            Assert.AreEqual(15, route.Amount, Tiny);
            Assert.AreEqual(1, Trade.SupplyOf(East, 0), Tiny);
        }

        [Test]
        public void ARouteItClosed_StaysClosed()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            Trade.SetAutomatic(East, false);
            TradeRoute route = Trade.Find(West, East, 0);

            Assert.IsTrue(Trade.Close(route));
            Assert.IsFalse(Trade.Close(route), "It can only be closed once.");
            Months(2);

            Assert.IsTrue(route.IsClosed);
            Assert.AreEqual(RouteEnd.Closed, closed[0].end);
            Assert.IsNull(Trade.Find(West, East, 0));
            Assert.AreEqual(0.4, Trade.SupplyOf(East, 0), Tiny);
        }

        [Test]
        public void ARouteCannotBeOpened_WithItself_WithAnEnemy_OrForNothing()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            economy.Diplomacy.DeclareWar(East, West);

            Assert.AreEqual(RouteBlock.Invalid, Trade.CheckOpen(West, West, 0));
            Assert.AreEqual(RouteBlock.Invalid, Trade.CheckOpen(West, 7, 0));
            Assert.AreEqual(RouteBlock.Invalid, Trade.CheckOpen(West, Mid, 3));
            Assert.AreEqual(RouteBlock.AtWar, Trade.CheckOpen(West, East, 0));
            Assert.IsNull(Trade.Open(West, East, 0));
        }

        [Test]
        public void ARouteThatCarriesNothing_IsClosedAfterAFewMonths()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            // West's mines give out: it has nothing left to sell.
            map.SetYield(A, 0, 10);
            Months(2);
            Assert.AreEqual(2, Trade.Routes.Count);
            Assert.AreEqual(0, Trade.Find(West, East, 0).Amount, Tiny);

            Months(1);
            Assert.AreEqual(0, Trade.Routes.Count);
            Assert.That(closed.Select(entry => entry.end), Is.All.EqualTo(RouteEnd.Idle));
        }

        [Test]
        public void ACountryThatBuysForItself_KeepsItsRoutesHoweverLittleTheyCarry()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            Trade.SetAutomatic(East, false);

            map.SetYield(A, 0, 10);
            Months(4);

            Assert.IsNotNull(Trade.Find(West, East, 0));
            Assert.IsNull(Trade.Find(West, Mid, 0));
        }

        [Test]
        public void ACountryWithNoLandLeft_TradesNothing()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();

            territory.SetOwner(C, East);
            Months(1);

            Assert.IsNull(Trade.Find(West, Mid, 0));
            Assert.AreEqual(RouteEnd.Gone, closed[0].end);
            Assert.AreEqual(0, Trade.NeedOf(Mid, 0), Tiny);
            Assert.AreEqual(RouteBlock.Invalid, Trade.CheckOpen(West, Mid, 0));
        }

        // ---- Going short ----

        [Test]
        public void ShortOfOre_ACountryBuildsMoreSlowly()
        {
            World(Ore());
            Yields(0, 6, 0, 4);
            Start();

            // East has two fifths of what it needs, West nothing at all.
            Assert.AreEqual(0.4, Trade.SupplyOf(East, 0), Tiny);
            Assert.AreEqual(0.7, Trade.FactorOf(East, ShortageEffect.BuildSpeed), Tiny);
            Assert.AreEqual(0.5, Trade.FactorOf(West, ShortageEffect.BuildSpeed), Tiny);
            Assert.AreEqual(1, Trade.FactorOf(West, ShortageEffect.Income), Tiny);

            Assert.AreEqual(0.7, economy.Infrastructure.SpeedOf(B), Tiny);
            Assert.AreEqual(0.5, economy.Infrastructure.SpeedOf(A), Tiny);
        }

        [Test]
        public void ShortOfGrain_ACountryTakesInLess()
        {
            World(Grain());
            Yields(0, 10, 0, 0);
            Start();

            Assert.AreEqual(50, economy.MonthlyIncomeOf(West), Tiny);
            Assert.AreEqual(210, economy.MonthlyIncomeOf(East), Tiny);

            Months(1);
            Assert.AreEqual(50, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(210, economy.TreasuryOf(East), Tiny);
        }

        [Test]
        public void ShortOfFuel_UnitsCannotBeKeptReady()
        {
            World(Fuel());
            Yields(3, 12.6, 3, 0);
            settings.readinessLoss = 0.15;
            settings.lowestReadiness = 0.1;
            Start();
            Assert.AreEqual(0.5, Trade.SupplyOf(West, 0), Tiny);

            economy.Grant(West, economy.RaiseCostOf(West, Militia));
            MilitaryUnit unit = economy.TryRaise(West, A, Militia);
            Months(2);
            Assert.AreEqual(1, unit.Readiness, Tiny, "It comes out of training ready.");

            Months(1);
            Assert.AreEqual(0.85, unit.Readiness, Tiny);
            Months(5);
            Assert.AreEqual(0.5, unit.Readiness, Tiny, "With half its fuel it is half ready, and no worse.");
            Assert.AreEqual(1, economy.PaidShareOf(West), Tiny, "It was paid in full throughout.");
        }

        [Test]
        public void ShortOfRareEarths_ResearchSlows()
        {
            World(Rare());
            Yields(0, 25.2, 0, 0);
            Start();

            Assert.AreEqual(0.5, economy.ResearchRateOf(West), Tiny);
            Assert.AreEqual(1, economy.ResearchRateOf(East), Tiny);

            Months(2);
            Assert.AreEqual(1, economy.Research.PointsOf(West), Tiny);
            Assert.AreEqual(2, economy.Research.PointsOf(East), Tiny);
        }

        [Test]
        public void AShortage_IsToldWhenItBegins_AndWhenItEnds()
        {
            World(Ore());
            Yields(30, 6, 0, 4);
            Start();
            Months(1);
            CollectionAssert.IsEmpty(shortages);

            economy.Diplomacy.DeclareWar(East, West);
            Months(2);
            CollectionAssert.AreEqual(new[] { (East, 0, true) }, shortages, "Told once, not every month.");

            economy.Diplomacy.MakePeace(East, West);
            Months(2);
            CollectionAssert.AreEqual(new[] { (East, 0, true), (East, 0, false) }, shortages);
        }

        [Test]
        public void SettlingTheFirstRoutes_TellsOfNoShortage()
        {
            World(Ore());
            Yields(0, 6, 0, 4);
            Start();

            CollectionAssert.IsEmpty(shortages, "A country that was short from the start has nothing new to hear.");
            Months(1);
            CollectionAssert.IsEmpty(shortages);
        }

        // ---- Building ----

        [Test]
        public void WorksInAProvince_RaiseWhatItYields()
        {
            World(Ore());
            rules.buildings.Add(new BuildingType
            {
                id = "mine", name = "Mine", cost = 10, months = 1, maxLevel = 2,
                effects = new[] { new BuildingEffect(EffectKind.Extraction, 50) },
            });
            int mine = rules.buildings.Count - 1;
            Yields(30, 6, 0, 4);
            Start();

            economy.Grant(West, 10);
            Assert.IsTrue(economy.TryBuild(West, A, mine));
            Months(1);

            Assert.AreEqual(45, Trade.YieldOfProvince(A, 0), Tiny);
            Assert.AreEqual(45, Trade.ProductionOf(West, 0), Tiny);
        }
    }
}
