using System;
using System.Collections.Generic;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class GameClockTests
    {
        GameClock clock;
        List<DateTime> days;
        List<DateTime> months;

        static DateTime Day(int year, int month, int day)
        {
            return new DateTime(year, month, day);
        }

        [SetUp]
        public void SetUp()
        {
            // Two, eight or thirty days to the second.
            clock = new GameClock(Day(2026, 1, 1), 2, 8, 30);
            days = new List<DateTime>();
            months = new List<DateTime>();
            clock.DayPassed += days.Add;
            clock.MonthPassed += months.Add;
        }

        [Test]
        public void StartsPaused_OnItsFirstDay_AtTheSlowestSpeed()
        {
            Assert.IsTrue(clock.Paused);
            Assert.AreEqual(Day(2026, 1, 1), clock.Date);
            Assert.AreEqual(1, clock.Speed);
            Assert.AreEqual(3, clock.SpeedCount);
            Assert.AreEqual(0, clock.DaysPassed);
        }

        [Test]
        public void WhilePaused_NoTimePasses()
        {
            Assert.AreEqual(0, clock.Advance(100f));

            Assert.AreEqual(Day(2026, 1, 1), clock.Date);
            CollectionAssert.IsEmpty(days);
        }

        [Test]
        public void Running_DaysPassAtTheChosenSpeed()
        {
            clock.Paused = false;

            Assert.AreEqual(2, clock.Advance(1f));

            Assert.AreEqual(Day(2026, 1, 3), clock.Date);
            Assert.AreEqual(2, clock.DaysPassed);
            CollectionAssert.AreEqual(new[] { Day(2026, 1, 2), Day(2026, 1, 3) }, days);
        }

        [Test]
        public void PartsOfADay_AddUp()
        {
            clock.Paused = false;

            Assert.AreEqual(0, clock.Advance(0.25f));
            Assert.AreEqual(1, clock.Advance(0.25f));
            Assert.AreEqual(Day(2026, 1, 2), clock.Date);
        }

        [Test]
        public void Speed_IsOneOfTheStepsGiven()
        {
            clock.Paused = false;

            clock.Speed = 3;
            Assert.AreEqual(30f, clock.DaysPerSecond);
            Assert.AreEqual(3, clock.Advance(0.1f));

            clock.Speed = 9;
            Assert.AreEqual(3, clock.Speed);

            clock.Speed = 0;
            Assert.AreEqual(1, clock.Speed);
            Assert.AreEqual(2f, clock.DaysPerSecond);
        }

        [Test]
        public void ANewMonth_IsAnnouncedOnItsFirstDay()
        {
            clock.Step(30);
            Assert.AreEqual(Day(2026, 1, 31), clock.Date);
            CollectionAssert.IsEmpty(months);

            clock.Step(1);
            CollectionAssert.AreEqual(new[] { Day(2026, 2, 1) }, months);

            clock.Step(28);
            CollectionAssert.AreEqual(new[] { Day(2026, 2, 1), Day(2026, 3, 1) }, months);
            Assert.AreEqual(59, days.Count);
        }

        [Test]
        public void TheDay_IsAnnouncedBeforeTheMonthItOpens()
        {
            var order = new List<string>();
            clock.DayPassed += date => order.Add("day " + date.Day);
            clock.MonthPassed += date => order.Add("month " + date.Month);

            clock.Step(31);

            Assert.AreEqual("day 1", order[order.Count - 2]);
            Assert.AreEqual("month 2", order[order.Count - 1]);
        }

        [Test]
        public void Stepping_WorksWhilePaused()
        {
            clock.Step();

            Assert.IsTrue(clock.Paused);
            Assert.AreEqual(Day(2026, 1, 2), clock.Date);
        }

        [Test]
        public void ALongFrame_DoesNotRaceAhead()
        {
            clock.Paused = false;
            clock.Speed = 3;

            // Ten seconds at thirty days a second would be most of a year.
            Assert.AreEqual(GameClock.MaxDaysPerAdvance, clock.Advance(10f));

            // What didn't fit is dropped, not saved up for the next frame.
            Assert.AreEqual(0, clock.Advance(0f));
        }

        [Test]
        public void AClock_NeedsASpeed()
        {
            Assert.Throws<ArgumentException>(() => new GameClock(Day(2026, 1, 1), new float[0]));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameClock(Day(2026, 1, 1), 2, 0));
        }
    }

    /// <summary>What countries earn from the provinces they hold, and what they can spend.</summary>
    public class WorldEconomyTests
    {
        const int A = TestMap.A, B = TestMap.B, C = TestMap.C, D = TestMap.D;
        const int West = TestMap.West, East = TestMap.East, Mid = TestMap.Mid;

        Territory territory;
        EconomySettings settings;
        WorldEconomy economy;
        int changes;

        const int Road = TestRules.Road, Mill = TestRules.Mill, Port = TestRules.Port, Lab = TestRules.Lab;
        const int Barracks = TestRules.Barracks, Fort = TestRules.Fort;
        const int Walls = TestRules.Walls, Towers = TestRules.Towers;

        // West holds A. East holds B and D. Mid holds C, an enclave in B.
        static List<ProvinceDefinition> Provinces() => TestRules.Provinces();

        [SetUp]
        public void SetUp()
        {
            territory = TestMap.CreateTerritory();

            // Round numbers: a tenth of output is income, a hundredth of the people can serve,
            // and every country makes one research point a month whatever its size.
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
            };
            Create();
        }

        void Create()
        {
            economy?.Dispose();
            economy = new WorldEconomy(Provinces(), territory, settings, TestRules.Create());
            changes = 0;
            economy.Changed += () => changes++;
        }

        [TearDown]
        public void TearDown()
        {
            economy?.Dispose();
            economy = null;
        }

        void Months(int count)
        {
            for (int month = 0; month < count; month++) economy.AdvanceMonth();
        }

        [Test]
        public void ACountry_IsWhatItsProvincesAre()
        {
            Assert.AreEqual(1000000, economy.PopulationOf(West));
            Assert.AreEqual(2500000, economy.PopulationOf(East));
            Assert.AreEqual(12000, economy.OutputOf(West));
            Assert.AreEqual(25200, economy.OutputOf(East));
            Assert.AreEqual(6000, economy.OutputOf(Mid));
        }

        [Test]
        public void Income_IsAShareOfOutput()
        {
            Assert.AreEqual(1200, economy.IncomeOf(West));
            Assert.AreEqual(100, economy.MonthlyIncomeOf(West));
            Assert.AreEqual(210, economy.MonthlyIncomeOf(East));
            Assert.AreEqual(1200, economy.IncomeOfProvince(A));
        }

        [Test]
        public void EachMonth_IncomeIsBanked()
        {
            Assert.AreEqual(0, economy.TreasuryOf(West));

            economy.AdvanceMonth();
            Assert.AreEqual(100, economy.TreasuryOf(West));
            Assert.AreEqual(210, economy.TreasuryOf(East));

            economy.AdvanceMonth();
            Assert.AreEqual(200, economy.TreasuryOf(West));
            Assert.AreEqual(2, economy.MonthsPassed);
        }

        [Test]
        public void ACountry_StartsWithSomeMonthsOfIncomeInHand()
        {
            settings.startingTreasuryMonths = 6;
            Create();

            Assert.AreEqual(600, economy.TreasuryOf(West));
            Assert.AreEqual(1260, economy.TreasuryOf(East));
        }

        [Test]
        public void AnOccupiedProvince_YieldsLess()
        {
            territory.SetOwner(A, East);

            // The land and its people are East's now, and count in full...
            Assert.AreEqual(3500000, economy.PopulationOf(East));
            Assert.AreEqual(37200, economy.OutputOf(East));
            Assert.AreEqual(0, economy.OutputOf(West));

            // ...but only half of what A produces reaches its occupier.
            Assert.AreEqual(600, economy.IncomeOfProvince(A));
            Assert.AreEqual(2520 + 600, economy.IncomeOf(East));
            Assert.AreEqual(0, economy.IncomeOf(West));

            economy.AdvanceMonth();
            Assert.AreEqual(260, economy.TreasuryOf(East));
            Assert.AreEqual(0, economy.TreasuryOf(West));
        }

        [Test]
        public void ARetakenProvince_YieldsInFullAgain()
        {
            territory.SetOwner(A, East);
            territory.SetOwner(A, West);

            Assert.AreEqual(1200, economy.IncomeOf(West));
            Assert.AreEqual(2520, economy.IncomeOf(East));
        }

        [Test]
        public void Manpower_ComesFromACountrysOwnPeople()
        {
            Assert.AreEqual(10000, economy.ManpowerCapOf(West));
            Assert.AreEqual(25000, economy.ManpowerCapOf(East));
            Assert.AreEqual(10000, economy.ManpowerOfProvince(A));

            territory.SetOwner(A, East);

            // The people of an occupied province don't serve their occupier.
            Assert.AreEqual(25000, economy.ManpowerCapOf(East));
            Assert.AreEqual(0, economy.ManpowerCapOf(West));
            Assert.AreEqual(0, economy.ManpowerOfProvince(A));
        }

        [Test]
        public void Manpower_StartsFull_AndComesBackOverTime()
        {
            Assert.AreEqual(10000, economy.ManpowerOf(West));

            Assert.IsTrue(economy.TrySpend(West, 0, 5000));
            Assert.AreEqual(5000, economy.ManpowerOf(West));

            // A tenth of the full number returns each month.
            economy.AdvanceMonth();
            Assert.AreEqual(6000, economy.ManpowerOf(West));

            for (int month = 0; month < 6; month++) economy.AdvanceMonth();
            Assert.AreEqual(10000, economy.ManpowerOf(West), "It stops when everyone is back.");
        }

        [Test]
        public void ACountryThatLosesLand_KeepsTheMenItHas()
        {
            territory.SetOwner(D, Mid);

            Assert.AreEqual(20000, economy.ManpowerCapOf(East));
            Assert.AreEqual(25000, economy.ManpowerOf(East));

            economy.AdvanceMonth();
            Assert.AreEqual(25000, economy.ManpowerOf(East), "No more join, and nobody is sent home.");
        }

        [Test]
        public void Spending_NeedsTheMoneyAndTheMen()
        {
            settings.startingTreasuryMonths = 6;
            Create();

            Assert.IsTrue(economy.CanAfford(West, 600, 10000));
            Assert.IsFalse(economy.CanAfford(West, 600.5));
            Assert.IsFalse(economy.CanAfford(West, 0, 10001));

            Assert.IsFalse(economy.TrySpend(West, 601));
            Assert.IsFalse(economy.TrySpend(West, 100, 20000));
            Assert.AreEqual(600, economy.TreasuryOf(West), "A purchase that fails costs nothing.");
            Assert.AreEqual(10000, economy.ManpowerOf(West));
            Assert.AreEqual(0, changes);

            Assert.IsTrue(economy.TrySpend(West, 250, 4000));
            Assert.AreEqual(350, economy.TreasuryOf(West));
            Assert.AreEqual(6000, economy.ManpowerOf(West));
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void Amounts_CannotBeNegative()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => economy.TrySpend(West, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => economy.TrySpend(West, 0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => economy.Grant(West, -1));
        }

        [Test]
        public void AGrant_AddsMoneyAndMen()
        {
            economy.Grant(West, 50, 100);

            Assert.AreEqual(50, economy.TreasuryOf(West));
            Assert.AreEqual(10100, economy.ManpowerOf(West), "A grant may go over the usual limit.");
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void NoCountry_HasNothing()
        {
            Assert.AreEqual(0, economy.PopulationOf(-1));
            Assert.AreEqual(0, economy.OutputOf(3));
            Assert.AreEqual(0, economy.TreasuryOf(-1));
            Assert.AreEqual(0, economy.ManpowerOf(99));
            Assert.IsFalse(economy.CanAfford(-1, 0));
            Assert.IsFalse(economy.TrySpend(-1, 0));
            Assert.IsFalse(economy.TryBuild(-1, A, Road));
            Assert.IsFalse(economy.TryBuild(West, -1, Road));
            Assert.IsFalse(economy.TryBuild(West, A, -1));
            Assert.AreEqual(BuildBlock.NotHeld, economy.CheckBuild(West, 9, Road));
            Assert.IsFalse(economy.TryResearch(-1, Walls));
            Assert.IsFalse(economy.TryResearch(West, 9));
            Assert.AreEqual(0, economy.OutputOfProvince(-1));
            Assert.AreEqual(0, economy.ResearchOfProvince(4));
            Assert.AreEqual(0, economy.ResearchRateOf(-1));
            Assert.AreEqual(0, economy.ResearchRateOf(3));
        }

        // ---- Building ----

        [Test]
        public void ABuilding_IsPaidForAtTheStart_AndWorksWhenItIsFinished()
        {
            economy.Grant(West, 1000);
            changes = 0;

            Assert.AreEqual(BuildBlock.None, economy.CheckBuild(West, A, Mill));
            Assert.IsTrue(economy.TryBuild(West, A, Mill));

            Assert.AreEqual(880, economy.TreasuryOf(West));     // a mill costs a hundredth of the province's 12,000
            Assert.AreEqual(Mill, economy.Infrastructure.BuildingIn(A));
            Assert.AreEqual(12000, economy.OutputOfProvince(A), "It adds nothing while it is going up.");
            Assert.AreEqual(1, changes);

            Months(3);

            Assert.AreEqual(1, economy.Infrastructure.LevelOf(A, Mill));
            Assert.AreEqual(13200, economy.OutputOfProvince(A), 1e-9);
            Assert.AreEqual(13200, economy.OutputOf(West), 1e-9);
            Assert.AreEqual(110, economy.MonthlyIncomeOf(West), 1e-9);
            Assert.AreEqual(880 + 300, economy.TreasuryOf(West), 1e-9, "Three months at the old income: the mill opened at the end of the third.");
        }

        [Test]
        public void ABuilding_NeedsTheMoney()
        {
            economy.Grant(West, 119);
            changes = 0;

            Assert.AreEqual(BuildBlock.CannotAfford, economy.CheckBuild(West, A, Mill));
            Assert.IsFalse(economy.TryBuild(West, A, Mill));

            Assert.AreEqual(119, economy.TreasuryOf(West));
            Assert.AreEqual(-1, economy.Infrastructure.BuildingIn(A));
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void SomeBuildings_NeedResearch()
        {
            economy.Grant(West, 1000);

            Assert.AreEqual(BuildBlock.NotResearched, economy.CheckBuild(West, A, Fort));
            Assert.IsFalse(economy.TryBuild(West, A, Fort));
            Assert.AreEqual(1000, economy.TreasuryOf(West));

            economy.Research.GiveHeadStart(West, 100);

            Assert.AreEqual(BuildBlock.None, economy.CheckBuild(West, A, Fort));
            Assert.IsTrue(economy.TryBuild(West, A, Fort));
            Assert.AreEqual(970, economy.TreasuryOf(West));
        }

        [Test]
        public void OnlyTheHolder_Builds()
        {
            economy.Grant(East, 100000);

            Assert.AreEqual(BuildBlock.NotHeld, economy.CheckBuild(East, A, Road));
            Assert.IsFalse(economy.TryBuild(East, A, Road));

            territory.SetOwner(A, East);
            Assert.IsTrue(economy.TryBuild(East, A, Road), "An occupier may build too.");
        }

        [Test]
        public void WhatStandsInTheWay_IsNamedMostLastingFirst()
        {
            // With no money at all, the reason given is still the one that money wouldn't fix.
            Assert.AreEqual(BuildBlock.NeedsCoast, economy.CheckBuild(Mid, C, Port));
            Assert.AreEqual(BuildBlock.NotResearched, economy.CheckBuild(West, A, Fort));
            Assert.AreEqual(BuildBlock.CannotAfford, economy.CheckBuild(West, A, Road));

            economy.Grant(West, 1000);
            economy.TryBuild(West, A, Road);
            Assert.AreEqual(BuildBlock.Busy, economy.CheckBuild(West, A, Mill));
            Assert.AreEqual(BuildBlock.NotResearched, economy.CheckBuild(West, A, Fort), "Research first: that is what to do about it.");
        }

        [Test]
        public void Buildings_StayWithTheLand()
        {
            economy.Grant(West, 1000);
            economy.TryBuild(West, A, Mill);
            Months(3);

            territory.SetOwner(A, East);

            Assert.AreEqual(1, economy.Infrastructure.LevelOf(A, Mill));
            Assert.AreEqual(13200, economy.OutputOfProvince(A), 1e-9);
            Assert.AreEqual(25200 + 13200, economy.OutputOf(East), 1e-9);
            Assert.AreEqual(2520 + 660, economy.IncomeOf(East), 1e-9, "Half of what the province and its mill produce.");
        }

        [Test]
        public void WhatWasBeingBuilt_IsLostWithTheProvince_AndNotPaidBack()
        {
            economy.Grant(West, 1000);
            economy.TryBuild(West, A, Mill);

            territory.SetOwner(A, East);

            Assert.AreEqual(-1, economy.Infrastructure.BuildingIn(A));
            Assert.AreEqual(880, economy.TreasuryOf(West));
        }

        [Test]
        public void ABarracks_CallsUpMoreOfTheProvince()
        {
            economy.Grant(West, 1000);
            economy.TryBuild(West, A, Barracks);
            Months(1);

            Assert.AreEqual(11000, economy.ManpowerOfProvince(A));
            Assert.AreEqual(11000, economy.ManpowerCapOf(West));
            Assert.AreEqual(10000, economy.ManpowerOf(West), "The extra men have still to arrive.");

            Months(1);
            Assert.AreEqual(11000, economy.ManpowerOf(West));
        }

        // ---- Research ----

        [Test]
        public void Research_GrowsWithACountrysOutput_ButNotInStep()
        {
            settings.researchPerRootBillion = 2;
            Create();

            // West produces 12 billion and Mid 6: half the output is well over half the research.
            Assert.AreEqual(1 + 2 * Math.Sqrt(12), economy.ResearchRateOf(West), 1e-9);
            Assert.AreEqual(1 + 2 * Math.Sqrt(6), economy.ResearchRateOf(Mid), 1e-9);
        }

        [Test]
        public void Research_CountsOccupiedLandForLess()
        {
            settings.researchPerRootBillion = 2;
            Create();

            territory.SetOwner(C, West);

            Assert.AreEqual(1 + 2 * Math.Sqrt(12 + 3), economy.ResearchRateOf(West), 1e-9);
            Assert.AreEqual(0, economy.ResearchRateOf(Mid), "A country with no land does no research.");
        }

        [Test]
        public void Research_ComesFromBuildingsToo()
        {
            economy.Grant(East, 1000);
            economy.TryBuild(East, B, Lab);
            Months(1);

            // A lab makes two points, and one more for every 100,000 of its province's 24,000.
            Assert.AreEqual(2.24, economy.ResearchOfProvince(B), 1e-9);
            Assert.AreEqual(1 + 2.24, economy.ResearchRateOf(East), 1e-9);

            territory.SetOwner(B, West);

            Assert.AreEqual(1.12, economy.ResearchOfProvince(B), 1e-9, "An occupier gets half.");
            Assert.AreEqual(1 + 1.12, economy.ResearchRateOf(West), 1e-9);
            Assert.AreEqual(1, economy.ResearchRateOf(East), 1e-9);
        }

        [Test]
        public void EachMonth_ResearchMovesOn()
        {
            changes = 0;
            Assert.IsTrue(economy.TryResearch(West, Walls));
            Assert.AreEqual(1, changes);
            Assert.AreEqual(Walls, economy.Research.ActiveOf(West));

            Months(40);
            Assert.AreEqual(40, economy.Research.PointsOf(West), 1e-9);
            Assert.IsFalse(economy.Research.IsResearched(West, Walls));

            Months(60);
            Assert.IsTrue(economy.Research.IsResearched(West, Walls));
            Assert.AreEqual(-1, economy.Research.ActiveOf(West));
        }

        [Test]
        public void ATechnology_ThatCannotBeStarted_ChangesNothing()
        {
            changes = 0;

            Assert.IsFalse(economy.TryResearch(West, Towers), "Towers build on walls.");
            Assert.AreEqual(0, changes);
            Assert.AreEqual(-1, economy.Research.ActiveOf(West));
        }

        [Test]
        public void WithNoProject_ResearchIsSavedForAFewMonthsOnly()
        {
            Months(10);

            Assert.AreEqual(3, economy.Research.PointsOf(West), 1e-9);
        }

        [Test]
        public void ACountry_StartsWithWhatItWouldHaveResearchedAlready()
        {
            settings.headStartMonths = 150;
            Create();

            // 150 points: enough for walls at 100, not for towers at 200 after them.
            Assert.IsTrue(economy.Research.IsResearched(West, Walls));
            Assert.IsFalse(economy.Research.IsResearched(West, Towers));
            Assert.AreEqual(50, economy.Research.PointsOf(West), 1e-9);
            Assert.AreEqual(BuildBlock.CannotAfford, economy.CheckBuild(West, A, Fort), "It knows how; it hasn't the money.");
        }

        [Test]
        public void WithNoRulesGiven_TheGamesOwnAreUsed()
        {
            var plain = new WorldEconomy(Provinces(), territory, settings);

            Assert.AreEqual(DefaultRules.Create().buildings.Count, plain.Rules.buildings.Count);
            Assert.AreEqual(DefaultRules.Create().technologies.Count, plain.Research.TechnologyCount);
            plain.Dispose();
        }

        [Test]
        public void AMonthPassing_IsAChange()
        {
            economy.AdvanceMonth();

            Assert.AreEqual(1, changes);
        }

        [Test]
        public void TheProvinces_MustMatchTheMap()
        {
            List<ProvinceDefinition> tooFew = Provinces();
            tooFew.RemoveAt(0);

            Assert.Throws<ArgumentException>(() => new WorldEconomy(tooFew, territory, settings));
            Assert.Throws<ArgumentNullException>(() => new WorldEconomy(null, territory, settings));
            Assert.Throws<ArgumentNullException>(() => new WorldEconomy(Provinces(), null, settings));
            Assert.DoesNotThrow(() => new WorldEconomy(Provinces(), territory));
        }
    }
}
