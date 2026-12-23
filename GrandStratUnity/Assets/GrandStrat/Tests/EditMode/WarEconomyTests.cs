using System.Collections.Generic;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class WarAiTests
    {
        const int West = WarMap.West, East = WarMap.East;
        WarWorld world;
        WarAi ai;
        readonly List<Front> fronts = new List<Front>();

        [SetUp]
        public void SetUp()
        {
            world = new WarWorld();
            ai = new WarAi(world.Provinces, world.Territory, world.Diplomacy, world.Fronts, world.Settings) { Player = West };
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        static int P(int x, int y) => WarMap.P(x, y);

        Front FrontOf(int country)
        {
            world.Fronts.GetFrontsOf(country, fronts);
            return fronts.Count > 0 ? fronts[0] : null;
        }

        [Test]
        public void ACountryAtPeace_DrawsNoFront()
        {
            world.Militia(East, P(5, 1));

            ai.AdvanceDay();

            Assert.AreEqual(0, world.Fronts.All.Count);
        }

        [Test]
        public void ACountryAtWar_MansALineAlongTheBorder()
        {
            MilitaryUnit a = world.Militia(East, P(5, 1)), b = world.Militia(East, P(5, 1));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Front front = FrontOf(East);
            Assert.IsNotNull(front);
            CollectionAssert.AreEquivalent(new[] { P(3, 0), P(3, 1), P(3, 2) }, front.Line);
            CollectionAssert.AreEquivalent(new[] { a, b }, front.Units);
            Assert.AreEqual(1, world.Fronts.All.Count, "One front, however often it thinks.");
            ai.AdvanceDay();
            Assert.AreEqual(1, world.Fronts.All.Count);
        }

        [Test]
        public void ThePlayersCountry_IsLeftToThePlayer()
        {
            world.Militia(West, P(0, 1));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.IsNull(FrontOf(West));
            Assert.IsNotNull(FrontOf(East));
        }

        [Test]
        public void TheStrongerSide_Advances()
        {
            for (int i = 0; i < 3; i++) world.Militia(East, P(5, 1));
            world.Militia(West, P(2, 1));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.AreEqual(FrontOrder.Advance, FrontOf(East).Order);
        }

        [Test]
        public void AnEvenMatchAcrossTheLine_Holds()
        {
            world.Militia(East, P(5, 1));
            world.Militia(West, P(2, 1));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.AreEqual(FrontOrder.Hold, FrontOf(East).Order);
        }

        [Test]
        public void ABorderNobodyStandsOn_IsAttacked_HoweverLargeTheArmyBehindIt()
        {
            world.Militia(East, P(5, 1));
            for (int i = 0; i < 3; i++) world.Militia(West, P(0, 1));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.AreEqual(FrontOrder.Advance, FrontOf(East).Order);
        }

        [Test]
        public void ACountryWithNoArmy_Holds()
        {
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.AreEqual(FrontOrder.Hold, FrontOf(East).Order);
        }

        [Test]
        public void Orders_AreThoughtOverOnceAWeek()
        {
            world.Militia(East, P(5, 1));
            MilitaryUnit theirs = world.Militia(West, P(2, 1));
            world.Diplomacy.DeclareWar(West, East);
            ai.AdvanceDay();

            world.Forces.Disband(theirs);
            for (int day = 0; day < 6; day++) ai.AdvanceDay();
            Assert.AreEqual(FrontOrder.Hold, FrontOf(East).Order);
            ai.AdvanceDay();

            Assert.AreEqual(FrontOrder.Advance, FrontOf(East).Order);
        }

        [Test]
        public void AFrontItsPlayerLeftBehind_IsBrokenUp_AndItsUnitsUsed()
        {
            MilitaryUnit unit = world.Militia(East, P(5, 1));
            Front left = world.Fronts.Create(East, new[] { P(5, 0), P(5, 1) });
            Assert.IsTrue(world.Fronts.Assign(unit, left));
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.IsTrue(left.IsDissolved, "Nobody is there to give it orders.");
            world.Fronts.GetFrontsOf(East, fronts);
            Assert.AreEqual(1, fronts.Count);
            CollectionAssert.Contains(fronts[0].Units, unit);
        }

        [Test]
        public void AFrontItsPlayerLeftBehind_IsBrokenUp_AtPeaceToo()
        {
            Front left = world.Fronts.Create(East, new[] { P(5, 0), P(5, 1) });

            ai.AdvanceDay();

            Assert.IsTrue(left.IsDissolved);
            Assert.AreEqual(0, world.Fronts.All.Count);
        }

        [Test]
        public void ThePlayersFronts_AreLeftAlone()
        {
            Front theirs = world.Fronts.Create(West, new[] { P(2, 0), P(2, 1) });
            world.Diplomacy.DeclareWar(West, East);

            ai.AdvanceDay();

            Assert.IsFalse(theirs.IsDissolved);
        }

        [Test]
        public void TheLine_FollowsTheBorder()
        {
            world.Diplomacy.DeclareWar(West, East);
            ai.AdvanceDay();

            world.Territory.SetOwner(P(2, 1), East);
            ai.AdvanceDay();

            CollectionAssert.AreEquivalent(new[] { P(2, 1), P(3, 0), P(3, 2) }, FrontOf(East).Line);
        }

        [Test]
        public void UnitsThatBecomeFree_JoinTheFront()
        {
            world.Diplomacy.DeclareWar(West, East);
            ai.AdvanceDay();

            MilitaryUnit late = world.Militia(East, P(5, 1));
            ai.AdvanceDay();

            CollectionAssert.Contains(FrontOf(East).Units, late);
        }

        [Test]
        public void AtPeace_TheFrontIsBrokenUp()
        {
            MilitaryUnit unit = world.Militia(East, P(5, 1));
            world.Diplomacy.DeclareWar(West, East);
            ai.AdvanceDay();

            world.Diplomacy.MakePeace(West, East);
            ai.AdvanceDay();

            Assert.AreEqual(0, world.Fronts.All.Count);
            Assert.IsNull(unit.Front);
        }

        [Test]
        public void TheAi_FightsAWarToItsEnd()
        {
            // East has three brigades to West's none, and West's player gives no orders.
            for (int i = 0; i < 3; i++) world.Militia(East, P(3, 1));
            world.Diplomacy.DeclareWar(East, West);

            for (int day = 0; day < 400 && world.Territory.ProvincesOf(West).Count > 0; day++)
            {
                ai.AdvanceDay();
                world.Fronts.AdvanceDay();
            }

            Assert.AreEqual(0, world.Territory.ProvincesOf(West).Count);
            Assert.IsFalse(world.Diplomacy.AtWar(East, West));
        }
    }

    public class WarEconomyTests
    {
        const int West = WarMap.West, East = WarMap.East, North = WarMap.North;
        const int Militia = TestRules.Militia, Guards = TestRules.Guards;

        List<ProvinceDefinition> provinces;
        Territory territory;
        EconomySettings settings;
        WorldEconomy economy;

        [SetUp]
        public void SetUp()
        {
            provinces = WarMap.Provinces();
            territory = WarMap.CreateTerritory(provinces);

            // Round numbers. Each side holds nine provinces of a million people making 12,000, and a
            // tenth of output is income: 900 a month. A militia brigade costs 4 a month to keep and a
            // guards division 9. Half a month's income may go on the army it starts with.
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
                soldierPay = 2,
                armyCapacity = 4,
                armyCapacityPerRootMillion = 0,
                lowestReadiness = 0.1,
                standingArmyBudget = 0.5,
                marchKmPerDay = 60,
                provinceGarrison = 0,
                defencePerPoint = 0.5,
                advanceRate = 0.5,
                battleWear = 0.1,
                attackReadiness = 0.3,
                casualtyShare = 0.5,
            };
            Create();
        }

        void Create()
        {
            economy?.Dispose();
            economy = new WorldEconomy(provinces, territory, settings, TestRules.Create());
        }

        [TearDown]
        public void TearDown() => economy.Dispose();

        static int P(int x, int y) => WarMap.P(x, y);

        List<MilitaryUnit> UnitsOf(int country) => economy.Forces.Units.Where(unit => unit.Country == country).ToList();

        [Test]
        public void NoCountryHasAnArmy_UntilTheyAreMustered()
        {
            Assert.AreEqual(0, economy.Forces.Units.Count);
            Assert.AreEqual(0, economy.Fronts.All.Count);
            Assert.IsFalse(economy.Diplomacy.AnyWar);
        }

        [Test]
        public void StandingArmies_FillACountrysBases()
        {
            int mustered = economy.MusterStandingArmies();

            Assert.AreEqual(8, mustered, "Four for West and four for East.");
            List<MilitaryUnit> units = UnitsOf(West);
            Assert.AreEqual(4, units.Count);
            foreach (MilitaryUnit unit in units)
            {
                Assert.AreEqual(Militia, unit.Type);
                Assert.AreEqual(UnitStatus.Active, unit.Status);
                Assert.AreEqual(1, unit.Readiness, 1e-9);
                Assert.AreEqual(West, territory.OwnerOf(unit.Province));
            }

            Assert.AreEqual(0, UnitsOf(North).Count, "A country with no land has no army.");
        }

        [Test]
        public void StandingArmies_AreAlreadyPaidForAndManned()
        {
            economy.MusterStandingArmies();

            Assert.AreEqual(0, economy.TreasuryOf(West), 1e-9, "They cost nothing to raise.");
            Assert.AreEqual(86000, economy.ManpowerOf(West), "Ninety thousand can serve, and four thousand are serving.");
            Assert.AreEqual(86000, economy.ManpowerCapOf(West));
        }

        [Test]
        public void StandingArmies_AreTheBestACountryCanRaise()
        {
            economy.Research.GiveHeadStart(West, 100000);
            Assert.IsTrue(economy.Research.HasUnlockedUnit(West, Guards), "West should know how to raise guards.");

            economy.MusterStandingArmies();

            Assert.AreEqual(4, UnitsOf(West).Count);
            Assert.IsTrue(UnitsOf(West).All(unit => unit.Type == Guards));
            Assert.IsTrue(UnitsOf(East).All(unit => unit.Type == Militia));
        }

        [Test]
        public void StandingArmies_StayWithinTheBudget()
        {
            // Ten a month pays for two brigades at four each.
            settings.standingArmyBudget = 10.0 / 900;
            Create();

            economy.MusterStandingArmies();

            Assert.AreEqual(2, UnitsOf(West).Count);
            Assert.LessOrEqual(economy.UpkeepOf(West), 10 + 1e-9);
        }

        [Test]
        public void WhenMoneyRunsOutBeforeRoom_ACountryKeepsTheStrongestArmyItCan()
        {
            // Room for ten, and 49 a month. Five guards divisions at nine make 125 between them, where
            // ten militia brigades at four would make 100.
            settings.armyCapacity = 10;
            settings.standingArmyBudget = 49.0 / 900;
            Create();
            economy.Research.GiveHeadStart(West, 100000);

            economy.MusterStandingArmies();

            Assert.AreEqual(5, UnitsOf(West).Count(unit => unit.Type == Guards));
            Assert.AreEqual(1, UnitsOf(West).Count(unit => unit.Type == Militia), "The four left over keep a brigade.");
            Assert.LessOrEqual(economy.UpkeepOf(West), 49 + 1e-9);
            Assert.AreEqual(10, UnitsOf(East).Count, "East knows only militia, and fills its room with them.");
        }

        [Test]
        public void StandingArmies_NeedTheMen()
        {
            settings.manpowerShare = 0.0002;    // 1,800 who can serve: one brigade of a thousand, and no second
            Create();

            economy.MusterStandingArmies();

            Assert.AreEqual(1, UnitsOf(West).Count);
        }

        [Test]
        public void MusteringASecondTime_AddsNothing()
        {
            economy.MusterStandingArmies();

            Assert.AreEqual(0, economy.MusterStandingArmies());
            Assert.AreEqual(8, economy.Forces.Units.Count);
        }

        [Test]
        public void StandingArmies_AreSpreadOverTheMostPopulousProvinces()
        {
            provinces[P(1, 2)].population = 5000000;
            provinces[P(0, 0)].population = 4000000;
            provinces[P(2, 1)].population = 3000000;
            provinces[P(1, 0)].population = 2000000;
            Create();

            economy.MusterStandingArmies();

            CollectionAssert.AreEquivalent(new[] { P(1, 2), P(0, 0), P(2, 1), P(1, 0) },
                UnitsOf(West).Select(unit => unit.Province).ToList(), "One to a province, and four units for nine provinces.");
        }

        [Test]
        public void AnArmyWithMoreUnitsThanProvinces_GoesRoundThemAgain()
        {
            settings.armyCapacity = 12;        // and nine provinces
            provinces[P(1, 2)].population = 5000000;
            provinces[P(0, 0)].population = 4000000;
            provinces[P(2, 1)].population = 3000000;
            Create();

            economy.MusterStandingArmies();

            Assert.AreEqual(12, UnitsOf(West).Count);
            foreach (int province in territory.ProvincesOf(West))
            {
                bool populous = province == P(1, 2) || province == P(0, 0) || province == P(2, 1);
                Assert.AreEqual(populous ? 2 : 1, UnitsOf(West).Count(unit => unit.Province == province), provinces[province].name);
            }
        }

        [Test]
        public void ALargerCountry_StartsWithALargerArmy()
        {
            // Two units for the root of each million people: West and East have nine million each.
            settings.armyCapacity = 1;
            settings.armyCapacityPerRootMillion = 2;
            provinces[P(0, 0)].population = 8000000;       // and West sixteen
            Create();

            economy.MusterStandingArmies();

            Assert.AreEqual(9, UnitsOf(West).Count, "One, and two for each of the four in the root of sixteen.");
            Assert.AreEqual(7, UnitsOf(East).Count, "One, and two for each of the three in the root of nine.");
        }

        [Test]
        public void ADay_MovesTheFronts()
        {
            economy.Diplomacy.DeclareWar(West, East);
            MilitaryUnit unit = economy.Forces.Muster(West, P(2, 1), Militia);
            Front front = economy.Fronts.Create(West, new[] { P(2, 1) });
            economy.Fronts.AssignIdle(front);
            economy.Fronts.SetOrder(front, FrontOrder.Advance);

            economy.AdvanceDay();
            economy.AdvanceDay();

            Assert.AreEqual(West, territory.OwnerOf(P(3, 1)));
            Assert.AreEqual(P(3, 1), unit.Province);
            Assert.AreEqual(2, economy.DaysPassed);
        }

        [Test]
        public void MenLostInBattle_ComeOutOfTheCountrysManpower()
        {
            economy.PlayerCountry = West;
            economy.Diplomacy.DeclareWar(West, East);
            economy.Forces.Muster(West, P(2, 1), Militia);
            economy.Forces.Muster(West, P(2, 1), Militia);
            economy.Forces.Muster(East, P(3, 1), Militia);
            Front front = economy.Fronts.Create(West, new[] { P(2, 1) });
            economy.Fronts.AssignIdle(front);
            economy.Fronts.SetOrder(front, FrontOrder.Advance);
            long west = economy.ManpowerOf(West), east = economy.ManpowerOf(East);

            economy.AdvanceDay();

            // As in the battle tests: two against one costs the two a fifteenth each and the one two fifteenths, and half of that is men.
            Assert.AreEqual(west - 67, economy.ManpowerOf(West), 1);
            Assert.AreEqual(east - 67, economy.ManpowerOf(East), 1);
        }

        [Test]
        public void TheOtherCountries_FightTheirOwnWars()
        {
            economy.PlayerCountry = West;
            economy.MusterStandingArmies();
            economy.Diplomacy.DeclareWar(West, East);

            economy.AdvanceDay();

            var fronts = new List<Front>();
            economy.Fronts.GetFrontsOf(East, fronts);
            Assert.AreEqual(1, fronts.Count);
            Assert.AreEqual(4, fronts[0].Units.Count);
            economy.Fronts.GetFrontsOf(West, fronts);
            Assert.AreEqual(0, fronts.Count, "The player gives West's orders.");
        }

        [Test]
        public void TakingAProvince_TakesItsIncome()
        {
            double before = economy.MonthlyIncomeOf(West);
            economy.Diplomacy.DeclareWar(West, East);
            economy.Forces.Muster(West, P(2, 1), Militia);
            Front front = economy.Fronts.Create(West, new[] { P(2, 1) });
            economy.Fronts.AssignIdle(front);
            economy.Fronts.SetOrder(front, FrontOrder.Advance);

            economy.AdvanceDay();
            economy.AdvanceDay();

            Assert.AreEqual(before + 50, economy.MonthlyIncomeOf(West), 1e-6, "An occupied province pays half.");
        }
    }
}
