using System.Collections.Generic;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    /// <summary>What units cost a country: to raise, to keep, and to keep on leave.</summary>
    public class ForcesEconomyTests
    {
        const int A = TestMap.A, B = TestMap.B, C = TestMap.C;
        const int West = TestMap.West, East = TestMap.East, Mid = TestMap.Mid;
        const int Barracks = TestRules.Barracks;
        const int Militia = TestRules.Militia, Guards = TestRules.Guards, Frigates = TestRules.Frigates;
        const double Tiny = 1e-9;

        Territory territory;
        EconomySettings settings;
        WorldEconomy economy;
        List<int> shortfalls;
        int changes;

        [SetUp]
        public void SetUp()
        {
            territory = TestMap.CreateTerritory();

            // Round numbers. A tenth of output is income, so West takes in 100 a month. A soldier costs
            // twice his country's output per head a year: West makes 12,000 with a million people, so a
            // thousand militia are paid 2 a month, on top of the 2 their equipment costs to run.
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
                leaveUpkeep = 0.25,
                leaveReadiness = 0.4,
                readinessGain = 0.1,
                readinessLoss = 0.2,
                lowestReadiness = 0.1,
            };
            Create();
        }

        void Create()
        {
            economy?.Dispose();
            economy = new WorldEconomy(TestRules.Provinces(), territory, settings, TestRules.Create());
            changes = 0;
            economy.Changed += () => changes++;
            shortfalls = new List<int>();
            economy.UpkeepShort += shortfalls.Add;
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

        /// <summary>Gives a country the price of a unit, raises it and sees it through training.</summary>
        MilitaryUnit Trained(int country, int province, int type)
        {
            economy.Grant(country, economy.RaiseCostOf(country, type));
            MilitaryUnit unit = economy.TryRaise(country, province, type);
            Assert.IsNotNull(unit, "It should have been possible to raise the unit.");
            for (int month = 0; month < 100 && unit.IsTraining; month++) economy.AdvanceMonth();
            return unit;
        }

        [Test]
        public void ASoldiersPay_FollowsWhatHisCountryProducesPerHead()
        {
            Assert.AreEqual(0.002, economy.SoldierPayOf(West), Tiny);
            Assert.AreEqual(0.00168, economy.SoldierPayOf(East), Tiny);
            Assert.AreEqual(0.01, economy.SoldierPayOf(Mid), Tiny, "Mid is five times as rich a head as West.");

            Assert.AreEqual(4, economy.UpkeepOfType(West, Militia), Tiny);
            Assert.AreEqual(3.68, economy.UpkeepOfType(East, Militia), Tiny);
            Assert.AreEqual(12, economy.UpkeepOfType(Mid, Militia), Tiny);
            Assert.AreEqual(9, economy.UpkeepOfType(West, Guards), Tiny);
        }

        [Test]
        public void ACountryWithNoLand_PaysOnlyForEquipment()
        {
            territory.SetOwner(A, East);

            Assert.AreEqual(0, economy.SoldierPayOf(West));
            Assert.AreEqual(2, economy.UpkeepOfType(West, Militia), Tiny);
        }

        [Test]
        public void RaisingAUnit_CostsItsEquipmentAndItsMensPayWhileTheyTrain()
        {
            Assert.AreEqual(30 + 2 * 2, economy.RaiseCostOf(West, Militia), Tiny);
            Assert.AreEqual(100 + 3 * 4, economy.RaiseCostOf(West, Guards), Tiny);
            Assert.AreEqual(30 + 2 * 10, economy.RaiseCostOf(Mid, Militia), Tiny);
        }

        [Test]
        public void RaisingAUnit_TakesTheMoneyAndTheMen()
        {
            economy.Grant(West, 100);
            changes = 0;

            MilitaryUnit unit = economy.TryRaise(West, A, Militia);

            Assert.IsNotNull(unit);
            Assert.AreEqual(UnitStatus.Training, unit.Status);
            Assert.AreEqual(66, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(9000, economy.ManpowerOf(West));
            CollectionAssert.AreEqual(new[] { unit }, economy.Forces.Units);
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void WhatStopsAUnitBeingRaised_IsTheReasonThatWillLastLongest()
        {
            Assert.AreEqual(RaiseBlock.NotHeld, economy.CheckRaise(West, B, Militia));
            Assert.AreEqual(RaiseBlock.NeedsCoast, economy.CheckRaise(Mid, C, Frigates));
            Assert.AreEqual(RaiseBlock.NotResearched, economy.CheckRaise(West, A, Guards), "Before it says there is no money.");
            Assert.AreEqual(RaiseBlock.CannotAfford, economy.CheckRaise(West, A, Militia));

            economy.Grant(West, 10000);
            economy.Grant(Mid, 10000);
            Assert.AreEqual(RaiseBlock.None, economy.CheckRaise(West, A, Militia));
            Assert.AreEqual(RaiseBlock.NoCapacity, economy.CheckRaise(West, A, Frigates), "It has a coast and no dock.");

            // Mid has a thousand men who can serve, and the first militia takes them all.
            Assert.IsNotNull(economy.TryRaise(Mid, C, Militia));
            Assert.AreEqual(RaiseBlock.NoManpower, economy.CheckRaise(Mid, C, Militia));

            territory.SetOwner(A, East);
            economy.Grant(East, 10000);
            Assert.AreEqual(RaiseBlock.Occupied, economy.CheckRaise(East, A, Militia));
            Assert.AreEqual(RaiseBlock.None, economy.CheckRaise(East, B, Militia));
        }

        [Test]
        public void AUnitThatCannotBeRaised_CostsNothing()
        {
            economy.Grant(West, 20);
            changes = 0;

            Assert.IsNull(economy.TryRaise(West, A, Militia), "It costs 34.");
            Assert.IsNull(economy.TryRaise(West, B, Militia));

            Assert.AreEqual(20, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(10000, economy.ManpowerOf(West));
            CollectionAssert.IsEmpty(economy.Forces.Units);
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void AUnit_NeedsItsTechnology()
        {
            economy.Grant(West, 1000);
            Assert.IsNull(economy.TryRaise(West, A, Guards));

            economy.Research.GiveHeadStart(West, 100);

            Assert.AreEqual(RaiseBlock.None, economy.CheckRaise(West, A, Guards));
            Assert.IsNotNull(economy.TryRaise(West, A, Guards));
        }

        [Test]
        public void ArmyBases_MakeRoomForMoreUnits()
        {
            settings.armyCapacity = 1;
            Create();
            economy.Grant(West, 1000);

            Assert.IsNotNull(economy.TryRaise(West, A, Militia));
            Assert.AreEqual(RaiseBlock.NoCapacity, economy.CheckRaise(West, A, Militia));

            Assert.IsTrue(economy.TryBuild(West, A, Barracks));
            Months(1);

            Assert.AreEqual(3, economy.Forces.CapacityOf(West, Service.Army));
            Assert.AreEqual(RaiseBlock.None, economy.CheckRaise(West, A, Militia));
        }

        [Test]
        public void WhileItTrains_AUnitCostsNothingMore_ThenItsUpkeepEveryMonth()
        {
            economy.Grant(West, 34);
            MilitaryUnit unit = economy.TryRaise(West, A, Militia);
            Assert.AreEqual(0, economy.TreasuryOf(West), Tiny);

            Assert.AreEqual(0, economy.UpkeepOf(unit));
            Assert.AreEqual(0, economy.UpkeepOf(West));
            Assert.AreEqual(100, economy.MonthlyBalanceOf(West), Tiny);

            Months(2);
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(200, economy.TreasuryOf(West), Tiny, "Its training was paid for when it was raised.");

            Assert.AreEqual(4, economy.UpkeepOf(unit), Tiny);
            Assert.AreEqual(4, economy.UpkeepOf(West), Tiny);
            Assert.AreEqual(96, economy.MonthlyBalanceOf(West), Tiny);

            Months(1);
            Assert.AreEqual(296, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(1, economy.PaidShareOf(West));
            Assert.AreEqual(1, unit.Readiness);
            CollectionAssert.IsEmpty(shortfalls);
        }

        [Test]
        public void OnLeave_AUnitCostsAFractionOfItsUpkeep()
        {
            MilitaryUnit unit = Trained(West, A, Militia);
            double before = economy.TreasuryOf(West);
            changes = 0;

            Assert.IsTrue(economy.SetLeave(unit, true));
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1, economy.UpkeepOf(unit), Tiny);
            Assert.AreEqual(99, economy.MonthlyBalanceOf(West), Tiny);

            Months(1);
            Assert.AreEqual(before + 99, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(0.8, unit.Readiness, Tiny, "And it is weaker for it.");

            Assert.IsTrue(economy.SetLeave(unit, false));
            Assert.AreEqual(4, economy.UpkeepOf(unit), Tiny, "Called back, it costs the full amount at once.");
        }

        [Test]
        public void LeaveThatCannotBeGiven_ChangesNothing()
        {
            economy.Grant(West, 34);
            MilitaryUnit unit = economy.TryRaise(West, A, Militia);
            changes = 0;

            Assert.IsFalse(economy.SetLeave(unit, true), "It is still training.");
            Assert.IsFalse(economy.SetLeave(null, true));
            Assert.AreEqual(0, changes);
        }

        [Test]
        public void WhenTheMoneyRunsOut_UnitsGoShort_AndLoseReadiness()
        {
            // A hundredth of the usual income: West now takes in 1 a month, and its militia costs 4.
            settings.budgetShare = 0.001;
            Create();
            economy.Grant(West, 34);
            MilitaryUnit unit = economy.TryRaise(West, A, Militia);
            Months(2);
            Assert.AreEqual(2, economy.TreasuryOf(West), Tiny);

            Months(1);
            Assert.AreEqual(0, economy.TreasuryOf(West), Tiny, "Everything it had went on the unit.");
            Assert.AreEqual(0.75, economy.PaidShareOf(West), Tiny);
            Assert.AreEqual(0.8, unit.Readiness, Tiny);
            CollectionAssert.AreEqual(new[] { West }, shortfalls);

            Months(1);
            Assert.AreEqual(0.25, economy.PaidShareOf(West), Tiny);
            Assert.AreEqual(0.6, unit.Readiness, Tiny);
            Assert.AreEqual(1, shortfalls.Count, "The same shortfall isn't announced every month.");

            // Money arrives: the unit is paid in full and starts to recover.
            economy.Grant(West, 100);
            Months(1);
            Assert.AreEqual(1, economy.PaidShareOf(West));
            Assert.AreEqual(97, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(0.7, unit.Readiness, Tiny);

            // And when it runs out a second time, that is news again.
            Assert.IsTrue(economy.TrySpend(West, 97));
            Months(1);
            Assert.AreEqual(2, shortfalls.Count);
        }

        [Test]
        public void ACountryWithNoUnits_OwesNothing()
        {
            Months(3);

            Assert.AreEqual(0, economy.UpkeepOf(West));
            Assert.AreEqual(1, economy.PaidShareOf(West));
            Assert.AreEqual(300, economy.TreasuryOf(West), Tiny);
            CollectionAssert.IsEmpty(shortfalls);
        }

        [Test]
        public void MenUnderArms_AreNotInThePool_AndDoNotComeBackToIt()
        {
            economy.Grant(West, 34);
            economy.TryRaise(West, A, Militia);

            Assert.AreEqual(9000, economy.ManpowerOf(West));
            Assert.AreEqual(9000, economy.ManpowerCapOf(West), "A thousand of the ten thousand who can serve are serving.");

            Months(12);
            Assert.AreEqual(9000, economy.ManpowerOf(West));
        }

        [Test]
        public void Disbanding_SendsTheMenHome_AndGivesNoMoneyBack()
        {
            MilitaryUnit unit = Trained(West, A, Militia);
            double before = economy.TreasuryOf(West);
            changes = 0;

            Assert.IsTrue(economy.Disband(unit));

            Assert.AreEqual(1, changes);
            Assert.AreEqual(UnitStatus.Disbanded, unit.Status);
            Assert.AreEqual(before, economy.TreasuryOf(West), Tiny);
            Assert.AreEqual(10000, economy.ManpowerOf(West));
            Assert.AreEqual(10000, economy.ManpowerCapOf(West));
            Assert.AreEqual(0, economy.UpkeepOf(West));

            Assert.IsFalse(economy.Disband(unit));
            Assert.IsFalse(economy.Disband(null));
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void AUnitBecomingReady_IsAnnounced()
        {
            var ready = new List<MilitaryUnit>();
            economy.Forces.Ready += ready.Add;

            MilitaryUnit unit = Trained(West, A, Militia);

            CollectionAssert.AreEqual(new[] { unit }, ready);
        }

        [Test]
        public void WithNoRulesGiven_TheGamesOwnUnitsAreUsed()
        {
            var plain = new WorldEconomy(TestRules.Provinces(), territory, settings);

            Assert.AreEqual(DefaultRules.Create().units.Count, plain.Rules.units.Count);
            Assert.Greater(plain.Rules.units.Count, 0);
            CollectionAssert.IsEmpty(plain.Forces.Units);
            plain.Dispose();
        }

        [Test]
        public void BadArguments_AreHarmless()
        {
            Assert.AreEqual(0, economy.SoldierPayOf(-1));
            Assert.AreEqual(0, economy.UpkeepOfType(-1, Militia));
            Assert.AreEqual(0, economy.UpkeepOfType(West, 99));
            Assert.AreEqual(0, economy.UpkeepOf((MilitaryUnit)null));
            Assert.AreEqual(0, economy.UpkeepOf(9));
            Assert.AreEqual(0, economy.RaiseCostOf(West, -1));
            Assert.AreEqual(0, economy.MonthlyBalanceOf(-1));
            Assert.AreEqual(1, economy.PaidShareOf(-1));
            Assert.AreEqual(RaiseBlock.NotHeld, economy.CheckRaise(-1, A, Militia));
            Assert.AreEqual(RaiseBlock.NotHeld, economy.CheckRaise(West, A, 99));
            Assert.IsNull(economy.TryRaise(West, 99, Militia));
        }
    }
}
