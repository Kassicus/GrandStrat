using System;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The technologies, buildings and units the game comes with. The rules asset is made from these,
    /// and a game with no rules asset plays by them.
    ///
    /// Civil buildings mostly earn their keep: they raise a province's output or a country's research,
    /// and cost in proportion to the province, so they pay back at the same rate anywhere. Military
    /// buildings cost the same wherever they stand and give a country somewhere to raise, base and
    /// shelter its forces.
    ///
    /// A unit's equipment costs the same for everyone, and its men are paid by what their country
    /// produces per head. So infantry, which is nearly all men, is what a poor country can afford in
    /// numbers, and armour, ships and aircraft, which are mostly machines, are what a rich one buys.
    /// </summary>
    public static class DefaultRules
    {
        public static RuleSet Create()
        {
            var rules = new RuleSet();

            // Technologies, a tier at a time. Within a tier, the order is the order a country's head start takes them in.
            Add(rules, Technology("logistics", "Modern Logistics", Branch.Civil, 1,
                "Freight and passengers planned as one system, from the quay to the railhead."));
            Add(rules, Technology("grid", "Grid Modernisation", Branch.Civil, 1,
                "Power that reaches every workshop and stays on."));
            Add(rules, Technology("fieldworks", "Field Engineering", Branch.Military, 1,
                "Digging in, and building where there are no builders."));
            Add(rules, Technology("naval", "Naval Engineering", Branch.Military, 1,
                "Dry docks, deep berths and the yards to keep warships at sea."));

            Add(rules, Technology("aviation", "Military Aviation", Branch.Military, 2,
                "Hardened runways, and the crews to keep aircraft flying.", "fieldworks"));
            Add(rules, Technology("automation", "Industrial Automation", Branch.Civil, 2,
                "Factories that run themselves through the night.", "grid"));
            Add(rules, Technology("networks", "Digital Networks", Branch.Civil, 2,
                "Fibre, exchanges and the halls of machines at the end of them.", "grid"));

            Add(rules, Technology("rocketry", "Rocketry", Branch.Military, 3,
                "Guided missiles, and the engines that lift them.", "aviation"));
            Add(rules, Technology("carriers", "Carrier Aviation", Branch.Military, 3,
                "Airfields that go to sea.", "naval", "aviation"));
            Add(rules, Technology("reactors", "Advanced Reactors", Branch.Civil, 3,
                "Nuclear plants a country can build to a schedule.", "automation"));
            Add(rules, Technology("highspeed", "High-Speed Rail", Branch.Civil, 3,
                "Dedicated lines that bring cities within an hour of each other.", "logistics", "automation"));

            Add(rules, Technology("orbital", "Orbital Launch", Branch.Civil, 4,
                "Putting a payload into orbit, and doing it again next month.", "rocketry", "networks"));

            // Civil buildings.
            Add(rules, Building("roads", "Road network", Branch.Civil, null,
                "Paved roads to every town. Everything else is built faster for them.",
                cost: 20, costShare: 0.005, months: 6, maxLevel: 2,
                Effect(EffectKind.Output, 3), Effect(EffectKind.BuildSpeed, 10)));
            Add(rules, Building("university", "University", Branch.Civil, null,
                "Trains the people who do a country's research. The richer the province, the more it adds.",
                cost: 100, costShare: 0.008, months: 12, maxLevel: 2,
                Effect(EffectKind.ResearchPerOutput, 0.5)));
            Add(rules, Building("rail", "Rail network", Branch.Civil, "logistics",
                "Lines linking the province's towns to each other and to its neighbours.",
                cost: 300, costShare: 0.012, months: 18, maxLevel: 2,
                Effect(EffectKind.Output, 5), Effect(EffectKind.BuildSpeed, 20)));
            Add(rules, Building("port", "Commercial port", Branch.Civil, "logistics",
                "Container berths and the cranes to work them.",
                cost: 200, costShare: 0.01, months: 12, maxLevel: 2,
                Effect(EffectKind.Output, 6)).OnTheCoast());
            Add(rules, Building("powergrid", "Power grid", Branch.Civil, "grid",
                "New lines and substations, so that industry never waits for power.",
                cost: 0, costShare: 0.012, months: 9, maxLevel: 2,
                Effect(EffectKind.Output, 6)));
            Add(rules, Building("industry", "Industrial zone", Branch.Civil, "automation",
                "Serviced land for modern factories, and the factories to go with it.",
                cost: 0, costShare: 0.02, months: 12, maxLevel: 3,
                Effect(EffectKind.Output, 10)));
            Add(rules, Building("datacenter", "Data center", Branch.Civil, "networks",
                "Halls of computers for the province's laboratories and firms.",
                cost: 1000, costShare: 0.01, months: 12, maxLevel: 3,
                Effect(EffectKind.ResearchPerOutput, 1), Effect(EffectKind.Output, 2)));
            Add(rules, Building("reactor", "Nuclear plant", Branch.Civil, "reactors",
                "Cheap, steady power for decades, once it is finally built.",
                cost: 6000, costShare: 0.015, months: 30, maxLevel: 1,
                Effect(EffectKind.Output, 12)));
            Add(rules, Building("highspeedrail", "High-speed line", Branch.Civil, "highspeed",
                "A dedicated passenger line through the province.",
                cost: 2000, costShare: 0.02, months: 24, maxLevel: 1,
                Effect(EffectKind.Output, 8), Effect(EffectKind.BuildSpeed, 30)));
            Add(rules, Building("spacecenter", "Space center", Branch.Civil, "orbital",
                "A launch site and the institutes around it. A country has only one.",
                cost: 15000, costShare: 0, months: 36, maxLevel: 1,
                Effect(EffectKind.Research, 25)).LimitedTo(1));

            // Military buildings.
            Add(rules, Building("armybase", "Army base", Branch.Military, null,
                "Barracks, ranges and depots. Somewhere to raise and keep land forces.",
                cost: 400, costShare: 0, months: 9, maxLevel: 2,
                Effect(EffectKind.ArmyCapacity, 2), Effect(EffectKind.Manpower, 10)));
            Add(rules, Building("fort", "Fortifications", Branch.Military, "fieldworks",
                "Prepared positions that make the province costly to take.",
                cost: 300, costShare: 0.002, months: 9, maxLevel: 3,
                Effect(EffectKind.Defence, 1)));
            Add(rules, Building("navalbase", "Naval base", Branch.Military, "naval",
                "A home port for warships, with the docks to repair them.",
                cost: 3000, costShare: 0, months: 18, maxLevel: 2,
                Effect(EffectKind.NavalCapacity, 4)).OnTheCoast());
            Add(rules, Building("airbase", "Air base", Branch.Military, "aviation",
                "Runways, shelters and fuel for combat aircraft.",
                cost: 2000, costShare: 0, months: 12, maxLevel: 2,
                Effect(EffectKind.AirCapacity, 3)));
            Add(rules, Building("missiles", "Missile battery", Branch.Military, "rocketry",
                "Launchers and radar that keep ships and aircraft at a distance.",
                cost: 2500, costShare: 0, months: 12, maxLevel: 1,
                Effect(EffectKind.Defence, 2)));
            Add(rules, Building("carrierdock", "Carrier dock", Branch.Military, "carriers",
                "A deep-water berth for a carrier and the air group she brings.",
                cost: 8000, costShare: 0, months: 30, maxLevel: 1,
                Effect(EffectKind.NavalCapacity, 6), Effect(EffectKind.AirCapacity, 2)).OnTheCoast());

            // Units, a service at a time, the plainest first.
            Add(rules, Unit("infantry", "Infantry division", Service.Army, null,
                "Ten thousand riflemen with light guns and trucks. Cheap to equip, and as dear as its men's pay.",
                men: 10000, cost: 20, upkeep: 0.5, months: 4, power: 10));
            Add(rules, Unit("mechanised", "Mechanised division", Service.Army, "fieldworks",
                "Infantry that rides to battle in armoured carriers, with engineers and guns that keep up.",
                men: 10000, cost: 400, upkeep: 6, months: 6, power: 22));
            Add(rules, Unit("armoured", "Armoured division", Service.Army, "automation",
                "Tanks in the hundreds, and the workshops that keep them running.",
                men: 10000, cost: 1500, upkeep: 20, months: 9, power: 40));

            Add(rules, Unit("squadron", "Naval squadron", Service.Navy, "naval",
                "Destroyers and frigates that hold a stretch of sea.",
                men: 3000, cost: 2500, upkeep: 25, months: 12, power: 30).OnTheCoast());
            Add(rules, Unit("carriergroup", "Carrier group", Service.Navy, "carriers",
                "A carrier, her aircraft and the ships that guard her.",
                men: 7000, cost: 12000, upkeep: 110, months: 24, power: 110).OnTheCoast());

            Add(rules, Unit("airwing", "Air wing", Service.AirForce, "aviation",
                "Some seventy combat aircraft, with their crews and ground staff.",
                men: 2000, cost: 2000, upkeep: 30, months: 9, power: 35));

            return rules;
        }

        /// <summary>
        /// Gives rules that have no units at all the game's own, leaving out any that need a technology
        /// the rules don't have. For rules saved before there were units; rules that already have
        /// units, however few, are left exactly as they are.
        /// </summary>
        /// <returns>How many units were added.</returns>
        public static int AddMissingUnits(RuleSet rules)
        {
            if (rules == null || rules.units == null || rules.units.Count > 0) return 0;

            foreach (UnitType unit in Create().units)
            {
                if (string.IsNullOrEmpty(unit.technology) || rules.IndexOfTechnology(unit.technology) >= 0) rules.units.Add(unit);
            }

            return rules.units.Count;
        }

        /// <summary>What a tier of technology costs to research.</summary>
        public static double CostOfTier(int tier)
        {
            switch (tier)
            {
                case 1: return 100;
                case 2: return 250;
                case 3: return 600;
                default: return 1200;
            }
        }

        static void Add(RuleSet rules, Technology technology)
        {
            rules.technologies.Add(technology);
        }

        static void Add(RuleSet rules, BuildingType building)
        {
            rules.buildings.Add(building);
        }

        static void Add(RuleSet rules, UnitType unit)
        {
            rules.units.Add(unit);
        }

        static Technology Technology(string id, string name, Branch branch, int tier, string description, params string[] requires)
        {
            return new Technology
            {
                id = id, name = name, branch = branch, tier = tier, cost = CostOfTier(tier),
                requires = requires ?? Array.Empty<string>(), description = description,
            };
        }

        static BuildingType Building(string id, string name, Branch branch, string technology, string description,
            double cost, double costShare, int months, int maxLevel, params BuildingEffect[] effects)
        {
            return new BuildingType
            {
                id = id, name = name, branch = branch, technology = technology ?? string.Empty, description = description,
                cost = cost, costShare = costShare, months = months, maxLevel = maxLevel, effects = effects,
            };
        }

        static UnitType Unit(string id, string name, Service service, string technology, string description,
            int men, double cost, double upkeep, int months, double power)
        {
            return new UnitType
            {
                id = id, name = name, service = service, technology = technology ?? string.Empty, description = description,
                men = men, cost = cost, upkeep = upkeep, months = months, power = power,
            };
        }

        static BuildingEffect Effect(EffectKind kind, double amount)
        {
            return new BuildingEffect(kind, amount);
        }

        static BuildingType OnTheCoast(this BuildingType building)
        {
            building.coastal = true;
            return building;
        }

        static UnitType OnTheCoast(this UnitType unit)
        {
            unit.coastal = true;
            return unit;
        }

        static BuildingType LimitedTo(this BuildingType building, int count)
        {
            building.countryLimit = count;
            return building;
        }
    }
}
