using System;
using System.Collections.Generic;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    /// <summary>A small set of rules, and the four test provinces with coasts on three of them.</summary>
    static class TestRules
    {
        public const int Road = 0, Mill = 1, Port = 2, Lab = 3, Barracks = 4, Pad = 5, Fort = 6, Dock = 7, Strip = 8;
        public const int Walls = 0, Towers = 1;
        public const int Militia = 0, Guards = 1, Frigates = 2, Flyers = 3;

        public static RuleSet Create()
        {
            var rules = new RuleSet();
            rules.technologies.Add(new Technology { id = "walls", name = "Walls", branch = Branch.Military, tier = 1, cost = 100 });
            rules.technologies.Add(new Technology { id = "towers", name = "Towers", branch = Branch.Military, tier = 2, cost = 200, requires = new[] { "walls" } });

            // A road doubles the speed of whatever is built after it, which keeps the sums easy.
            rules.buildings.Add(new BuildingType
            {
                id = "road", name = "Road", cost = 100, months = 2, maxLevel = 2,
                effects = new[] { new BuildingEffect(EffectKind.Output, 5), new BuildingEffect(EffectKind.BuildSpeed, 100) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "mill", name = "Mill", costShare = 0.01, months = 3, maxLevel = 3,
                effects = new[] { new BuildingEffect(EffectKind.Output, 10) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "port", name = "Port", cost = 200, months = 1, maxLevel = 1, coastal = true,
                effects = new[] { new BuildingEffect(EffectKind.Output, 6) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "lab", name = "Lab", cost = 50, months = 1, maxLevel = 2,
                effects = new[] { new BuildingEffect(EffectKind.Research, 2), new BuildingEffect(EffectKind.ResearchPerOutput, 1) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "barracks", name = "Barracks", branch = Branch.Military, cost = 40, months = 1, maxLevel = 2,
                effects = new[] { new BuildingEffect(EffectKind.ArmyCapacity, 2), new BuildingEffect(EffectKind.Manpower, 10) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "pad", name = "Pad", cost = 500, months = 1, maxLevel = 1, countryLimit = 1,
                effects = new[] { new BuildingEffect(EffectKind.Research, 25) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "fort", name = "Fort", branch = Branch.Military, technology = "walls", cost = 30, months = 1, maxLevel = 3,
                effects = new[] { new BuildingEffect(EffectKind.Defence, 1) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "dock", name = "Dock", branch = Branch.Military, cost = 60, months = 1, maxLevel = 1, coastal = true,
                effects = new[] { new BuildingEffect(EffectKind.NavalCapacity, 1) },
            });
            rules.buildings.Add(new BuildingType
            {
                id = "strip", name = "Strip", branch = Branch.Military, cost = 60, months = 1, maxLevel = 1,
                effects = new[] { new BuildingEffect(EffectKind.AirCapacity, 1) },
            });

            // A thousand militia cost little to equip; the guards need research; ships need a coast and a dock.
            rules.units.Add(new UnitType
            {
                id = "militia", name = "Militia brigade", service = Service.Army, men = 1000, cost = 30, upkeep = 2, months = 2, power = 10,
            });
            rules.units.Add(new UnitType
            {
                id = "guards", name = "Guards division", service = Service.Army, technology = "walls", men = 2000, cost = 100, upkeep = 5, months = 3, power = 25,
            });
            rules.units.Add(new UnitType
            {
                id = "frigates", name = "Frigate squadron", service = Service.Navy, men = 500, cost = 200, upkeep = 10, months = 1, power = 30, coastal = true,
            });
            rules.units.Add(new UnitType
            {
                id = "flyers", name = "Air wing", service = Service.AirForce, men = 200, cost = 150, upkeep = 8, months = 1, power = 20,
            });
            return rules;
        }

        // West holds A. East holds B and D. Mid holds C, an enclave in B with no coast.
        public static List<ProvinceDefinition> Provinces()
        {
            return new List<ProvinceDefinition>
            {
                new ProvinceDefinition { id = "A", country = TestMap.West, population = 1000000, gdpMillionsUsd = 12000, coastal = true },
                new ProvinceDefinition { id = "B", country = TestMap.East, population = 2000000, gdpMillionsUsd = 24000, coastal = true },
                new ProvinceDefinition { id = "C", country = TestMap.Mid, population = 100000, gdpMillionsUsd = 6000 },
                new ProvinceDefinition { id = "D", country = TestMap.East, population = 500000, gdpMillionsUsd = 1200, coastal = true },
            };
        }
    }

    public class InfrastructureTests
    {
        const int A = TestMap.A, B = TestMap.B, C = TestMap.C, D = TestMap.D;
        const int West = TestMap.West, East = TestMap.East, Mid = TestMap.Mid;
        const int Road = TestRules.Road, Mill = TestRules.Mill, Port = TestRules.Port, Lab = TestRules.Lab;
        const int Barracks = TestRules.Barracks, Pad = TestRules.Pad;

        Territory territory;
        Infrastructure infrastructure;
        List<(int province, int building)> completed;

        [SetUp]
        public void SetUp()
        {
            territory = TestMap.CreateTerritory();
            infrastructure = new Infrastructure(TestRules.Create(), TestRules.Provinces(), territory);
            completed = new List<(int, int)>();
            infrastructure.Completed += (province, building) => completed.Add((province, building));
        }

        void Build(int country, int province, int building)
        {
            Assert.IsTrue(infrastructure.Begin(country, province, building), "It should have been possible to start building.");
            for (int month = 0; month < 100 && infrastructure.BuildingIn(province) >= 0; month++) infrastructure.AdvanceMonth();
            Assert.AreEqual(-1, infrastructure.BuildingIn(province), "It should have been finished by now.");
        }

        [Test]
        public void NothingStandsAtFirst()
        {
            Assert.AreEqual(0, infrastructure.LevelOf(A, Road));
            Assert.IsFalse(infrastructure.HasAny(A));
            Assert.AreEqual(-1, infrastructure.BuildingIn(A));
            Assert.AreEqual(0, infrastructure.EffectOfProvince(EffectKind.Output, A));
            Assert.AreEqual(0, infrastructure.CountOf(West, Road));
        }

        [Test]
        public void ABuilding_CostsAFixedSumAndAShareOfTheProvincesOutput()
        {
            Assert.AreEqual(100, infrastructure.CostOf(A, Road));
            Assert.AreEqual(100, infrastructure.CostOf(B, Road));
            Assert.AreEqual(120, infrastructure.CostOf(A, Mill));     // a hundredth of 12,000
            Assert.AreEqual(240, infrastructure.CostOf(B, Mill));
        }

        [Test]
        public void EachLevel_CostsAndTakesAsMuchAgainAsTheFirst()
        {
            Assert.AreEqual(3, infrastructure.MonthsOf(A, Mill));

            Build(West, A, Mill);
            Assert.AreEqual(240, infrastructure.CostOf(A, Mill));
            Assert.AreEqual(6, infrastructure.MonthsOf(A, Mill));

            Build(West, A, Mill);
            Assert.AreEqual(360, infrastructure.CostOf(A, Mill));
            Assert.AreEqual(9, infrastructure.MonthsOf(A, Mill));
        }

        [Test]
        public void ABuilding_TakesMonthsToPutUp()
        {
            Assert.AreEqual(BuildBlock.None, infrastructure.Check(West, A, Mill));
            Assert.IsTrue(infrastructure.Begin(West, A, Mill));

            Assert.AreEqual(Mill, infrastructure.BuildingIn(A));
            Assert.AreEqual(0, infrastructure.ProgressIn(A));
            Assert.AreEqual(3, infrastructure.MonthsLeftIn(A));
            Assert.AreEqual(0, infrastructure.LevelOf(A, Mill));
            Assert.AreEqual(0, infrastructure.EffectOfProvince(EffectKind.Output, A), "It does nothing until it is finished.");

            infrastructure.AdvanceMonth();
            infrastructure.AdvanceMonth();
            Assert.AreEqual(Mill, infrastructure.BuildingIn(A));
            Assert.AreEqual(2.0 / 3, infrastructure.ProgressIn(A), 1e-9);
            Assert.AreEqual(1, infrastructure.MonthsLeftIn(A));
            CollectionAssert.IsEmpty(completed);

            int version = infrastructure.Version;
            infrastructure.AdvanceMonth();

            Assert.AreEqual(-1, infrastructure.BuildingIn(A));
            Assert.AreEqual(1, infrastructure.LevelOf(A, Mill));
            Assert.IsTrue(infrastructure.HasAny(A));
            Assert.AreEqual(10, infrastructure.EffectOfProvince(EffectKind.Output, A));
            Assert.AreNotEqual(version, infrastructure.Version);
            CollectionAssert.AreEqual(new[] { (A, Mill) }, completed);
        }

        [Test]
        public void AProvince_BuildsOneThingAtATime()
        {
            infrastructure.Begin(West, A, Mill);

            Assert.AreEqual(BuildBlock.Busy, infrastructure.Check(West, A, Road));
            Assert.AreEqual(BuildBlock.Busy, infrastructure.Check(West, A, Mill));
            Assert.IsFalse(infrastructure.Begin(West, A, Road));
            Assert.AreEqual(Mill, infrastructure.BuildingIn(A));

            Assert.AreEqual(BuildBlock.None, infrastructure.Check(East, B, Road), "Other provinces carry on.");
        }

        [Test]
        public void OnlyTheHolder_Builds()
        {
            Assert.AreEqual(BuildBlock.NotHeld, infrastructure.Check(East, A, Road));
            Assert.IsFalse(infrastructure.Begin(East, A, Road));

            territory.SetOwner(A, East);

            Assert.AreEqual(BuildBlock.None, infrastructure.Check(East, A, Road), "An occupier may build too.");
            Assert.AreEqual(BuildBlock.NotHeld, infrastructure.Check(West, A, Road));
        }

        [Test]
        public void SomeBuildings_NeedACoast()
        {
            Assert.AreEqual(BuildBlock.NeedsCoast, infrastructure.Check(Mid, C, Port));
            Assert.IsFalse(infrastructure.Begin(Mid, C, Port));
            Assert.AreEqual(BuildBlock.None, infrastructure.Check(West, A, Port));
        }

        [Test]
        public void ABuilding_HasAHighestLevel()
        {
            Build(West, A, Port);

            Assert.AreEqual(BuildBlock.AtMaxLevel, infrastructure.Check(West, A, Port));
            Assert.IsFalse(infrastructure.Begin(West, A, Port));
            Assert.AreEqual(1, infrastructure.LevelOf(A, Port));
            Assert.AreEqual(0, infrastructure.CostOf(A, Port), "There is nothing more to buy.");
            Assert.AreEqual(0, infrastructure.MonthsOf(A, Port));
        }

        [Test]
        public void SomeBuildings_AreLimitedToSoManyACountry()
        {
            Assert.IsTrue(infrastructure.Begin(East, B, Pad));

            Assert.AreEqual(1, infrastructure.CountOf(East, Pad), "One being built counts.");
            Assert.AreEqual(BuildBlock.CountryLimit, infrastructure.Check(East, D, Pad));
            Assert.IsFalse(infrastructure.Begin(East, D, Pad));

            infrastructure.AdvanceMonth();
            Assert.AreEqual(1, infrastructure.LevelOf(B, Pad));
            Assert.AreEqual(1, infrastructure.CountOf(East, Pad));
            Assert.AreEqual(BuildBlock.CountryLimit, infrastructure.Check(East, D, Pad));

            Assert.AreEqual(BuildBlock.None, infrastructure.Check(West, A, Pad), "Each country has its own.");
        }

        [Test]
        public void BuildSpeed_ShortensWhatComesAfter()
        {
            Build(West, A, Road);
            Assert.AreEqual(100, infrastructure.EffectOfProvince(EffectKind.BuildSpeed, A));

            infrastructure.Begin(West, A, Mill);
            Assert.AreEqual(2, infrastructure.MonthsLeftIn(A), "Three months of work at twice the speed.");

            infrastructure.AdvanceMonth();
            Assert.AreEqual(2.0 / 3, infrastructure.ProgressIn(A), 1e-9);
            Assert.AreEqual(1, infrastructure.MonthsLeftIn(A));

            infrastructure.AdvanceMonth();
            Assert.AreEqual(1, infrastructure.LevelOf(A, Mill));
        }

        [Test]
        public void WhatABuildingDoes_AddsUpByLevel()
        {
            Build(West, A, Road);
            Build(West, A, Mill);
            Build(West, A, Mill);

            Assert.AreEqual(5 + 20, infrastructure.EffectOfProvince(EffectKind.Output, A));
            Assert.AreEqual(0, infrastructure.EffectOfProvince(EffectKind.Defence, A));
        }

        [Test]
        public void ACountry_HasWhatItsProvincesHave()
        {
            Build(East, B, Barracks);
            Build(East, B, Barracks);
            Build(East, D, Barracks);

            Assert.AreEqual(6, infrastructure.EffectOf(EffectKind.ArmyCapacity, East));
            Assert.AreEqual(0, infrastructure.EffectOf(EffectKind.ArmyCapacity, West));
            Assert.AreEqual(2, infrastructure.CountOf(East, Barracks), "It counts provinces, not levels.");
        }

        [Test]
        public void Research_ComesFlatAndByTheProvincesOutput()
        {
            // B produces 24,000 million, a quarter or so of the 100,000 million that one point stands for.
            Build(East, B, Lab);
            Assert.AreEqual(2 + 0.24, infrastructure.ResearchOfProvince(B), 1e-9);

            Build(East, B, Lab);
            Assert.AreEqual(4 + 0.48, infrastructure.ResearchOfProvince(B), 1e-9);

            Assert.AreEqual(0, infrastructure.ResearchOfProvince(A));
        }

        [Test]
        public void Buildings_StayWithTheLand()
        {
            Build(West, A, Road);

            territory.SetOwner(A, East);

            Assert.AreEqual(1, infrastructure.LevelOf(A, Road));
            Assert.AreEqual(1, infrastructure.CountOf(East, Road));
            Assert.AreEqual(0, infrastructure.CountOf(West, Road));
            Assert.AreEqual(5, infrastructure.EffectOf(EffectKind.Output, East));
        }

        [Test]
        public void WhatWasBeingBuilt_IsLostWhenTheProvinceIsTaken()
        {
            infrastructure.Begin(West, A, Mill);
            infrastructure.AdvanceMonth();
            int version = infrastructure.Version;

            territory.SetOwner(A, East);

            Assert.AreEqual(-1, infrastructure.BuildingIn(A));
            Assert.AreEqual(0, infrastructure.ProgressIn(A));
            Assert.AreNotEqual(version, infrastructure.Version);

            for (int month = 0; month < 5; month++) infrastructure.AdvanceMonth();
            Assert.AreEqual(0, infrastructure.LevelOf(A, Mill));
            CollectionAssert.IsEmpty(completed);

            Assert.IsTrue(infrastructure.Begin(East, A, Mill), "The new holder can start again.");
        }

        [Test]
        public void OnceDisposedOf_ItStopsListeningToTheMap()
        {
            infrastructure.Begin(West, A, Mill);
            infrastructure.Dispose();

            territory.SetOwner(A, East);

            Assert.AreEqual(Mill, infrastructure.BuildingIn(A));
        }

        [Test]
        public void NoProvinceOrBuilding_HasNothing()
        {
            Assert.AreEqual(0, infrastructure.LevelOf(-1, Road));
            Assert.AreEqual(0, infrastructure.LevelOf(A, 99));
            Assert.IsFalse(infrastructure.HasAny(4));
            Assert.AreEqual(-1, infrastructure.BuildingIn(-1));
            Assert.AreEqual(0, infrastructure.ProgressIn(9));
            Assert.AreEqual(0, infrastructure.MonthsLeftIn(-2));
            Assert.AreEqual(0, infrastructure.CostOf(-1, Road));
            Assert.AreEqual(0, infrastructure.CostOf(A, -1));
            Assert.AreEqual(0, infrastructure.MonthsOf(A, 99));
            Assert.AreEqual(0, infrastructure.EffectOfProvince(EffectKind.Output, 12));
            Assert.AreEqual(0, infrastructure.ResearchOfProvince(-1));
            Assert.AreEqual(0, infrastructure.EffectOf(EffectKind.Output, -1));
            Assert.AreEqual(0, infrastructure.CountOf(3, Road));
            Assert.AreEqual(0, infrastructure.CountOf(West, -1));
            Assert.AreEqual(BuildBlock.NotHeld, infrastructure.Check(-1, A, Road));
            Assert.AreEqual(BuildBlock.NotHeld, infrastructure.Check(West, -1, Road));
            Assert.AreEqual(BuildBlock.NotHeld, infrastructure.Check(West, A, 99));
            Assert.IsFalse(infrastructure.Begin(West, A, -1));
        }

        [Test]
        public void ItNeedsRulesProvincesAndAMap()
        {
            RuleSet rules = TestRules.Create();
            List<ProvinceDefinition> provinces = TestRules.Provinces();
            List<ProvinceDefinition> tooFew = TestRules.Provinces();
            tooFew.RemoveAt(0);

            Assert.Throws<ArgumentNullException>(() => new Infrastructure(null, provinces, territory));
            Assert.Throws<ArgumentNullException>(() => new Infrastructure(rules, null, territory));
            Assert.Throws<ArgumentNullException>(() => new Infrastructure(rules, provinces, null));
            Assert.Throws<ArgumentException>(() => new Infrastructure(rules, tooFew, territory));
        }
    }
}
