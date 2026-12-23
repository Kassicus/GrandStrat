using System.Collections.Generic;
using System.Linq;
using GrandStrat.Map;
using GrandStrat.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace GrandStrat.Tests
{
    public class ResourceRulesTests
    {
        static RuleSet Rules()
        {
            RuleSet rules = TestRules.Create();
            rules.resources.Add(new ResourceType { id = "ore", name = "Ore", price = 2, perMillionPeople = 10, effect = ShortageEffect.BuildSpeed });
            rules.deposits.Add(new Deposit { resource = "ore", country = "W", share = 1 });
            return rules;
        }

        [Test]
        public void RulesWithAResourceAndADeposit_CanBePlayed()
        {
            RuleSet rules = Rules();

            CollectionAssert.IsEmpty(rules.Validate());
            Assert.AreEqual(0, rules.IndexOfResource("ore"));
            Assert.AreEqual(-1, rules.IndexOfResource("gold"));
        }

        [Test]
        public void TheGamesOwnRules_HaveResourcesAndDeposits_AndCanBePlayed()
        {
            RuleSet rules = DefaultRules.Create();

            CollectionAssert.IsEmpty(rules.Validate());
            Assert.GreaterOrEqual(rules.resources.Count, 3);
            foreach (ResourceType resource in rules.resources)
            {
                Assert.IsTrue(rules.deposits.Any(deposit => deposit.resource == resource.id), $"Nothing says where {resource.name} is found.");
                Assert.IsNotEmpty(resource.name);
                Assert.IsNotEmpty(resource.description);
            }
        }

        [Test]
        public void EachShortage_HurtsSomethingDifferent()
        {
            RuleSet rules = DefaultRules.Create();

            CollectionAssert.AllItemsAreUnique(rules.resources.Select(resource => resource.effect).ToList());
        }

        [Test]
        public void TwoResourcesWithOneId_AreAProblem()
        {
            RuleSet rules = Rules();
            rules.resources.Add(new ResourceType { id = "ore", name = "More ore", price = 1, perMillionPeople = 1 });

            Assert.That(rules.Validate(), Has.Some.Contains("More than one resource has the id 'ore'"));
        }

        [Test]
        public void AResourceWithNoPrice_OrThatNobodyNeeds_IsAProblem()
        {
            RuleSet rules = Rules();
            rules.resources.Add(new ResourceType { id = "free", name = "Free", price = 0, perMillionPeople = 1 });
            rules.resources.Add(new ResourceType { id = "useless", name = "Useless", price = 1 });

            List<string> problems = rules.Validate();

            Assert.That(problems, Has.Some.Contains("'free' has no price"));
            Assert.That(problems, Has.Some.Contains("Nobody needs the resource 'useless'"));
        }

        [Test]
        public void ADepositOfSomethingThatDoesNotExist_OrWithNothingInIt_IsAProblem()
        {
            RuleSet rules = Rules();
            rules.deposits.Add(new Deposit { resource = "gold", country = "W", share = 1 });
            rules.deposits.Add(new Deposit { resource = "ore", country = "E", share = 0 });

            List<string> problems = rules.Validate();

            Assert.That(problems, Has.Some.Contains("'gold', which doesn't exist"));
            Assert.That(problems, Has.Some.Contains("'ore' in 'E' has nothing in it"));
        }

        [Test]
        public void WhatACountryNeeds_FollowsItsPeopleItsOutputAndItsUnitsEquipment()
        {
            var fuel = new ResourceType { perMillionPeople = 2, perBillionOutput = 3, perUpkeepMillion = 0.5 };

            Assert.AreEqual(2 * 4 + 3 * 10 + 0.5 * 40, fuel.NeedOf(4000000, 10000, 40), 1e-9);
            Assert.AreEqual(0, fuel.NeedOf(0, 0), 1e-9);
        }

        [Test]
        public void RulesFromBeforeThereWereResources_AreGivenTheGamesOwn()
        {
            RuleSet old = DefaultRules.Create();
            old.resources.Clear();
            old.deposits.Clear();
            old.buildings.RemoveAll(building => building.effects.Any(effect => effect.kind == EffectKind.Extraction));
            int buildings = old.buildings.Count;

            Assert.IsTrue(DefaultRules.AddMissingResources(old));

            RuleSet fresh = DefaultRules.Create();
            Assert.AreEqual(fresh.resources.Count, old.resources.Count);
            Assert.AreEqual(fresh.deposits.Count, old.deposits.Count);
            Assert.AreEqual(buildings + 1, old.buildings.Count, "The building that raises a province's yield comes with them.");
            CollectionAssert.AreEqual(fresh.buildings.Select(building => building.id), old.buildings.Select(building => building.id),
                "And it goes where the game's own rules have it.");
            CollectionAssert.IsEmpty(old.Validate());
        }

        [Test]
        public void RulesThatAlreadyHaveResources_AreLeftAlone()
        {
            RuleSet rules = Rules();

            Assert.IsFalse(DefaultRules.AddMissingResources(rules));
            Assert.AreEqual(1, rules.resources.Count);
            Assert.IsFalse(DefaultRules.AddMissingResources(null));
        }
    }

    public class ResourceMapTests
    {
        const int A = 0, B = 1, C = 2, D = 3;

        // West holds A. East holds B and D. Mid holds C. 3.6 million people in all.
        static List<ProvinceDefinition> Provinces()
        {
            return new List<ProvinceDefinition>
            {
                new ProvinceDefinition { id = "A", name = "Aland", country = 0, population = 1000000, gdpMillionsUsd = 12000, areaKm2 = 100 },
                new ProvinceDefinition { id = "B", name = "Bland", country = 1, population = 2000000, gdpMillionsUsd = 24000, areaKm2 = 300 },
                new ProvinceDefinition { id = "C", name = "Cland", country = 2, population = 100000, gdpMillionsUsd = 6000, areaKm2 = 10 },
                new ProvinceDefinition { id = "D", name = "Dland", country = 1, population = 500000, gdpMillionsUsd = 1200, areaKm2 = 100 },
            };
        }

        static List<CountryDefinition> Countries()
        {
            return new List<CountryDefinition>
            {
                new CountryDefinition { id = "W", name = "West" },
                new CountryDefinition { id = "E", name = "East" },
                new CountryDefinition { id = "M", name = "Mid" },
            };
        }

        // Ten units for every million people: the world needs 36, and makes half as much again.
        static RuleSet Rules(double spread = 0, params Deposit[] deposits)
        {
            var rules = new RuleSet();
            rules.resources.Add(new ResourceType { id = "ore", name = "Ore", price = 2, perMillionPeople = 10, abundance = 1.5, spread = spread });
            rules.deposits.AddRange(deposits);
            return rules;
        }

        static Deposit Ore(string country, double share, params string[] provinces)
        {
            return new Deposit { resource = "ore", country = country, share = share, provinces = provinces };
        }

        [Test]
        public void TheWorldMakesWhatItNeeds_TimesTheAbundance_SharedOutByDeposit()
        {
            var problems = new List<string>();

            ResourceMap map = ResourceMap.Create(Rules(0, Ore("W", 1), Ore("E", 3)), Provinces(), Countries(), problems);

            CollectionAssert.IsEmpty(problems);
            Assert.AreEqual(1, map.ResourceCount);
            Assert.AreEqual(54, map.TotalOf(0), 1e-9);
            Assert.AreEqual(13.5, map.YieldOf(A, 0), 1e-9);
            Assert.AreEqual(0, map.YieldOf(C, 0), 1e-9);

            // East's is spread over its provinces by area.
            Assert.AreEqual(40.5 * 0.75, map.YieldOf(B, 0), 1e-9);
            Assert.AreEqual(40.5 * 0.25, map.YieldOf(D, 0), 1e-9);
            Assert.IsTrue(map.HasAny(A));
            Assert.IsFalse(map.HasAny(C));
        }

        [Test]
        public void ADepositWithNamedProvinces_LiesOnlyInThem()
        {
            ResourceMap map = ResourceMap.Create(Rules(0, Ore("W", 1), Ore("E", 3, "Dland")), Provinces(), Countries());

            Assert.AreEqual(40.5, map.YieldOf(D, 0), 1e-9);
            Assert.AreEqual(0, map.YieldOf(B, 0), 1e-9);
        }

        [Test]
        public void ProvincesAreNamedWithoutRegardToCase()
        {
            ResourceMap map = ResourceMap.Create(Rules(0, Ore("E", 1, "dLAND")), Provinces(), Countries());

            Assert.AreEqual(54, map.YieldOf(D, 0), 1e-9);
        }

        [Test]
        public void ANamedProvinceThatIsNotThere_IsReported_AndTheRestHaveTheDeposit()
        {
            var problems = new List<string>();

            ResourceMap map = ResourceMap.Create(Rules(0, Ore("E", 1, "Dland", "Nowhere")), Provinces(), Countries(), problems);

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("Nowhere", problems[0]);
            Assert.AreEqual(54, map.YieldOf(D, 0), 1e-9);
        }

        [Test]
        public void WhenNoneOfTheNamedProvincesIsThere_TheDepositIsSpreadOverTheCountry()
        {
            var problems = new List<string>();

            ResourceMap map = ResourceMap.Create(Rules(0, Ore("E", 1, "Nowhere")), Provinces(), Countries(), problems);

            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(54 * 0.75, map.YieldOf(B, 0), 1e-9);
            Assert.AreEqual(54 * 0.25, map.YieldOf(D, 0), 1e-9);
        }

        [Test]
        public void ANameOnlyFindsProvincesOfTheDepositsOwnCountry()
        {
            var problems = new List<string>();

            ResourceMap map = ResourceMap.Create(Rules(0, Ore("W", 1, "Bland")), Provinces(), Countries(), problems);

            Assert.AreEqual(1, problems.Count);
            Assert.AreEqual(54, map.YieldOf(A, 0), 1e-9);
            Assert.AreEqual(0, map.YieldOf(B, 0), 1e-9);
        }

        [Test]
        public void ADepositInACountryThatIsNotOnTheMap_IsReported_AndTheOthersHaveItsShare()
        {
            var problems = new List<string>();

            ResourceMap map = ResourceMap.Create(Rules(0, Ore("W", 1), Ore("Atlantis", 9)), Provinces(), Countries(), problems);

            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("Atlantis", problems[0]);
            Assert.AreEqual(54, map.YieldOf(A, 0), 1e-9);
        }

        [Test]
        public void WhatIsSpread_GoesToEachCountryByItsPeople()
        {
            ResourceMap map = ResourceMap.Create(Rules(1), Provinces(), Countries());

            Assert.AreEqual(54, map.TotalOf(0), 1e-9);
            Assert.AreEqual(15, map.YieldOf(A, 0), 1e-9);
            Assert.AreEqual(1.5, map.YieldOf(C, 0), 1e-9);
            Assert.AreEqual(37.5, map.YieldOf(B, 0) + map.YieldOf(D, 0), 1e-9);
        }

        [Test]
        public void WithinACountry_WhatIsSpreadFavoursProvincesWithBothPeopleAndLand()
        {
            ResourceMap map = ResourceMap.Create(Rules(1), Provinces(), Countries());

            // The root of people times land: B has four times the people and three times the land of D.
            double b = Mathf.Sqrt(2000000f * 300f), d = Mathf.Sqrt(500000f * 100f);
            Assert.AreEqual(37.5 * b / (b + d), map.YieldOf(B, 0), 1e-4);
            Assert.AreEqual(37.5 * d / (b + d), map.YieldOf(D, 0), 1e-4);
        }

        [Test]
        public void PartSpreadAndPartInDeposits_AddUp()
        {
            ResourceMap map = ResourceMap.Create(Rules(0.5, Ore("M", 1)), Provinces(), Countries());

            Assert.AreEqual(54, map.TotalOf(0), 1e-9);
            Assert.AreEqual(7.5, map.YieldOf(A, 0), 1e-9);
            Assert.AreEqual(27 + 0.75, map.YieldOf(C, 0), 1e-9);
        }

        [Test]
        public void AResourceWithNoDepositAnywhere_IsAllSpread()
        {
            ResourceMap map = ResourceMap.Create(Rules(0), Provinces(), Countries());

            Assert.AreEqual(54, map.TotalOf(0), 1e-9);
            Assert.AreEqual(15, map.YieldOf(A, 0), 1e-9);
        }

        [Test]
        public void RulesWithNoResources_MakeAMapOfNothing()
        {
            ResourceMap map = ResourceMap.Create(new RuleSet(), Provinces(), Countries());

            Assert.AreEqual(0, map.ResourceCount);
            Assert.AreEqual(0, map.YieldOf(A, 0));
            Assert.IsFalse(map.HasAny(A));
        }

        [Test]
        public void AYieldCanBeSetByHand()
        {
            var map = new ResourceMap(4, 2);

            map.SetYield(B, 1, 12);

            Assert.AreEqual(12, map.YieldOf(B, 1));
            Assert.AreEqual(12, map.TotalOf(1));
            Assert.AreEqual(0, map.YieldOf(B, 0));
            Assert.AreEqual(0, map.YieldOf(9, 1), "A province that isn't there yields nothing.");
            Assert.IsTrue(map.HasAny(B));
        }
    }
}
