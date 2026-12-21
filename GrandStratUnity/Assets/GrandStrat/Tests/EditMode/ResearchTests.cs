using System;
using System.Collections.Generic;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class ResearchTests
    {
        const int Home = 0, Abroad = 1;
        const int Steam = 0, Rails = 1, Flight = 2, Rockets = 3;
        const int Road = 0, Railway = 1;

        Research research;
        List<(int country, int technology)> completed;

        // Steam leads to rails and to flight, and the two together to rockets.
        internal static RuleSet Rules()
        {
            var rules = new RuleSet();
            rules.technologies.Add(new Technology { id = "steam", name = "Steam", tier = 1, cost = 100 });
            rules.technologies.Add(new Technology { id = "rails", name = "Rails", tier = 2, cost = 200, requires = new[] { "steam" } });
            rules.technologies.Add(new Technology { id = "flight", name = "Flight", tier = 2, cost = 200, requires = new[] { "steam" } });
            rules.technologies.Add(new Technology { id = "rockets", name = "Rockets", tier = 3, cost = 400, requires = new[] { "rails", "flight" } });

            var output = new[] { new BuildingEffect(EffectKind.Output, 5) };
            rules.buildings.Add(new BuildingType { id = "road", name = "Road", cost = 100, months = 6, effects = output });
            rules.buildings.Add(new BuildingType { id = "railway", name = "Railway", technology = "rails", cost = 100, months = 6, effects = output });

            rules.units.Add(new UnitType { id = "militia", name = "Militia", cost = 10, months = 1, power = 1 });
            rules.units.Add(new UnitType { id = "airmen", name = "Airmen", technology = "flight", cost = 10, months = 1, power = 1 });
            return rules;
        }

        [SetUp]
        public void SetUp()
        {
            research = new Research(Rules(), 2);
            completed = new List<(int, int)>();
            research.Completed += (country, technology) => completed.Add((country, technology));
        }

        [Test]
        public void NothingIsKnownAtFirst()
        {
            Assert.IsFalse(research.IsResearched(Home, Steam));
            Assert.AreEqual(0, research.ResearchedCount(Home));
            Assert.AreEqual(-1, research.ActiveOf(Home));
            Assert.AreEqual(0, research.PointsOf(Home));
            Assert.AreEqual(200, research.CostOf(Rails));
        }

        [Test]
        public void ATechnology_NeedsTheOnesItBuildsOn()
        {
            Assert.IsTrue(research.IsAvailable(Home, Steam));
            Assert.IsFalse(research.IsAvailable(Home, Rails));
            Assert.AreEqual(Steam, research.MissingFor(Home, Rails));
            Assert.AreEqual(-1, research.MissingFor(Home, Steam));

            Assert.IsFalse(research.Start(Home, Rails));
            Assert.AreEqual(-1, research.ActiveOf(Home));
        }

        [Test]
        public void ACountry_WorksOnOneProjectAtATime()
        {
            Assert.IsTrue(research.Start(Home, Steam));

            Assert.AreEqual(Steam, research.ActiveOf(Home));
            Assert.AreEqual(-1, research.ActiveOf(Abroad));
        }

        [Test]
        public void EnoughPoints_FinishTheProject()
        {
            research.Start(Home, Steam);

            research.Add(Home, 60);
            Assert.IsFalse(research.IsResearched(Home, Steam));
            Assert.AreEqual(60, research.PointsOf(Home));
            CollectionAssert.IsEmpty(completed);

            research.Add(Home, 60);
            Assert.IsTrue(research.IsResearched(Home, Steam));
            Assert.AreEqual(1, research.ResearchedCount(Home));
            Assert.AreEqual(-1, research.ActiveOf(Home), "There is no queue: the next project has to be chosen.");
            Assert.AreEqual(20, research.PointsOf(Home), "What was left over is kept.");
            CollectionAssert.AreEqual(new[] { (Home, Steam) }, completed);

            Assert.IsFalse(research.IsResearched(Abroad, Steam));
        }

        [Test]
        public void WhatWasResearched_OpensWhatBuildsOnIt()
        {
            research.Start(Home, Steam);
            research.Add(Home, 100);

            Assert.IsTrue(research.IsAvailable(Home, Rails));
            Assert.IsTrue(research.IsAvailable(Home, Flight));
            Assert.IsFalse(research.IsAvailable(Home, Rockets));
            Assert.AreEqual(Rails, research.MissingFor(Home, Rockets));

            Assert.IsFalse(research.IsAvailable(Home, Steam), "It is done.");
            Assert.IsFalse(research.Start(Home, Steam));
        }

        [Test]
        public void WithNoProject_PointsAreSaved_UpToALimit()
        {
            research.Add(Home, 30, 50);
            Assert.AreEqual(30, research.PointsOf(Home));

            research.Add(Home, 30, 50);
            Assert.AreEqual(50, research.PointsOf(Home));

            research.Add(Home, 30, 50);
            Assert.AreEqual(50, research.PointsOf(Home));
        }

        [Test]
        public void WithAProject_ThereIsNoLimit()
        {
            research.Start(Home, Steam);
            research.Add(Home, 40, 10);
            research.Add(Home, 40, 10);

            Assert.AreEqual(80, research.PointsOf(Home));
        }

        [Test]
        public void TheLimit_NeverTakesAwayWhatIsAlreadySaved()
        {
            research.Start(Home, Steam);
            research.Add(Home, 180, 50);
            Assert.AreEqual(80, research.PointsOf(Home));

            research.Add(Home, 10, 50);
            Assert.AreEqual(80, research.PointsOf(Home));
        }

        [Test]
        public void SavedPoints_GoToTheNextProject()
        {
            research.Add(Home, 150);

            Assert.IsTrue(research.Start(Home, Steam));

            Assert.IsTrue(research.IsResearched(Home, Steam), "There was enough saved to finish it on the spot.");
            Assert.AreEqual(50, research.PointsOf(Home));
            Assert.AreEqual(-1, research.ActiveOf(Home));
            CollectionAssert.AreEqual(new[] { (Home, Steam) }, completed);
        }

        [Test]
        public void ChangingProject_KeepsThePoints()
        {
            research.Start(Home, Steam);
            research.Add(Home, 100);
            research.Start(Home, Rails);
            research.Add(Home, 50);

            Assert.IsTrue(research.Start(Home, Flight));

            Assert.AreEqual(Flight, research.ActiveOf(Home));
            Assert.AreEqual(50, research.PointsOf(Home));
        }

        [Test]
        public void ABuilding_IsUnlockedByItsTechnology()
        {
            Assert.IsTrue(research.HasUnlocked(Home, Road), "A road needs no research.");
            Assert.IsFalse(research.HasUnlocked(Home, Railway));

            research.GiveHeadStart(Home, 300);

            Assert.IsTrue(research.HasUnlocked(Home, Railway));
            Assert.IsFalse(research.HasUnlocked(Abroad, Railway));
        }

        [Test]
        public void AUnit_IsUnlockedByItsTechnology()
        {
            const int Militia = 0, Airmen = 1;

            Assert.IsTrue(research.HasUnlockedUnit(Home, Militia), "Militia need no research.");
            Assert.IsFalse(research.HasUnlockedUnit(Home, Airmen));

            research.GiveHeadStart(Home, 500);

            Assert.IsTrue(research.IsResearched(Home, Flight));
            Assert.IsTrue(research.HasUnlockedUnit(Home, Airmen));
            Assert.IsFalse(research.HasUnlockedUnit(Abroad, Airmen));
            Assert.IsFalse(research.HasUnlockedUnit(Home, 2));
            Assert.IsFalse(research.HasUnlockedUnit(-1, Militia));
        }

        [Test]
        public void AHeadStart_TakesTechnologiesInOrder_AsFarAsItGoes()
        {
            research.GiveHeadStart(Home, 350);

            Assert.IsTrue(research.IsResearched(Home, Steam));
            Assert.IsTrue(research.IsResearched(Home, Rails));
            Assert.IsFalse(research.IsResearched(Home, Flight), "There wasn't enough left for it.");
            Assert.AreEqual(50, research.PointsOf(Home));
            Assert.AreEqual(-1, research.ActiveOf(Home));
            CollectionAssert.IsEmpty(completed, "What a country starts with is not news.");
        }

        [Test]
        public void AHeadStart_CanReachTheEndOfTheTree()
        {
            research.GiveHeadStart(Home, 1000);

            Assert.AreEqual(4, research.ResearchedCount(Home));
            Assert.AreEqual(100, research.PointsOf(Home));
        }

        [Test]
        public void NoCountryOrTechnology_KnowsNothing()
        {
            Assert.IsFalse(research.IsResearched(-1, Steam));
            Assert.IsFalse(research.IsResearched(Home, 9));
            Assert.IsFalse(research.IsAvailable(2, Steam));
            Assert.IsFalse(research.IsAvailable(Home, -1));
            Assert.IsFalse(research.Start(5, Steam));
            Assert.IsFalse(research.Start(Home, 4));
            Assert.IsFalse(research.HasUnlocked(-1, Road));
            Assert.IsFalse(research.HasUnlocked(Home, 7));
            Assert.AreEqual(0, research.CostOf(-1));
            Assert.AreEqual(-1, research.ActiveOf(9));
            Assert.AreEqual(0, research.PointsOf(-3));
            Assert.AreEqual(0, research.ResearchedCount(2));
            Assert.DoesNotThrow(() => research.Add(7, 100));
            Assert.DoesNotThrow(() => research.GiveHeadStart(-1, 100));
        }

        [Test]
        public void PointsCannotBeTakenAway()
        {
            research.Add(Home, 40);
            research.Add(Home, -30);
            research.Add(Home, double.NaN);

            Assert.AreEqual(40, research.PointsOf(Home));
            CollectionAssert.IsEmpty(completed);
        }

        [Test]
        public void ItNeedsRules()
        {
            Assert.Throws<ArgumentNullException>(() => new Research(null, 2));
        }
    }
}
