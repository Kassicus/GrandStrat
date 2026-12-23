using System.Collections.Generic;
using GrandStrat.Simulation;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Draws one resource on the map: the provinces it comes from, tinted in its colour while the
    /// rest of the land is dimmed, and the routes by which one country buys and sells it, as curved
    /// lines between the countries' richest provinces. It shows nothing until it is given a
    /// resource, which the HUD does while trade is being looked at.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TradeMapView : MonoBehaviour
    {
        // The tints lie under the war's, the lines over everything, the towns included.
        const int DepositOrder = WorldMapView.SelectedOrder + 1;
        const int CasingOrder = WorldMapView.CityOrder + 1;
        const int SoldOrder = WorldMapView.CityOrder + 2;
        const int BoughtOrder = WorldMapView.CityOrder + 3;
        const int Segments = 24;

        [SerializeField] WorldMapView map;
        [Tooltip("The game whose resources and routes are drawn.")]
        [SerializeField] GameSession session;

        [Header("Where a resource comes from")]
        [Tooltip("A province is tinted when it yields at least this share of all the world makes of the resource.")]
        [Range(0f, 0.01f)] public float depositShare = 0.0004f;
        [Tooltip("And tinted strongly when it yields at least this share.")]
        [Range(0f, 0.05f)] public float richShare = 0.004f;
        [Range(0f, 1f)] public float depositAlpha = 0.5f;
        [Range(0f, 1f)] public float richAlpha = 0.9f;
        [Tooltip("Laid over land that yields none of it, or next to none, so that where it comes from stands out whatever colours the countries are.")]
        public Color restColor = new Color(0.04f, 0.07f, 0.12f, 0.6f);

        [Header("Routes")]
        [Tooltip("Routes the country buys by are drawn in the resource's colour.")]
        [Min(0f)] public float boughtWidth = 2.6f;
        [Tooltip("Routes it sells by are drawn paler: this far from the resource's colour towards white.")]
        [Range(0f, 1f)] public float soldPaleness = 0.6f;
        [Min(0f)] public float soldWidth = 2f;
        [Tooltip("Drawn under every route, a little wider, so that it stands out from the map.")]
        public Color casingColor = new Color(0.03f, 0.05f, 0.08f, 0.7f);
        [Min(0f)] public float casingExtraWidth = 2.2f;
        [Tooltip("How far a route bows off the straight line, as a share of its length.")]
        [Range(0f, 0.5f)] public float bend = 0.14f;
        [Tooltip("Only this many routes are drawn, those that carry most.")]
        [Min(1)] public int mostRoutes = 60;

        MapOverlay deposits, richDeposits, rest, casing, soldLines, boughtLines;

        readonly List<int> some = new List<int>(), rich = new List<int>(), others = new List<int>();
        readonly List<int> drawnSome = new List<int>(), drawnRich = new List<int>();
        bool filled;    // the fill layers hold the meshes for drawnSome and drawnRich
        readonly List<TradeRoute> routes = new List<TradeRoute>();
        readonly List<List<Vector2>> all = new List<List<Vector2>>(), bought = new List<List<Vector2>>(), sold = new List<List<Vector2>>();
        readonly List<List<Vector2>> spareRuns = new List<List<Vector2>>();

        // How things stood when each layer was last drawn.
        WorldEconomy shownEconomy;
        int shownResource = -1, shownCountry = -2, shownTerritory = -1, shownBuilt = -1, shownTrade = -1;

        /// <summary>The resource to show, or -1 for none.</summary>
        public int Resource { get; set; } = -1;

        /// <summary>The country whose routes are drawn, or -1 for nobody's: then only where the resource comes from shows.</summary>
        public int Country { get; set; } = -1;

        public void Configure(WorldMapView mapView, GameSession gameSession)
        {
            map = mapView;
            session = gameSession;
        }

        void OnDisable()
        {
            Hide();
        }

        void LateUpdate()
        {
            if (map == null || !map.IsBuilt) return;

            WorldEconomy economy = session != null ? session.Economy : null;
            if (economy == null || economy.Territory != map.Territory || Resource < 0 || Resource >= economy.Trade.ResourceCount)
            {
                Hide();
                return;
            }

            if (!EnsureLayers()) return;

            int territory = economy.Territory.Version, built = economy.Infrastructure.Version, trade = economy.Trade.Version;
            bool land = economy != shownEconomy || Resource != shownResource || territory != shownTerritory || built != shownBuilt;

            if (land) DrawDeposits(economy);
            if (land || Country != shownCountry || trade != shownTrade) DrawRoutes(economy);

            shownEconomy = economy;
            shownResource = Resource;
            shownCountry = Country;
            shownTerritory = territory;
            shownBuilt = built;
            shownTrade = trade;
        }

        /// <summary>Makes the layers, the first time and again whenever the map has been rebuilt under them.</summary>
        bool EnsureLayers()
        {
            if (deposits != null && deposits.IsAlive) return true;

            deposits = map.AddFillOverlay("Resource Deposits", Color.clear, DepositOrder);
            richDeposits = map.AddFillOverlay("Rich Resource Deposits", Color.clear, DepositOrder);
            rest = map.AddFillOverlay("Land Without The Resource", restColor, DepositOrder);
            casing = map.AddLineOverlay("Trade Route Casing", casingColor, boughtWidth + casingExtraWidth, CasingOrder);
            soldLines = map.AddLineOverlay("Trade Routes Sold", Color.white, soldWidth, SoldOrder);
            boughtLines = map.AddLineOverlay("Trade Routes Bought", Color.white, boughtWidth, BoughtOrder);

            // Everything has to be drawn again on the new layers.
            shownEconomy = null;
            filled = false;
            return deposits != null && rest != null && boughtLines != null;
        }

        void Hide()
        {
            foreach (MapOverlay layer in new[] { deposits, richDeposits, rest, casing, soldLines, boughtLines })
            {
                if (layer != null && layer.IsAlive) layer.Visible = false;
            }

            shownEconomy = null;
        }

        void DrawDeposits(WorldEconomy economy)
        {
            Trade trade = economy.Trade;
            int count = economy.Territory.ProvinceCount;

            double world = 0;
            for (int p = 0; p < count; p++) world += trade.YieldOfProvince(p, Resource);

            some.Clear();
            rich.Clear();
            others.Clear();
            for (int p = 0; p < count; p++)
            {
                double share = world > 0 ? trade.YieldOfProvince(p, Resource) / world : 0;
                if (share > 0 && share >= richShare) rich.Add(p);
                else if (share > 0 && share >= depositShare) some.Add(p);
                else others.Add(p);
            }

            Color color = economy.Rules.resources[Resource].color;
            deposits.Color = new Color(color.r, color.g, color.b, depositAlpha);
            richDeposits.Color = new Color(color.r, color.g, color.b, richAlpha);
            rest.Color = restColor;

            // Borders move in a war far more often than a province gains or loses its place here,
            // so the meshes are kept for as long as the same provinces are in each.
            if (filled && Same(some, drawnSome) && Same(rich, drawnRich))
            {
                deposits.Visible = some.Count > 0;
                richDeposits.Visible = rich.Count > 0;
                rest.Visible = others.Count > 0;
                return;
            }

            map.FillOverlay(deposits, some);
            map.FillOverlay(richDeposits, rich);
            map.FillOverlay(rest, others);
            drawnSome.Clear();
            drawnSome.AddRange(some);
            drawnRich.Clear();
            drawnRich.AddRange(rich);
            filled = true;
        }

        static bool Same(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i] != b[i]) return false;
            }

            return true;
        }

        void DrawRoutes(WorldEconomy economy)
        {
            Trade trade = economy.Trade;

            // Those that carry most, so that a country with a hundred customers doesn't hide the map.
            routes.Clear();
            foreach (TradeRoute route in trade.Routes)
            {
                if (route.Resource != Resource || route.Amount <= 0) continue;
                if (route.Importer == Country || route.Exporter == Country) routes.Add(route);
            }

            routes.Sort((a, b) => b.Amount.CompareTo(a.Amount));
            if (routes.Count > mostRoutes) routes.RemoveRange(mostRoutes, routes.Count - mostRoutes);

            spareRuns.AddRange(all);
            all.Clear();
            bought.Clear();
            sold.Clear();
            foreach (TradeRoute route in routes)
            {
                int from = trade.HubOf(route.Exporter), to = trade.HubOf(route.Importer);
                if (from < 0 || to < 0) continue;

                List<Vector2> run = NewRun();
                RouteArc.Build(map.ProvincePoint(from), map.ProvincePoint(to), Segments, bend, run);
                if (run.Count < 2)
                {
                    spareRuns.Add(run);
                    continue;
                }

                all.Add(run);
                (route.Importer == Country ? bought : sold).Add(run);
            }

            Color color = economy.Rules.resources[Resource].color;
            color.a = 1f;
            boughtLines.Color = color;
            soldLines.Color = Color.Lerp(color, Color.white, soldPaleness);
            map.LinesOverlay(casing, all);
            map.LinesOverlay(soldLines, sold);
            map.LinesOverlay(boughtLines, bought);
        }

        List<Vector2> NewRun()
        {
            if (spareRuns.Count == 0) return new List<Vector2>(Segments + 1);

            List<Vector2> run = spareRuns[spareRuns.Count - 1];
            spareRuns.RemoveAt(spareRuns.Count - 1);
            return run;
        }
    }
}
