using System;
using System.Collections.Generic;

namespace GrandStrat.Simulation
{
    /// <summary>Everything that can be researched, built, raised and traded.</summary>
    [Serializable]
    public sealed class RuleSet
    {
        public List<Technology> technologies = new List<Technology>();
        public List<BuildingType> buildings = new List<BuildingType>();
        public List<UnitType> units = new List<UnitType>();
        public List<ResourceType> resources = new List<ResourceType>();
        public List<Deposit> deposits = new List<Deposit>();

        /// <summary>The place in the list of the technology with this id, or -1.</summary>
        public int IndexOfTechnology(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;

            for (int i = 0; i < technologies.Count; i++)
            {
                if (technologies[i] != null && technologies[i].id == id) return i;
            }

            return -1;
        }

        /// <summary>The place in the list of the building with this id, or -1.</summary>
        public int IndexOfBuilding(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;

            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i] != null && buildings[i].id == id) return i;
            }

            return -1;
        }

        /// <summary>The place in the list of the unit with this id, or -1.</summary>
        public int IndexOfUnit(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;

            for (int i = 0; i < units.Count; i++)
            {
                if (units[i] != null && units[i].id == id) return i;
            }

            return -1;
        }

        /// <summary>The place in the list of the resource with this id, or -1.</summary>
        public int IndexOfResource(string id)
        {
            if (string.IsNullOrEmpty(id) || resources == null) return -1;

            for (int i = 0; i < resources.Count; i++)
            {
                if (resources[i] != null && resources[i].id == id) return i;
            }

            return -1;
        }

        /// <summary>Everything wrong with the rules, in plain words. Empty when they can be played.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>();

            for (int i = 0; i < technologies.Count; i++)
            {
                Technology technology = technologies[i];
                if (technology == null || string.IsNullOrEmpty(technology.id))
                {
                    problems.Add($"Technology {i + 1} in the list has no id.");
                    continue;
                }

                string id = technology.id;
                if (!seen.Add(id)) problems.Add($"More than one technology has the id '{id}'.");
                if (!(technology.cost > 0)) problems.Add($"The technology '{id}' costs nothing to research.");
                if (technology.tier < 1) problems.Add($"The technology '{id}' has no tier.");

                foreach (string required in technology.requires ?? Array.Empty<string>())
                {
                    int index = IndexOfTechnology(required);
                    if (index < 0)
                    {
                        problems.Add($"The technology '{id}' builds on '{required}', which doesn't exist.");
                    }
                    else if (technologies[index].tier >= technology.tier)
                    {
                        problems.Add($"The technology '{id}' builds on '{required}', which is not of a lower tier.");
                    }
                }
            }

            seen.Clear();
            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingType building = buildings[i];
                if (building == null || string.IsNullOrEmpty(building.id))
                {
                    problems.Add($"Building {i + 1} in the list has no id.");
                    continue;
                }

                string id = building.id;
                if (!seen.Add(id)) problems.Add($"More than one building has the id '{id}'.");

                if (!string.IsNullOrEmpty(building.technology) && IndexOfTechnology(building.technology) < 0)
                {
                    problems.Add($"The building '{id}' needs the technology '{building.technology}', which doesn't exist.");
                }

                if (!(building.cost >= 0) || !(building.costShare >= 0) || !(building.cost + building.costShare > 0))
                {
                    problems.Add($"The building '{id}' costs nothing.");
                }

                if (building.months < 1) problems.Add($"The building '{id}' takes no time to build.");
                if (building.maxLevel < 1) problems.Add($"The building '{id}' can't be built even once.");
                if (building.effects == null || building.effects.Length == 0) problems.Add($"The building '{id}' does nothing.");
            }

            seen.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                UnitType unit = units[i];
                if (unit == null || string.IsNullOrEmpty(unit.id))
                {
                    problems.Add($"Unit {i + 1} in the list has no id.");
                    continue;
                }

                string id = unit.id;
                if (!seen.Add(id)) problems.Add($"More than one unit has the id '{id}'.");

                if (!string.IsNullOrEmpty(unit.technology) && IndexOfTechnology(unit.technology) < 0)
                {
                    problems.Add($"The unit '{id}' needs the technology '{unit.technology}', which doesn't exist.");
                }

                if (unit.men < 0 || !(unit.cost >= 0) || !(unit.upkeep >= 0)) problems.Add($"The unit '{id}' has a cost below nothing.");
                else if (unit.men == 0 && !(unit.cost + unit.upkeep > 0)) problems.Add($"The unit '{id}' costs nothing.");

                if (unit.months < 1) problems.Add($"The unit '{id}' takes no time to train.");
                if (!(unit.power > 0)) problems.Add($"The unit '{id}' can't fight.");
            }

            seen.Clear();
            for (int i = 0; resources != null && i < resources.Count; i++)
            {
                ResourceType resource = resources[i];
                if (resource == null || string.IsNullOrEmpty(resource.id))
                {
                    problems.Add($"Resource {i + 1} in the list has no id.");
                    continue;
                }

                string id = resource.id;
                if (!seen.Add(id)) problems.Add($"More than one resource has the id '{id}'.");
                if (!(resource.price > 0)) problems.Add($"The resource '{id}' has no price.");

                if (!(resource.perMillionPeople >= 0) || !(resource.perBillionOutput >= 0) || !(resource.perUpkeepMillion >= 0))
                {
                    problems.Add($"The resource '{id}' has a need below nothing.");
                }
                else if (!(resource.perMillionPeople + resource.perBillionOutput + resource.perUpkeepMillion > 0))
                {
                    problems.Add($"Nobody needs the resource '{id}'.");
                }

                if (!(resource.penalty >= 0 && resource.penalty <= 1)) problems.Add($"The resource '{id}' has a penalty that is not between 0 and 1.");
                if (!(resource.spread >= 0 && resource.spread <= 1)) problems.Add($"The resource '{id}' has a spread that is not between 0 and 1.");
                if (!(resource.abundance > 0)) problems.Add($"The world makes none of the resource '{id}'.");
            }

            for (int i = 0; deposits != null && i < deposits.Count; i++)
            {
                Deposit deposit = deposits[i];
                if (deposit == null || string.IsNullOrEmpty(deposit.resource) || string.IsNullOrEmpty(deposit.country))
                {
                    problems.Add($"Deposit {i + 1} in the list has no resource or no country.");
                    continue;
                }

                if (IndexOfResource(deposit.resource) < 0)
                {
                    problems.Add($"A deposit in '{deposit.country}' is of '{deposit.resource}', which doesn't exist.");
                }

                if (!(deposit.share > 0)) problems.Add($"The deposit of '{deposit.resource}' in '{deposit.country}' has nothing in it.");
            }

            return problems;
        }
    }
}
