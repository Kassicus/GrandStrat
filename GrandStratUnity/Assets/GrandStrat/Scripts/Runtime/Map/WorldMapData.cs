using System;
using System.Collections.Generic;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>Static facts about one country or territory. Baked from Natural Earth by the importer.</summary>
    [Serializable]
    public sealed class CountryDefinition
    {
        [Tooltip("Stable identifier (Natural Earth ADM0_A3). Use this to refer to a country in data and saves.")]
        public string id;
        public string iso2;
        public string iso3;

        public string name;
        public string longName;
        public string formalName;

        [Tooltip("The sovereign state this territory belongs to. Its own name for independent countries.")]
        public string sovereign;
        [Tooltip("True when the territory is administered by a different sovereign state.")]
        public bool isDependency;
        [Tooltip("Natural Earth type: Sovereign country, Country, Dependency, Disputed, Indeterminate.")]
        public string type;

        public string continent;
        public string region;
        public string subregion;

        public string capital;
        public bool hasCapitalLocation;
        [Tooltip("Capital position as (longitude, latitude) in degrees.")]
        public Vector2 capitalLonLat;
        [Tooltip("Index of the capital in the city list, or -1 when it isn't on the map.")]
        public int capitalCity = -1;

        public long population;
        public int populationYear;
        public double gdpMillionsUsd;
        public int gdpYear;
        public string economy;
        public string incomeGroup;

        [Tooltip("Land area in square kilometres at the start, measured from the map shapes.")]
        public double areaKm2;

        [Tooltip("Where to place the country's name, as (longitude, latitude) in degrees.")]
        public Vector2 labelLonLat;

        [Tooltip("Index into the map style's palette. Neighbouring countries have different values.")]
        public int mapColor;

        public double GdpPerCapitaUsd => population > 0 ? gdpMillionsUsd * 1e6 / population : 0;
        public double PopulationDensity => areaKm2 > 0 ? population / areaKm2 : 0;
    }

    /// <summary>
    /// Static facts about one province: the smallest piece of land that can change hands.
    /// Who holds it during play is tracked by <see cref="Territory"/>, not here.
    /// </summary>
    [Serializable]
    public sealed class ProvinceDefinition
    {
        [Tooltip("Stable identifier (Natural Earth adm1_code of the province's largest part). Use this in data and saves.")]
        public string id;
        public string name;
        [Tooltip("What the province is called locally: State, Region, Oblast... Empty when unknown.")]
        public string type;

        [Tooltip("Index of the country that holds the province at the start.")]
        public int country;

        [Tooltip("Land area in square kilometres.")]
        public double areaKm2;

        [Tooltip("People living in the province. An estimate: the country's population shared out by where its towns are.")]
        public long population;

        [Tooltip("Yearly economic output in millions of US dollars. An estimate, shared out from the country's GDP.")]
        public double gdpMillionsUsd;

        [Tooltip("Where to place the province's name, as (longitude, latitude) in degrees.")]
        public Vector2 labelLonLat;

        [Tooltip("True when the province touches the sea.")]
        public bool coastal;

        [Tooltip("Indices of the provinces that share a border with this one.")]
        public int[] neighbors = Array.Empty<int>();

        [Tooltip("Indices of the cities in this province, the main one first.")]
        public int[] cities = Array.Empty<int>();

        /// <summary>The province's main city, or -1 when it has none on the map.</summary>
        public int MainCity => cities.Length > 0 ? cities[0] : -1;
    }

    /// <summary>A city on the map. It belongs to whoever holds its province.</summary>
    [Serializable]
    public sealed class CityDefinition
    {
        public string name;

        [Tooltip("Index of the province the city is in.")]
        public int province;

        [Tooltip("Position as (longitude, latitude) in degrees.")]
        public Vector2 lonLat;

        [Tooltip("People in the urban area. Zero when unknown.")]
        public long population;

        [Tooltip("How prominent the city is: 1 for the world's great cities, up to 4 for the smallest shown. Lower tiers appear from further out.")]
        public int tier = 4;

        [Tooltip("Index of the country this city is the capital of at the start, or -1.")]
        public int capitalOf = -1;

        [Tooltip("True when the city is the seat of a state, region or other first-level unit.")]
        public bool adminCapital;

        public bool IsNationalCapital => capitalOf >= 0;
    }

    /// <summary>
    /// The baked world map: countries, provinces and cities, plus a reference to the binary shape data.
    /// Regenerate it from the source data with GrandStrat &gt; World Map &gt; Rebuild Map Data.
    /// </summary>
    public sealed class WorldMapData : ScriptableObject
    {
        public const int CityTiers = 4;

        [Tooltip("Where the data came from.")]
        public string source;

        [Tooltip("Baked province shapes. Provinces are stored in the same order as the list below.")]
        public TextAsset geometry;

        public List<CountryDefinition> countries = new List<CountryDefinition>();
        public List<ProvinceDefinition> provinces = new List<ProvinceDefinition>();
        public List<CityDefinition> cities = new List<CityDefinition>();

        Dictionary<string, int> indexById;
        Dictionary<string, int> provinceIndexById;

        public int Count => countries.Count;

        public CountryDefinition this[int index] => countries[index];

        /// <summary>Index of the country with the given id, or -1.</summary>
        public int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;

            if (indexById == null || indexById.Count != countries.Count)
            {
                indexById = new Dictionary<string, int>(countries.Count, StringComparer.Ordinal);
                for (int i = 0; i < countries.Count; i++) indexById[countries[i].id] = i;
            }

            return indexById.TryGetValue(id, out int index) ? index : -1;
        }

        public CountryDefinition Find(string id)
        {
            int index = IndexOf(id);
            return index >= 0 ? countries[index] : null;
        }

        /// <summary>Index of the province with the given id, or -1.</summary>
        public int IndexOfProvince(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;

            if (provinceIndexById == null || provinceIndexById.Count != provinces.Count)
            {
                provinceIndexById = new Dictionary<string, int>(provinces.Count, StringComparer.Ordinal);
                for (int i = 0; i < provinces.Count; i++) provinceIndexById[provinces[i].id] = i;
            }

            return provinceIndexById.TryGetValue(id, out int index) ? index : -1;
        }

        public ProvinceDefinition FindProvince(string id)
        {
            int index = IndexOfProvince(id);
            return index >= 0 ? provinces[index] : null;
        }

        public MapGeometry LoadGeometry()
        {
            if (geometry == null) throw new InvalidOperationException($"{name} has no baked geometry. Rebuild the map data.");
            return MapGeometry.FromBytes(geometry.bytes);
        }

        /// <summary>A fresh record of who holds what, with every province in its starting owner's hands.</summary>
        public Territory CreateTerritory(MapGeometry shapes)
        {
            var owners = new int[provinces.Count];
            var areas = new double[provinces.Count];
            for (int i = 0; i < provinces.Count; i++)
            {
                owners[i] = provinces[i].country;
                areas[i] = provinces[i].areaKm2;
            }

            return new Territory(shapes, countries.Count, owners, areas);
        }

        void OnValidate()
        {
            indexById = null;
            provinceIndexById = null;
        }
    }
}
