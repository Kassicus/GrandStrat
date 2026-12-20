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

        public long population;
        public int populationYear;
        public double gdpMillionsUsd;
        public int gdpYear;
        public string economy;
        public string incomeGroup;

        [Tooltip("Land area in square kilometres, measured from the map shapes.")]
        public double areaKm2;

        [Tooltip("Where to place the country's name, as (longitude, latitude) in degrees.")]
        public Vector2 labelLonLat;

        [Tooltip("Index into the map style's palette. Neighbouring countries have different values.")]
        public int mapColor;

        [Tooltip("Ids of countries that share a land border with this one.")]
        public List<string> neighbors = new List<string>();

        public double GdpPerCapitaUsd => population > 0 ? gdpMillionsUsd * 1e6 / population : 0;
        public double PopulationDensity => areaKm2 > 0 ? population / areaKm2 : 0;
    }

    /// <summary>
    /// The baked world map: country facts plus a reference to the binary shape data.
    /// Regenerate it from the source data with GrandStrat &gt; World Map &gt; Rebuild Map Data.
    /// </summary>
    public sealed class WorldMapData : ScriptableObject
    {
        [Tooltip("Where the data came from.")]
        public string source;

        [Tooltip("Baked country shapes. Countries are stored in the same order as the list below.")]
        public TextAsset geometry;

        public List<CountryDefinition> countries = new List<CountryDefinition>();

        Dictionary<string, int> indexById;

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

        public MapGeometry LoadGeometry()
        {
            if (geometry == null) throw new InvalidOperationException($"{name} has no baked geometry. Rebuild the map data.");
            return MapGeometry.FromBytes(geometry.bytes);
        }

        void OnValidate()
        {
            indexById = null;
        }
    }
}
