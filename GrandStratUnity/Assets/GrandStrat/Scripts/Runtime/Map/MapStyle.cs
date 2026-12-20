using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>How the map looks: colours, line widths and the shaders that draw it.</summary>
    [CreateAssetMenu(menuName = "GrandStrat/Map Style", fileName = "MapStyle")]
    public sealed class MapStyle : ScriptableObject
    {
        [Header("Shaders")]
        public Shader fillShader;
        public Shader lineShader;
        public Shader pointShader;

        [Header("Land")]
        [Tooltip("Country fill colours. A country uses the entry given by its map colour index, so neighbours differ.")]
        public Color[] palette =
        {
            new Color32(0xC8, 0xA4, 0x6A, 0xFF), // sand
            new Color32(0x86, 0xB2, 0x82, 0xFF), // sage
            new Color32(0xD0, 0x86, 0x6B, 0xFF), // terracotta
            new Color32(0x78, 0xA2, 0xC4, 0xFF), // steel blue
            new Color32(0xAE, 0x92, 0xC2, 0xFF), // lavender
            new Color32(0xD9, 0xBC, 0x62, 0xFF), // wheat
            new Color32(0x68, 0xAD, 0xA2, 0xFF), // teal
            new Color32(0xCB, 0x7E, 0x96, 0xFF), // rose
            new Color32(0xA2, 0xAE, 0x68, 0xFF), // olive
        };

        [Tooltip("How much each country's colour drifts from its palette entry, so countries sharing an entry aren't identical.")]
        [Range(0f, 0.25f)]
        public float colorVariation = 0.08f;

        [Tooltip("Fill for Antarctica.")]
        public Color ice = new Color32(0xE4, 0xEA, 0xEE, 0xFF);

        [Header("Water")]
        public Color ocean = new Color32(0x1D, 0x2F, 0x45, 0xFF);

        [Header("Lines (widths in pixels at 1080p)")]
        [Tooltip("Borders between countries.")]
        public Color borderColor = new Color(0.07f, 0.09f, 0.12f, 0.78f);
        [Min(0f)] public float borderWidth = 1.5f;
        [Tooltip("Borders between two provinces of the same country.")]
        public Color provinceBorderColor = new Color(0.07f, 0.09f, 0.12f, 0.34f);
        [Min(0f)] public float provinceBorderWidth = 0.9f;
        public Color coastColor = new Color(0.05f, 0.08f, 0.12f, 0.85f);
        [Min(0f)] public float coastWidth = 1.1f;

        [Header("Provinces")]
        [Tooltip("Provinces show, and can be clicked, once the view is this many map units tall or less. The whole world is about 200.")]
        [Min(1f)] public float provinceViewHeight = 62f;
        [Tooltip("How gradually province borders fade in on the way down to that zoom, as a fraction of it.")]
        [Range(0.01f, 1f)] public float provinceFade = 0.3f;

        [Header("Cities (sizes in pixels at 1080p)")]
        public Color cityColor = new Color32(0xF2, 0xEE, 0xE2, 0xFF);
        public Color capitalColor = new Color32(0xFF, 0xD5, 0x6B, 0xFF);
        public Color cityOutlineColor = new Color32(0x12, 0x18, 0x22, 0xFF);
        [Min(0f)] public float cityOutlineWidth = 1.4f;
        [Tooltip("Dot diameter for each city tier, most prominent first.")]
        public float[] citySizes = { 8.5f, 7.5f, 6.5f, 5.5f };
        [Tooltip("How much bigger a national capital's dot is.")]
        [Min(0f)] public float capitalSizeBonus = 2.5f;
        [Tooltip("Each city tier shows once the view is this many map units tall or less, most prominent tier first.")]
        public float[] cityTierViewHeights = { 400f, 105f, 46f, 20f };

        [Header("Interaction")]
        public Color hoverTint = new Color(1f, 1f, 1f, 0.16f);
        public Color selectedTint = new Color(1f, 1f, 1f, 0.24f);
        public Color selectionOutlineColor = new Color32(0xFF, 0xF4, 0xC2, 0xFF);
        [Min(0f)] public float selectionOutlineWidth = 2.6f;

        /// <summary>How visible province borders are at a zoom level, from 0 (hidden) to 1.</summary>
        public float ProvinceVisibility(float viewHeight)
        {
            return Mathf.Clamp01(Mathf.InverseLerp(provinceViewHeight * (1f + provinceFade), provinceViewHeight, viewHeight));
        }

        /// <summary>Whether the view is close enough that the pointer picks provinces rather than whole countries.</summary>
        public bool ShowsProvinces(float viewHeight)
        {
            return viewHeight <= provinceViewHeight;
        }

        /// <summary>How visible a tier of cities is at a zoom level, from 0 (hidden) to 1.</summary>
        /// <param name="tier">1 for the most prominent cities, up to <see cref="WorldMapData.CityTiers"/>.</param>
        public float CityTierVisibility(int tier, float viewHeight)
        {
            float appearsAt = CityTierViewHeight(tier);
            return Mathf.Clamp01(Mathf.InverseLerp(appearsAt * 1.12f, appearsAt, viewHeight));
        }

        /// <summary>Whether a tier of cities can be seen, and so pointed at, at a zoom level.</summary>
        public bool ShowsCityTier(int tier, float viewHeight)
        {
            return viewHeight <= CityTierViewHeight(tier);
        }

        /// <summary>Dot diameter for a city, in pixels at 1080p.</summary>
        public float CitySize(CityDefinition city)
        {
            float size = citySizes != null && citySizes.Length > 0
                ? citySizes[Mathf.Clamp(city.tier - 1, 0, citySizes.Length - 1)]
                : 6f;
            return city.IsNationalCapital ? size + capitalSizeBonus : size;
        }

        float CityTierViewHeight(int tier)
        {
            if (cityTierViewHeights == null || cityTierViewHeights.Length == 0) return float.MaxValue;
            return cityTierViewHeights[Mathf.Clamp(tier - 1, 0, cityTierViewHeights.Length - 1)];
        }

        /// <summary>The fill colour for a country, in sRGB.</summary>
        public Color CountryColor(CountryDefinition country)
        {
            if (country.id == "ATA") return ice;
            if (palette == null || palette.Length == 0) return Color.gray;

            int index = ((country.mapColor - 1) % palette.Length + palette.Length) % palette.Length;
            Color color = palette[index];
            if (colorVariation <= 0f) return color;

            // A stable hash of the id, so a country keeps its shade between sessions.
            uint hash = 2166136261;
            foreach (char c in country.id)
            {
                hash ^= c;
                hash *= 16777619;
            }

            float a = ((hash & 0xFFFF) / 65535f) * 2f - 1f;
            float b = (((hash >> 16) & 0xFFFF) / 65535f) * 2f - 1f;

            Color.RGBToHSV(color, out float h, out float s, out float v);
            v = Mathf.Clamp01(v * (1f + colorVariation * a));
            s = Mathf.Clamp01(s * (1f + colorVariation * 1.5f * b));
            h = Mathf.Repeat(h + 0.012f * a * b, 1f);
            Color result = Color.HSVToRGB(h, s, v);
            result.a = color.a;
            return result;
        }
    }
}
