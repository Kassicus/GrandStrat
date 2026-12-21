using System.Collections.Generic;
using System.Linq;
using GrandStrat.Simulation;
using NUnit.Framework;

namespace GrandStrat.Tests
{
    public class RuleSetTests
    {
        static Technology Tech(string id, int tier = 1, params string[] requires)
        {
            return new Technology { id = id, name = id, tier = tier, cost = 100 * tier, requires = requires };
        }

        static BuildingType Building(string id, string technology = "")
        {
            return new BuildingType
            {
                id = id, name = id, technology = technology, cost = 100, months = 6, maxLevel = 1,
                effects = new[] { new BuildingEffect(EffectKind.Output, 5) },
            };
        }

        static UnitType Unit(string id, string technology = "")
        {
            return new UnitType { id = id, name = id, technology = technology, men = 1000, cost = 50, upkeep = 2, months = 3, power = 10 };
        }

        static RuleSet Rules()
        {
            var rules = new RuleSet();
            rules.technologies.Add(Tech("steam"));
            rules.technologies.Add(Tech("rails", 2, "steam"));
            rules.buildings.Add(Building("road"));
            rules.buildings.Add(Building("railway", "rails"));
            rules.units.Add(Unit("militia"));
            rules.units.Add(Unit("guards", "rails"));
            return rules;
        }

        static void AssertProblem(RuleSet rules, string mention)
        {
            List<string> problems = rules.Validate();
            Assert.IsTrue(problems.Any(problem => problem.Contains(mention)),
                $"Expected a problem mentioning '{mention}', but got: {(problems.Count == 0 ? "none" : string.Join(" | ", problems))}");
        }

        [Test]
        public void ThingsAreFoundById()
        {
            RuleSet rules = Rules();

            Assert.AreEqual(1, rules.IndexOfTechnology("rails"));
            Assert.AreEqual(1, rules.IndexOfBuilding("railway"));
            Assert.AreEqual(1, rules.IndexOfUnit("guards"));
            Assert.AreEqual(-1, rules.IndexOfUnit("knights"));
            Assert.AreEqual(-1, rules.IndexOfUnit(null));
            Assert.AreEqual(-1, rules.IndexOfTechnology("magic"));
            Assert.AreEqual(-1, rules.IndexOfBuilding(""));
            Assert.AreEqual(-1, rules.IndexOfBuilding(null));
        }

        [Test]
        public void SoundRules_HaveNoProblems()
        {
            CollectionAssert.IsEmpty(Rules().Validate());
        }

        [Test]
        public void TwoThingsWithOneId_AreAProblem()
        {
            RuleSet rules = Rules();
            rules.technologies.Add(Tech("steam"));
            AssertProblem(rules, "steam");

            rules = Rules();
            rules.buildings.Add(Building("road"));
            AssertProblem(rules, "road");

            rules = Rules();
            rules.units.Add(Unit("militia"));
            AssertProblem(rules, "militia");
        }

        [Test]
        public void AThingWithNoId_IsAProblem()
        {
            RuleSet rules = Rules();
            rules.technologies.Add(Tech(""));
            Assert.AreEqual(1, rules.Validate().Count);

            rules = Rules();
            rules.buildings.Add(Building(null));
            Assert.AreEqual(1, rules.Validate().Count);

            rules = Rules();
            rules.units.Add(Unit(""));
            Assert.AreEqual(1, rules.Validate().Count);
        }

        [Test]
        public void ATechnology_CanOnlyBuildOnOnesThatExist()
        {
            RuleSet rules = Rules();
            rules.technologies.Add(Tech("flight", 3, "engines"));

            AssertProblem(rules, "engines");
        }

        [Test]
        public void ATechnology_CanOnlyBuildOnALowerTier()
        {
            // Which also means nothing can need itself, or go round in a circle.
            RuleSet rules = Rules();
            rules.technologies.Add(Tech("canals", 2, "rails"));
            AssertProblem(rules, "canals");

            rules = Rules();
            rules.technologies.Add(Tech("loop", 2, "loop"));
            AssertProblem(rules, "loop");
        }

        [Test]
        public void ATechnology_MustCostSomething()
        {
            RuleSet rules = Rules();
            rules.technologies[0].cost = 0;

            AssertProblem(rules, "steam");
        }

        [Test]
        public void ABuilding_CanOnlyNeedATechnologyThatExists()
        {
            RuleSet rules = Rules();
            rules.buildings.Add(Building("airfield", "flight"));

            AssertProblem(rules, "flight");
        }

        [Test]
        public void ABuilding_MustCostSomethingTakeTimeAndDoSomething()
        {
            RuleSet rules = Rules();
            rules.buildings[0].cost = 0;
            AssertProblem(rules, "road");

            rules = Rules();
            rules.buildings[0].cost = 0;
            rules.buildings[0].costShare = 0.01;
            CollectionAssert.IsEmpty(rules.Validate(), "A share of the province's output is a cost too.");

            rules = Rules();
            rules.buildings[0].months = 0;
            AssertProblem(rules, "road");

            rules = Rules();
            rules.buildings[0].maxLevel = 0;
            AssertProblem(rules, "road");

            rules = Rules();
            rules.buildings[0].effects = new BuildingEffect[0];
            AssertProblem(rules, "road");
        }

        [Test]
        public void AUnit_CanOnlyNeedATechnologyThatExists()
        {
            RuleSet rules = Rules();
            rules.units.Add(Unit("airmen", "flight"));

            AssertProblem(rules, "flight");
        }

        [Test]
        public void AUnit_MustCostSomethingTakeTimeAndBeAbleToFight()
        {
            RuleSet rules = Rules();
            rules.units[0].cost = rules.units[0].upkeep = 0;
            rules.units[0].men = 0;
            AssertProblem(rules, "militia");

            rules = Rules();
            rules.units[0].cost = rules.units[0].upkeep = 0;
            CollectionAssert.IsEmpty(rules.Validate(), "Its men have to be paid, and that is a cost too.");

            rules = Rules();
            rules.units[0].months = 0;
            AssertProblem(rules, "militia");

            rules = Rules();
            rules.units[0].power = 0;
            AssertProblem(rules, "militia");

            rules = Rules();
            rules.units[0].men = -1;
            AssertProblem(rules, "militia");
        }
    }

    public class DefaultRulesTests
    {
        RuleSet rules;

        [SetUp]
        public void SetUp()
        {
            rules = DefaultRules.Create();
        }

        [Test]
        public void TheyAreSound()
        {
            CollectionAssert.IsEmpty(rules.Validate());
            Assert.Greater(rules.technologies.Count, 8);
            Assert.Greater(rules.buildings.Count, 10);
            Assert.Greater(rules.units.Count, 3);
        }

        [Test]
        public void RulesWithNoUnits_AreGivenTheGamesOwn()
        {
            // As rules saved before there were units would be.
            RuleSet old = DefaultRules.Create();
            old.units.Clear();

            Assert.AreEqual(rules.units.Count, DefaultRules.AddMissingUnits(old));

            CollectionAssert.AreEqual(rules.units.Select(u => u.id), old.units.Select(u => u.id));
            CollectionAssert.IsEmpty(old.Validate());
        }

        [Test]
        public void RulesThatHaveUnits_KeepThem()
        {
            rules.units.RemoveRange(1, rules.units.Count - 1);
            rules.units[0].cost = 12345;

            Assert.AreEqual(0, DefaultRules.AddMissingUnits(rules));

            Assert.AreEqual(1, rules.units.Count);
            Assert.AreEqual(12345, rules.units[0].cost);
            Assert.AreEqual(0, DefaultRules.AddMissingUnits(null));
        }

        [Test]
        public void UnitsWhoseTechnologyIsGone_AreLeftOut()
        {
            var bare = new RuleSet();

            int added = DefaultRules.AddMissingUnits(bare);

            Assert.Greater(added, 0, "Infantry need no research.");
            Assert.IsTrue(bare.units.All(u => string.IsNullOrEmpty(u.technology)));
            CollectionAssert.IsEmpty(bare.Validate());
        }

        [Test]
        public void EachCall_MakesItsOwnCopy()
        {
            rules.buildings[0].cost += 1000;

            Assert.AreNotEqual(rules.buildings[0].cost, DefaultRules.Create().buildings[0].cost);
        }

        [TestCase("rail")]
        [TestCase("datacenter")]
        [TestCase("navalbase")]
        [TestCase("spacecenter")]
        public void TheBuildingsAskedFor_AreThere_AndNeedResearch(string id)
        {
            int building = rules.IndexOfBuilding(id);

            Assert.GreaterOrEqual(building, 0);
            Assert.GreaterOrEqual(rules.IndexOfTechnology(rules.buildings[building].technology), 0);
        }

        [Test]
        public void BothBranches_HaveSomethingToBuildWithoutResearch()
        {
            foreach (Branch branch in new[] { Branch.Civil, Branch.Military })
            {
                Assert.IsTrue(rules.buildings.Any(b => b.branch == branch && string.IsNullOrEmpty(b.technology)),
                    $"Nothing {branch} can be built from the start.");
            }
        }

        [Test]
        public void BothBranches_HaveResearchAndBuildings()
        {
            foreach (Branch branch in new[] { Branch.Civil, Branch.Military })
            {
                Assert.GreaterOrEqual(rules.technologies.Count(t => t.branch == branch), 4);
                Assert.GreaterOrEqual(rules.buildings.Count(b => b.branch == branch), 5);
            }
        }

        [Test]
        public void EveryTechnology_UnlocksABuilding()
        {
            foreach (Technology technology in rules.technologies)
            {
                Assert.IsTrue(rules.buildings.Any(b => b.technology == technology.id), $"{technology.name} unlocks nothing.");
            }
        }

        [Test]
        public void ABuilding_IsOfTheSameBranchAsItsTechnology()
        {
            foreach (BuildingType building in rules.buildings.Where(b => !string.IsNullOrEmpty(b.technology)))
            {
                Technology technology = rules.technologies[rules.IndexOfTechnology(building.technology)];
                Assert.AreEqual(technology.branch, building.branch, building.name);
            }
        }

        [Test]
        public void Technologies_AreListedInTheOrderTheyCanBeResearched()
        {
            // The order within a tier is the order a country's head start takes them in.
            for (int i = 1; i < rules.technologies.Count; i++)
            {
                Assert.GreaterOrEqual(rules.technologies[i].tier, rules.technologies[i - 1].tier, rules.technologies[i].name);
                Assert.GreaterOrEqual(rules.technologies[i].cost, rules.technologies[i - 1].cost, rules.technologies[i].name);
            }
        }

        [Test]
        public void AnyoneCanRaiseADivision()
        {
            Assert.IsTrue(rules.units.Any(u => u.service == Service.Army && string.IsNullOrEmpty(u.technology)),
                "No land unit can be raised without research.");
        }

        [Test]
        public void EveryService_HasAUnit_AndSomewhereToBaseIt()
        {
            var bases = new Dictionary<Service, EffectKind>
            {
                { Service.Army, EffectKind.ArmyCapacity },
                { Service.Navy, EffectKind.NavalCapacity },
                { Service.AirForce, EffectKind.AirCapacity },
            };

            foreach (KeyValuePair<Service, EffectKind> pair in bases)
            {
                Assert.IsTrue(rules.units.Any(u => u.service == pair.Key), $"The {pair.Key} has no units.");
                Assert.IsTrue(rules.buildings.Any(b => b.effects.Any(e => e.kind == pair.Value)), $"Nothing gives the {pair.Key} capacity.");
            }
        }

        [Test]
        public void ShipsAreRaisedOnTheCoast()
        {
            foreach (UnitType unit in rules.units.Where(u => u.service == Service.Navy))
            {
                Assert.IsTrue(unit.coastal, unit.name);
            }
        }

        [Test]
        public void WithinAService_LaterUnitsCostMoreAndFightHarder()
        {
            foreach (Service service in new[] { Service.Army, Service.Navy, Service.AirForce })
            {
                UnitType last = null;
                foreach (UnitType unit in rules.units.Where(u => u.service == service))
                {
                    if (last != null)
                    {
                        Assert.Greater(unit.cost, last.cost, unit.name);
                        Assert.Greater(unit.upkeep, last.upkeep, unit.name);
                        Assert.Greater(unit.power, last.power, unit.name);
                    }

                    last = unit;
                }
            }
        }

        [Test]
        public void EverythingHasANameAndADescription()
        {
            foreach (Technology technology in rules.technologies)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(technology.name), technology.id);
                Assert.IsFalse(string.IsNullOrWhiteSpace(technology.description), technology.id);
            }

            foreach (BuildingType building in rules.buildings)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(building.name), building.id);
                Assert.IsFalse(string.IsNullOrWhiteSpace(building.description), building.id);
            }

            foreach (UnitType unit in rules.units)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(unit.name), unit.id);
                Assert.IsFalse(string.IsNullOrWhiteSpace(unit.description), unit.id);
            }
        }
    }
}
