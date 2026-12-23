using System;
using UnityEngine;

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
            Add(rules, ExtractionWorks());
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

            AddResources(rules);
            return rules;
        }

        /// <summary>The one building that raises what a province yields. It does nothing where nothing is found.</summary>
        const string ExtractionId = "extraction";

        static BuildingType ExtractionWorks()
        {
            return Building(ExtractionId, "Mines and wells", Branch.Civil, null,
                "New shafts, wells and better seed. The province yields more of every resource found in it.",
                cost: 150, costShare: 0.002, months: 9, maxLevel: 3,
                Effect(EffectKind.Extraction, 20));
        }

        /// <summary>
        /// The resources, and where in the world they are found.
        ///
        /// Each feeds one thing: grain the people a country draws its income from, oil its forces,
        /// metals whatever it builds, rare earths its research. What a country needs follows its
        /// people and its output, so the rich need most of everything but grain.
        ///
        /// The shares are rough ones, from general knowledge of who produces what; they are not
        /// taken from any dataset, and they are shares of whatever the world is given (see
        /// <see cref="ResourceMap"/>), not tonnes or barrels. Prices are set so that a country that
        /// buys nearly all it uses spends about a tenth of its income on it, and one that sells a
        /// great deal can as much as double what it takes in.
        /// </summary>
        static void AddResources(RuleSet rules)
        {
            rules.resources.Add(new ResourceType
            {
                id = "grain", name = "Grain", color = new Color32(0xE6, 0xC4, 0x53, 0xFF),
                description = "Wheat, rice and maize. A country that can't feed its people takes in less from them.",
                price = 0.4, perMillionPeople = 1,
                effect = ShortageEffect.Income, penalty = 0.3, abundance = 1.1, spread = 0.8,
            });
            rules.resources.Add(new ResourceType
            {
                id = "oil", name = "Oil", color = new Color32(0xF0, 0x80, 0x3C, 0xFF),
                description = "Oil and gas: fuel for industry, and for every tank, ship and aircraft. Short of it, units can't be kept ready.",
                price = 3, perBillionOutput = 0.05, perUpkeepMillion = 0.1,
                effect = ShortageEffect.Readiness, penalty = 0.75, abundance = 1.25, spread = 0,
            });
            rules.resources.Add(new ResourceType
            {
                id = "metals", name = "Metals", color = new Color32(0x8F, 0xB8, 0xDE, 0xFF),
                description = "Iron ore, copper and bauxite. Short of them, everything a country builds goes up more slowly.",
                price = 2, perBillionOutput = 0.03,
                effect = ShortageEffect.BuildSpeed, penalty = 0.6, abundance = 1.1, spread = 0.1,
            });
            rules.resources.Add(new ResourceType
            {
                id = "rare", name = "Rare earths", color = new Color32(0x5F, 0xD6, 0xB0, 0xFF),
                description = "Rare earths, lithium and cobalt, for electronics and batteries. Short of them, research slows.",
                price = 6, perBillionOutput = 0.01,
                effect = ShortageEffect.Research, penalty = 0.5, abundance = 1.1, spread = 0,
            });

            // Grain: most is eaten where it is grown (the spread); these are the countries that feed the rest.
            Found(rules, "grain", "USA", 17, "Kansas", "Iowa", "Nebraska", "Illinois", "North Dakota", "South Dakota", "Minnesota", "Indiana", "Missouri", "Ohio", "Montana", "Oklahoma", "Texas");
            Found(rules, "grain", "BRA", 11, "Mato Grosso", "Paraná", "Rio Grande do Sul", "Goiás", "Mato Grosso do Sul", "Minas Gerais", "Bahia");
            Found(rules, "grain", "RUS", 9, "Krasnodar Krai", "Rostov", "Stavropol Krai", "Voronezh", "Volgograd", "Saratov", "Kursk", "Tambov", "Orenburg", "Omsk", "Novosibirsk", "Republic of Tatarstan", "Bashkortostan");
            Found(rules, "grain", "ARG", 8, "Buenos Aires", "Córdoba", "Santa Fe", "Entre Ríos", "La Pampa");
            Found(rules, "grain", "UKR", 7, "Poltava", "Vinnytsia", "Kharkiv", "Dnipropetrovsk", "Odessa", "Kirovohrad", "Cherkasy", "Kherson", "Mykolaiv", "Zaporizhzhia", "Sumy", "Chernihiv");
            Found(rules, "grain", "CAN", 7, "Saskatchewan", "Alberta", "Manitoba");
            Found(rules, "grain", "AUS", 6, "New South Wales", "Western Australia", "Victoria", "South Australia", "Queensland");
            Found(rules, "grain", "IND", 6, "Uttar Pradesh", "Punjab", "Madhya Pradesh", "Haryana", "West Bengal", "Andhra Pradesh", "Bihar", "Rajasthan", "Telangana");
            Found(rules, "grain", "FRA", 5, "Eure-et-Loir", "Marne", "Somme", "Aisne", "Oise", "Seine-et-Marne", "Loiret", "Aube", "Eure", "Pas-de-Calais", "Vienne", "Cher", "Indre", "Yonne", "Gers");
            Found(rules, "grain", "CHN", 3, "Heilongjiang", "Henan", "Shandong", "Jilin", "Anhui", "Hebei", "Jiangsu", "Sichuan", "Hunan", "Hubei");
            Found(rules, "grain", "THA", 3);
            Found(rules, "grain", "VNM", 2.5);
            Found(rules, "grain", "KAZ", 2, "Kostanay", "Akmola", "North Kazakhstan");
            Found(rules, "grain", "DEU", 2);
            Found(rules, "grain", "POL", 1.5);
            Found(rules, "grain", "ROU", 1.5);
            Found(rules, "grain", "PAK", 1.5);
            Found(rules, "grain", "PRY", 1.2);
            Found(rules, "grain", "URY", 1);
            Found(rules, "grain", "IDN", 1);
            Found(rules, "grain", "MMR", 1);
            Found(rules, "grain", "HUN", 0.8);
            Found(rules, "grain", "ZAF", 0.8);
            Found(rules, "grain", "TUR", 0.8);
            Found(rules, "grain", "BGR", 0.7);
            Found(rules, "grain", "MEX", 0.6);
            Found(rules, "grain", "NZL", 0.5);
            Found(rules, "grain", "ESP", 0.5);
            Found(rules, "grain", "KHM", 0.4);
            Found(rules, "grain", "SRB", 0.4);
            Found(rules, "grain", "GBR", 0.4);
            Found(rules, "grain", "NGA", 0.4);
            Found(rules, "grain", "DNK", 0.3);
            Found(rules, "grain", "LTU", 0.3);
            Found(rules, "grain", "CZE", 0.3);

            // Oil and gas.
            Found(rules, "oil", "USA", 18, "Texas", "North Dakota", "New Mexico", "Oklahoma", "Alaska", "Louisiana", "Pennsylvania", "Colorado", "Wyoming", "California");
            Found(rules, "oil", "RUS", 12, "Khanty-Mansi Autonomous Okrug", "Yamalo-Nenets Autonomous Okrug", "Republic of Tatarstan", "Tyumen", "Sakhalin", "Komi Republic", "Orenburg", "Krasnoyarsk Krai", "Sakha Republic", "Bashkortostan", "Nenets Autonomous Okrug");
            Found(rules, "oil", "SAU", 11, "Eastern");
            Found(rules, "oil", "CAN", 5.5, "Alberta", "Saskatchewan", "Newfoundland and Labrador", "British Columbia");
            Found(rules, "oil", "IRN", 5, "Khuzestan", "Bushehr", "Fars", "Kohgiluyeh and Boyer-Ahmad", "Ilam", "Hormozgan");
            Found(rules, "oil", "CHN", 4.5, "Heilongjiang", "Xinjiang", "Shaanxi", "Shandong", "Sichuan");
            Found(rules, "oil", "IRQ", 4.5, "Basra", "Kirkuk", "Maysan", "Dhi Qar", "Erbil");
            Found(rules, "oil", "ARE", 4, "Emirate of Abu Dhabi", "Emirate of Dubai");
            Found(rules, "oil", "QAT", 3.5);
            Found(rules, "oil", "BRA", 3, "Rio de Janeiro", "Espírito Santo", "São Paulo", "Bahia", "Rio Grande do Norte", "Amazonas");
            Found(rules, "oil", "KWT", 3);
            Found(rules, "oil", "NOR", 2.8, "Rogaland", "Hordaland", "Møre og Romsdal", "Nordland", "Finnmark");
            Found(rules, "oil", "DZA", 2.2, "Ouargla", "Illizi", "Laghouat", "Adrar");
            Found(rules, "oil", "KAZ", 2, "Atyrau", "Mangystau", "West Kazakhstan", "Aktobe", "Kyzylorda");
            Found(rules, "oil", "MEX", 2, "Tabasco", "Campeche", "Veracruz", "Tamaulipas", "Chiapas");
            Found(rules, "oil", "NGA", 2, "Rivers State", "Delta State", "Bayelsa State", "Akwa Ibom State");
            Found(rules, "oil", "AUS", 2, "Western Australia", "Queensland", "Victoria", "Northern Territory");
            Found(rules, "oil", "LBY", 1.3, "Ajdabiya", "Murzuq", "Sirte");
            Found(rules, "oil", "AGO", 1.3);
            Found(rules, "oil", "OMN", 1.2);
            Found(rules, "oil", "IDN", 1.2, "Riau", "East Kalimantan", "Aceh", "South Sumatra", "West Papua");
            Found(rules, "oil", "MYS", 1.2);
            Found(rules, "oil", "TKM", 0.8);
            Found(rules, "oil", "EGY", 1.2);
            Found(rules, "oil", "VEN", 1, "Zulia", "Anzoátegui", "Monagas");
            Found(rules, "oil", "GBR", 1, "Highlands and Islands", "North Eastern");
            Found(rules, "oil", "AZE", 1);
            Found(rules, "oil", "IND", 0.9, "Gujarat", "Assam", "Rajasthan", "Maharashtra");
            Found(rules, "oil", "ARG", 0.9, "Neuquén", "Chubut", "Santa Cruz", "Mendoza");
            Found(rules, "oil", "COL", 0.8);
            Found(rules, "oil", "UZB", 0.6);
            Found(rules, "oil", "ECU", 0.5);
            Found(rules, "oil", "THA", 0.4);
            Found(rules, "oil", "TTO", 0.4);
            Found(rules, "oil", "COG", 0.3);
            Found(rules, "oil", "GUY", 0.15);
            Found(rules, "oil", "VNM", 0.3);
            Found(rules, "oil", "PAK", 0.3);
            Found(rules, "oil", "NLD", 0.3);
            Found(rules, "oil", "UKR", 0.3);
            Found(rules, "oil", "GAB", 0.2);
            Found(rules, "oil", "GNQ", 0.2);
            Found(rules, "oil", "BRN", 0.2);
            Found(rules, "oil", "BHR", 0.2);
            Found(rules, "oil", "ROU", 0.2);
            Found(rules, "oil", "TCD", 0.1);

            // Metals: iron ore above all, with copper and bauxite.
            Found(rules, "metals", "AUS", 18, "Western Australia", "Queensland", "New South Wales", "South Australia");
            Found(rules, "metals", "CHN", 15, "Hebei", "Liaoning", "Shanxi", "Inner Mongolia", "Sichuan", "Yunnan", "Anhui");
            Found(rules, "metals", "BRA", 11, "Minas Gerais", "Pará", "Goiás", "Bahia", "Mato Grosso do Sul");
            Found(rules, "metals", "IND", 7, "Odisha", "Chhattisgarh", "Jharkhand", "Karnataka", "Goa");
            Found(rules, "metals", "RUS", 6, "Kursk", "Belgorod", "Sverdlovsk", "Chelyabinsk", "Kemerovo", "Krasnoyarsk Krai", "Murmansk", "Karelia");
            Found(rules, "metals", "CHL", 5, "Antofagasta", "Atacama", "Tarapacá", "Coquimbo");
            Found(rules, "metals", "ZAF", 4.5, "Northern Cape", "Limpopo", "North West", "Mpumalanga");
            Found(rules, "metals", "USA", 4, "Minnesota", "Michigan", "Arizona", "Utah", "Nevada");
            Found(rules, "metals", "PER", 3.5, "Áncash", "Arequipa", "Cusco Departament", "Apurímac", "Moquegua", "Cajamarca");
            Found(rules, "metals", "CAN", 3.5, "Quebec", "Newfoundland and Labrador", "Ontario", "British Columbia");
            Found(rules, "metals", "IDN", 3, "Papua", "Central Sulawesi", "Southeast Sulawesi", "West Kalimantan", "North Maluku");
            Found(rules, "metals", "UKR", 2.5, "Dnipropetrovsk", "Poltava", "Zaporizhzhia", "Donetsk");
            Found(rules, "metals", "KAZ", 2.5, "Karaganda", "Kostanay", "East Kazakhstan", "Pavlodar");
            Found(rules, "metals", "COD", 1.5, "Katanga");
            Found(rules, "metals", "GIN", 0.8);
            Found(rules, "metals", "SWE", 1.5, "Norrbotten", "Västerbotten");
            Found(rules, "metals", "ZMB", 1);
            Found(rules, "metals", "MEX", 1.5, "Sonora", "Zacatecas", "Chihuahua", "Coahuila");
            Found(rules, "metals", "IRN", 1.2);
            Found(rules, "metals", "TUR", 0.8);
            Found(rules, "metals", "MNG", 0.5);
            Found(rules, "metals", "PHL", 0.8);
            Found(rules, "metals", "POL", 0.6);
            Found(rules, "metals", "MRT", 0.3);
            Found(rules, "metals", "VNM", 0.5);
            Found(rules, "metals", "GHA", 0.4);
            Found(rules, "metals", "BOL", 0.4);
            Found(rules, "metals", "PNG", 0.4);
            Found(rules, "metals", "UZB", 0.4);
            Found(rules, "metals", "ZWE", 0.4);
            Found(rules, "metals", "FIN", 0.3);
            Found(rules, "metals", "MAR", 0.3);
            Found(rules, "metals", "BWA", 0.3);
            Found(rules, "metals", "NAM", 0.3);
            Found(rules, "metals", "TZA", 0.3);
            Found(rules, "metals", "MOZ", 0.3);
            Found(rules, "metals", "VEN", 0.3);
            Found(rules, "metals", "MMR", 0.3);
            Found(rules, "metals", "PRK", 0.3);
            Found(rules, "metals", "JAM", 0.2);
            Found(rules, "metals", "GRC", 0.2);
            Found(rules, "metals", "SRB", 0.2);

            // Rare earths, lithium and cobalt.
            Found(rules, "rare", "CHN", 58, "Inner Mongolia", "Jiangxi", "Sichuan", "Guangdong", "Fujian");
            Found(rules, "rare", "USA", 10, "California", "Nevada", "Wyoming");
            Found(rules, "rare", "AUS", 8, "Western Australia", "Northern Territory");
            Found(rules, "rare", "MMR", 3);
            Found(rules, "rare", "COD", 2, "Katanga");
            Found(rules, "rare", "CHL", 3, "Antofagasta", "Atacama");
            Found(rules, "rare", "IND", 1.5, "Kerala", "Odisha", "Tamil Nadu", "Andhra Pradesh");
            Found(rules, "rare", "RUS", 1.5, "Murmansk", "Sakha Republic");
            Found(rules, "rare", "VNM", 1.5);
            Found(rules, "rare", "BRA", 1.2, "Goiás", "Minas Gerais", "Bahia");
            Found(rules, "rare", "ARG", 1, "Jujuy", "Salta", "Catamarca");
            Found(rules, "rare", "THA", 1);
            Found(rules, "rare", "MDG", 0.4);
            Found(rules, "rare", "CAN", 0.5, "Quebec", "Northwest Territories", "Saskatchewan");
            Found(rules, "rare", "ZAF", 0.5);
            Found(rules, "rare", "MYS", 0.5);
            Found(rules, "rare", "IDN", 0.5);
            Found(rules, "rare", "KAZ", 0.3);
            Found(rules, "rare", "ZWE", 0.3);
            Found(rules, "rare", "BOL", 0.2);
            Found(rules, "rare", "TZA", 0.2);
        }

        static void Found(RuleSet rules, string resource, string country, double share, params string[] provinces)
        {
            rules.deposits.Add(new Deposit { resource = resource, country = country, share = share, provinces = provinces ?? Array.Empty<string>() });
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

        /// <summary>
        /// Gives rules that have no resources at all the game's own, with where they are found and the
        /// building that raises what a province yields. For rules saved before there were resources;
        /// rules that already have some are left exactly as they are.
        /// </summary>
        /// <returns>Whether anything was added.</returns>
        public static bool AddMissingResources(RuleSet rules)
        {
            if (rules == null || (rules.resources != null && rules.resources.Count > 0)) return false;

            if (rules.resources == null) rules.resources = new System.Collections.Generic.List<ResourceType>();
            if (rules.deposits == null) rules.deposits = new System.Collections.Generic.List<Deposit>();
            rules.deposits.Clear();
            AddResources(rules);

            bool hasWorks = false;
            foreach (BuildingType building in rules.buildings)
            {
                if (building == null) continue;

                foreach (BuildingEffect effect in building.effects ?? Array.Empty<BuildingEffect>())
                {
                    if (effect.kind == EffectKind.Extraction) hasWorks = true;
                }
            }

            if (!hasWorks && rules.IndexOfBuilding(ExtractionId) < 0) rules.buildings.Insert(PlaceOfWorks(rules), ExtractionWorks());
            return true;
        }

        /// <summary>
        /// Where the works go in a list of buildings that lacks them: where the game's own rules
        /// have them, after the same building, or failing that after the last civil one.
        /// </summary>
        static int PlaceOfWorks(RuleSet rules)
        {
            RuleSet own = Create();
            int ownPlace = own.IndexOfBuilding(ExtractionId);
            if (ownPlace > 0)
            {
                int before = rules.IndexOfBuilding(own.buildings[ownPlace - 1].id);
                if (before >= 0) return before + 1;
            }

            for (int i = 0; i < rules.buildings.Count; i++)
            {
                if (rules.buildings[i] != null && rules.buildings[i].branch == Branch.Military) return i;
            }

            return rules.buildings.Count;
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
