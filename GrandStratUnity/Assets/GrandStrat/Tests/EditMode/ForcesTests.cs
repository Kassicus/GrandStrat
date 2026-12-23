using System.Collections.Generic;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class ForcesTests
    {
        const int A = TestMap.A, B = TestMap.B, C = TestMap.C, D = TestMap.D;
        const int West = TestMap.West, East = TestMap.East, Mid = TestMap.Mid;
        const int Barracks = TestRules.Barracks, Dock = TestRules.Dock, Strip = TestRules.Strip;
        const int Militia = TestRules.Militia, Guards = TestRules.Guards, Frigates = TestRules.Frigates, Flyers = TestRules.Flyers;
        const double Tiny = 1e-9;

        Territory territory;
        Infrastructure infrastructure;
        EconomySettings settings;
        Forces forces;
        List<MilitaryUnit> ready;

        [SetUp]
        public void SetUp()
        {
            territory = TestMap.CreateTerritory();
            RuleSet rules = TestRules.Create();
            infrastructure = new Infrastructure(rules, TestRules.Provinces(), territory);

            // Round numbers: two divisions without a base, a fifth of readiness lost in a month and a
            // tenth won back, and leave that takes a unit down to two fifths.
            settings = new EconomySettings
            {
                armyCapacity = 2,
                armyCapacityPerRootMillion = 0,
                leaveReadiness = 0.4,
                readinessGain = 0.1,
                readinessLoss = 0.2,
                lowestReadiness = 0.1,
            };
            forces = new Forces(rules, TestRules.Provinces(), territory, infrastructure, settings);
            ready = new List<MilitaryUnit>();
            forces.Ready += ready.Add;
        }

        [TearDown]
        public void TearDown()
        {
            infrastructure.Dispose();
        }

        MilitaryUnit Raise(int country, int province, int type)
        {
            MilitaryUnit unit = forces.Begin(country, province, type);
            Assert.IsNotNull(unit, "It should have been possible to raise the unit.");
            return unit;
        }

        /// <summary>Raises a unit and sees it through its training.</summary>
        MilitaryUnit Trained(int country, int province, int type)
        {
            MilitaryUnit unit = Raise(country, province, type);
            for (int month = 0; month < 100 && unit.Status == UnitStatus.Training; month++) forces.AdvanceMonth();
            Assert.AreEqual(UnitStatus.Active, unit.Status, "It should have finished training by now.");
            return unit;
        }

        void Build(int country, int province, int building)
        {
            Assert.IsTrue(infrastructure.Begin(country, province, building), "It should have been possible to start building.");
            for (int month = 0; month < 100 && infrastructure.BuildingIn(province) >= 0; month++) infrastructure.AdvanceMonth();
        }

        /// <summary>A month in which each country paid the share of its upkeep given: West, East, Mid.</summary>
        void Month(params double[] paid)
        {
            forces.AdvanceMonth(paid);
        }

        [Test]
        public void NobodyHasUnitsAtFirst()
        {
            CollectionAssert.IsEmpty(forces.Units);
            CollectionAssert.IsEmpty(forces.UnitsIn(A));
            Assert.AreEqual(0, forces.CountOf(West));
            Assert.AreEqual(0, forces.CountOf(West, Service.Army));
            Assert.AreEqual(0, forces.MenOf(West));
            Assert.AreEqual(0, forces.PowerOf(West));
        }

        [Test]
        public void ANewUnit_TrainsBeforeItIsReady()
        {
            MilitaryUnit unit = Raise(West, A, Militia);

            Assert.AreEqual(UnitStatus.Training, unit.Status);
            Assert.AreEqual(2, unit.MonthsLeft);
            Assert.AreEqual(0, unit.Readiness);
            Assert.AreEqual(0, forces.PowerOf(unit));

            forces.AdvanceMonth();
            Assert.AreEqual(UnitStatus.Training, unit.Status);
            Assert.AreEqual(1, unit.MonthsLeft);
            CollectionAssert.IsEmpty(ready);

            forces.AdvanceMonth();
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(0, unit.MonthsLeft);
            Assert.AreEqual(1, unit.Readiness);
            Assert.AreEqual(10, forces.PowerOf(unit));
            CollectionAssert.AreEqual(new[] { unit }, ready);

            forces.AdvanceMonth();
            Assert.AreEqual(1, ready.Count, "It is only ready once.");
        }

        [Test]
        public void AUnit_IsStationedWhereItWasRaised_AndBelongsToWhoeverRaisedIt()
        {
            MilitaryUnit unit = Raise(East, D, Militia);

            Assert.AreEqual(D, unit.Province);
            Assert.AreEqual(East, unit.Country);
            Assert.AreEqual(Militia, unit.Type);
            CollectionAssert.AreEqual(new[] { unit }, forces.UnitsIn(D));
            CollectionAssert.IsEmpty(forces.UnitsIn(B));
            CollectionAssert.AreEqual(new[] { unit }, forces.Units);

            Assert.AreEqual(1, forces.CountOf(East));
            Assert.AreEqual(1, forces.CountOf(East, Service.Army));
            Assert.AreEqual(0, forces.CountOf(East, Service.Navy));
            Assert.AreEqual(0, forces.CountOf(West));
            Assert.AreEqual(1000, forces.MenOf(East));
        }

        [Test]
        public void Units_AreNumberedByKind_WithinTheirCountry()
        {
            settings.armyCapacity = 10;

            MilitaryUnit first = Raise(West, A, Militia);
            MilitaryUnit second = Raise(West, A, Militia);
            MilitaryUnit foreign = Raise(East, B, Militia);
            MilitaryUnit guards = Raise(West, A, Guards);

            Assert.AreEqual(1, first.Number);
            Assert.AreEqual(2, second.Number);
            Assert.AreEqual(1, foreign.Number);
            Assert.AreEqual(1, guards.Number);
            Assert.AreEqual("1st Militia Brigade", forces.NameOf(first));
            Assert.AreEqual("2nd Militia Brigade", forces.NameOf(second));
            Assert.AreEqual("1st Guards Division", forces.NameOf(guards));

            // A number that has been used isn't given out again.
            Assert.IsTrue(forces.Disband(second));
            Assert.AreEqual(3, Raise(West, A, Militia).Number);
            Assert.AreNotEqual(first.Id, guards.Id);
        }

        [TestCase(1, "1st")]
        [TestCase(2, "2nd")]
        [TestCase(3, "3rd")]
        [TestCase(4, "4th")]
        [TestCase(11, "11th")]
        [TestCase(12, "12th")]
        [TestCase(13, "13th")]
        [TestCase(21, "21st")]
        [TestCase(22, "22nd")]
        [TestCase(23, "23rd")]
        [TestCase(101, "101st")]
        [TestCase(111, "111th")]
        [TestCase(112, "112th")]
        public void NumbersAreWrittenAsOrdinals(int number, string expected)
        {
            Assert.AreEqual(expected, Forces.Ordinal(number));
        }

        [Test]
        public void AUnit_IsRaisedAtHome()
        {
            Assert.AreEqual(RaiseBlock.None, forces.Check(West, A, Militia));
            Assert.AreEqual(RaiseBlock.NotHeld, forces.Check(West, B, Militia));
            Assert.IsNull(forces.Begin(West, B, Militia));

            // East takes A. It holds it now, but its people there are not East's to train.
            territory.SetOwner(A, East);
            Assert.AreEqual(RaiseBlock.NotHeld, forces.Check(West, A, Militia));
            Assert.AreEqual(RaiseBlock.Occupied, forces.Check(East, A, Militia));
            Assert.IsNull(forces.Begin(East, A, Militia));
            CollectionAssert.IsEmpty(forces.Units);
        }

        [Test]
        public void ShipsNeedACoast_BeforeTheyNeedADock()
        {
            Assert.AreEqual(RaiseBlock.NeedsCoast, forces.Check(Mid, C, Frigates));
            Assert.AreEqual(RaiseBlock.NoCapacity, forces.Check(West, A, Frigates));
        }

        [Test]
        public void RoomForTheArmy_GrowsWithACountrysPeople()
        {
            // Two units for the root of each million people, on top of the two every country has.
            settings.armyCapacityPerRootMillion = 2;

            Assert.AreEqual(4, forces.CapacityOf(West, Service.Army), "A million people.");
            Assert.AreEqual(5, forces.CapacityOf(East, Service.Army), "Two and a half million: 5.16, and a part of a unit is no unit.");
            Assert.AreEqual(2, forces.CapacityOf(Mid, Service.Army), "A hundred thousand.");

            Raise(West, A, Militia);
            Raise(West, A, Militia);
            Raise(West, A, Militia);
            Raise(West, A, Militia);
            Assert.AreEqual(RaiseBlock.NoCapacity, forces.Check(West, A, Militia));
        }

        [Test]
        public void RoomForTheArmy_ComesFromACountrysOwnPeople()
        {
            settings.armyCapacityPerRootMillion = 2;

            territory.SetOwner(B, West);       // East's two million, with West over them

            Assert.AreEqual(4, forces.CapacityOf(West, Service.Army), "The people it occupies do not serve.");
            Assert.AreEqual(3, forces.CapacityOf(East, Service.Army), "East has half a million left: 3.41.");

            territory.SetOwner(B, East);
            Assert.AreEqual(5, forces.CapacityOf(East, Service.Army), "And has them back.");
        }

        [Test]
        public void ArmyBases_AddToTheRoomACountrysPeopleMake()
        {
            settings.armyCapacityPerRootMillion = 2;

            Build(West, A, Barracks);

            Assert.AreEqual(6, forces.CapacityOf(West, Service.Army));
        }

        [Test]
        public void TheArmy_IsOnlyAsLargeAsItsBasesAllow()
        {
            Assert.AreEqual(2, forces.CapacityOf(West, Service.Army));

            Raise(West, A, Militia);
            Raise(West, A, Militia);        // still training, and already counted
            Assert.AreEqual(2, forces.CountOf(West, Service.Army));
            Assert.AreEqual(RaiseBlock.NoCapacity, forces.Check(West, A, Militia));
            Assert.IsNull(forces.Begin(West, A, Militia));

            Build(West, A, Barracks);
            Assert.AreEqual(4, forces.CapacityOf(West, Service.Army));
            Assert.AreEqual(RaiseBlock.None, forces.Check(West, A, Militia));
            Assert.AreEqual(2, forces.CapacityOf(East, Service.Army), "East built nothing.");
        }

        [Test]
        public void ShipsAndAircraft_NeedBasesOfTheirOwn()
        {
            Assert.AreEqual(0, forces.CapacityOf(West, Service.Navy));
            Assert.AreEqual(0, forces.CapacityOf(West, Service.AirForce));
            Assert.AreEqual(RaiseBlock.NoCapacity, forces.Check(West, A, Flyers));

            Build(West, A, Dock);
            Build(West, A, Strip);

            Assert.AreEqual(1, forces.CapacityOf(West, Service.Navy));
            Assert.AreEqual(1, forces.CapacityOf(West, Service.AirForce));
            Raise(West, A, Frigates);
            Raise(West, A, Flyers);
            Assert.AreEqual(RaiseBlock.NoCapacity, forces.Check(West, A, Frigates));
            Assert.AreEqual(RaiseBlock.None, forces.Check(West, A, Militia), "The army has its own room.");
        }

        [Test]
        public void OnLeave_AUnitLosesReadiness_DownToAFloor()
        {
            MilitaryUnit unit = Trained(West, A, Militia);

            Assert.IsTrue(forces.SetLeave(unit, true));
            Assert.AreEqual(UnitStatus.OnLeave, unit.Status);
            Assert.AreEqual(1, unit.Readiness, "Nothing is lost the day the men go home.");

            forces.AdvanceMonth();
            Assert.AreEqual(0.8, unit.Readiness, Tiny);
            forces.AdvanceMonth();
            Assert.AreEqual(0.6, unit.Readiness, Tiny);
            forces.AdvanceMonth();
            Assert.AreEqual(0.4, unit.Readiness, Tiny);
            forces.AdvanceMonth();
            Assert.AreEqual(0.4, unit.Readiness, Tiny);
            Assert.AreEqual(4, forces.PowerOf(unit), Tiny);
        }

        [Test]
        public void Recalled_AUnitIsSlowerToRecoverThanItWasToFade()
        {
            MilitaryUnit unit = Trained(West, A, Militia);
            forces.SetLeave(unit, true);
            for (int month = 0; month < 5; month++) forces.AdvanceMonth();
            Assert.AreEqual(0.4, unit.Readiness, Tiny);

            Assert.IsTrue(forces.SetLeave(unit, false));
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(0.4, unit.Readiness, Tiny);

            forces.AdvanceMonth();
            Assert.AreEqual(0.5, unit.Readiness, Tiny);

            for (int month = 0; month < 5; month++) forces.AdvanceMonth();
            Assert.AreEqual(1, unit.Readiness, Tiny);

            forces.AdvanceMonth();
            Assert.AreEqual(1, unit.Readiness, "It can't be more than ready.");
        }

        [Test]
        public void Leave_IsOnlyForUnitsThatHaveFinishedTraining()
        {
            MilitaryUnit unit = Raise(West, A, Militia);

            Assert.IsFalse(forces.SetLeave(unit, true));
            Assert.AreEqual(UnitStatus.Training, unit.Status);

            MilitaryUnit other = Trained(West, A, Militia);
            Assert.IsFalse(forces.SetLeave(other, false), "It isn't on leave.");
            Assert.IsTrue(forces.SetLeave(other, true));
            Assert.IsFalse(forces.SetLeave(other, true), "It already is.");
            Assert.IsFalse(forces.SetLeave(null, true));
        }

        [Test]
        public void UnpaidUnits_LoseReadiness_AsFarAsTheShareThatWasPaid()
        {
            MilitaryUnit unit = Trained(West, A, Militia);

            Month(0.5, 1, 1);
            Assert.AreEqual(0.8, unit.Readiness, Tiny);
            Month(0.5, 1, 1);
            Assert.AreEqual(0.6, unit.Readiness, Tiny);
            Month(0.5, 1, 1);
            Assert.AreEqual(0.5, unit.Readiness, Tiny);
            Month(0.5, 1, 1);
            Assert.AreEqual(0.5, unit.Readiness, Tiny);

            // Paid nothing at all, it still doesn't melt away entirely.
            for (int month = 0; month < 5; month++) Month(0, 1, 1);
            Assert.AreEqual(0.1, unit.Readiness, Tiny);

            // And paid in full again, it comes back.
            Month(1, 1, 1);
            Assert.AreEqual(0.2, unit.Readiness, Tiny);
        }

        [Test]
        public void AShortfall_HurtsOnlyTheCountryThatDidNotPay()
        {
            MilitaryUnit ours = Trained(West, A, Militia);
            MilitaryUnit theirs = Trained(East, B, Militia);

            Month(0, 1, 1);

            Assert.AreEqual(0.8, ours.Readiness, Tiny);
            Assert.AreEqual(1, theirs.Readiness, Tiny);
        }

        [Test]
        public void AUnitOnLeave_IsHurtOnlyByAShortfallDeeperThanItsOwn()
        {
            MilitaryUnit unit = Trained(West, A, Militia);
            forces.SetLeave(unit, true);
            for (int month = 0; month < 5; month++) forces.AdvanceMonth();
            Assert.AreEqual(0.4, unit.Readiness, Tiny);

            Month(0.5, 1, 1);
            Assert.AreEqual(0.4, unit.Readiness, Tiny);

            Month(0.25, 1, 1);
            Assert.AreEqual(0.25, unit.Readiness, Tiny);
        }

        [Test]
        public void AUnitInTraining_KeepsTraining_WhateverWasPaid()
        {
            MilitaryUnit unit = Raise(West, A, Militia);

            Month(0, 0, 0);
            Month(0, 0, 0);

            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(1, unit.Readiness);
        }

        [Test]
        public void ACountrysPower_IsWhatItsReadyUnitsAddUpTo()
        {
            settings.armyCapacity = 10;
            MilitaryUnit militia = Trained(West, A, Militia);
            MilitaryUnit guards = Trained(West, A, Guards);
            Raise(West, A, Guards);     // still training
            Trained(East, B, Militia);

            // The last one was begun while the others trained, so it has been training too.
            Assert.AreEqual(35, forces.PowerOf(West), Tiny);

            forces.SetLeave(militia, true);
            forces.AdvanceMonth();
            Assert.AreEqual(UnitStatus.Active, guards.Status);
            Assert.AreEqual(8 + 25 + 25, forces.PowerOf(West), Tiny, "The third finished training this month.");
            Assert.AreEqual(10, forces.PowerOf(East), Tiny);
        }

        [Test]
        public void Disbanding_TakesAUnitOffTheRolls()
        {
            MilitaryUnit unit = Trained(West, A, Militia);
            MilitaryUnit other = Raise(West, A, Militia);

            Assert.IsTrue(forces.Disband(unit));

            Assert.AreEqual(UnitStatus.Disbanded, unit.Status);
            Assert.AreEqual(0, forces.PowerOf(unit));
            CollectionAssert.AreEqual(new[] { other }, forces.Units);
            CollectionAssert.AreEqual(new[] { other }, forces.UnitsIn(A));
            Assert.AreEqual(1, forces.CountOf(West));
            Assert.AreEqual(1, forces.CountOf(West, Service.Army));
            Assert.AreEqual(1000, forces.MenOf(West));
            Assert.AreEqual(RaiseBlock.None, forces.Check(West, A, Militia), "Its place is free again.");

            Assert.IsFalse(forces.Disband(unit), "It is already gone.");
            Assert.IsFalse(forces.SetLeave(unit, true));
            Assert.IsFalse(forces.Disband(null));

            forces.AdvanceMonth();
            Assert.AreEqual(UnitStatus.Disbanded, unit.Status);
        }

        [Test]
        public void AUnit_StaysWhereItIs_WhenTheProvinceChangesHands()
        {
            // Who drives whom out of a province is for battles to settle, and there are none yet.
            MilitaryUnit unit = Trained(West, A, Militia);

            territory.SetOwner(A, East);

            Assert.AreEqual(A, unit.Province);
            Assert.AreEqual(West, unit.Country);
            Assert.AreEqual(UnitStatus.Active, unit.Status);
            Assert.AreEqual(1, forces.CountOf(West));
        }

        [Test]
        public void TheVersion_GoesUpWheneverSomethingChanges()
        {
            int version = forces.Version;

            forces.AdvanceMonth();
            Assert.AreEqual(version, forces.Version, "Nothing happened.");

            MilitaryUnit unit = Raise(West, A, Militia);
            Assert.Greater(forces.Version, version);

            version = forces.Version;
            forces.AdvanceMonth();
            Assert.Greater(forces.Version, version);

            forces.AdvanceMonth();
            version = forces.Version;
            forces.SetLeave(unit, true);
            Assert.Greater(forces.Version, version);

            version = forces.Version;
            forces.Disband(unit);
            Assert.Greater(forces.Version, version);
        }

        [Test]
        public void TheListeners_MayRaiseAndDisband_WhenAUnitIsReady()
        {
            MilitaryUnit replacement = null;
            forces.Ready += unit =>
            {
                if (replacement != null) return;
                forces.Disband(unit);
                replacement = forces.Begin(West, A, Militia);
            };

            Raise(West, A, Militia);
            forces.AdvanceMonth();
            Assert.DoesNotThrow(() => forces.AdvanceMonth());

            Assert.IsNotNull(replacement);
            CollectionAssert.AreEqual(new[] { replacement }, forces.Units);
        }

        [Test]
        public void BadArguments_AreHarmless()
        {
            Assert.AreEqual(RaiseBlock.NotHeld, forces.Check(-1, A, Militia));
            Assert.AreEqual(RaiseBlock.NotHeld, forces.Check(West, 9, Militia));
            Assert.AreEqual(RaiseBlock.NotHeld, forces.Check(West, A, 9));
            Assert.IsNull(forces.Begin(West, A, -1));
            CollectionAssert.IsEmpty(forces.UnitsIn(-1));
            CollectionAssert.IsEmpty(forces.UnitsIn(99));
            Assert.AreEqual(0, forces.CountOf(7));
            Assert.AreEqual(0, forces.CountOf(-1, Service.Navy));
            Assert.AreEqual(0, forces.CapacityOf(-1, Service.Army));
            Assert.AreEqual(0, forces.MenOf(5));
            Assert.AreEqual(0, forces.PowerOf(-2));
            Assert.AreEqual(0, forces.PowerOf((MilitaryUnit)null));
            Assert.AreEqual(string.Empty, forces.NameOf(null));
            Assert.DoesNotThrow(() => forces.AdvanceMonth(new double[0]));
        }

        [Test]
        public void ItNeedsItsRulesAndItsMap()
        {
            RuleSet rules = TestRules.Create();
            List<ProvinceDefinition> provinces = TestRules.Provinces();

            Assert.Throws<System.ArgumentNullException>(() => new Forces(null, provinces, territory, infrastructure));
            Assert.Throws<System.ArgumentNullException>(() => new Forces(rules, null, territory, infrastructure));
            Assert.Throws<System.ArgumentNullException>(() => new Forces(rules, provinces, null, infrastructure));
            Assert.Throws<System.ArgumentNullException>(() => new Forces(rules, provinces, territory, null));
            Assert.Throws<System.ArgumentException>(() => new Forces(rules, provinces.Take(2).ToList(), territory, infrastructure));
        }
    }
}
