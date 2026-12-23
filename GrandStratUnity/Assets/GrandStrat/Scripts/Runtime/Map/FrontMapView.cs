using System.Collections.Generic;
using GrandStrat.Simulation;
using UnityEngine;

namespace GrandStrat.Map
{
    /// <summary>
    /// Draws the war on the map: the borders being fought over, the provinces under attack, the
    /// player's front lines and the lines they have been told to advance to, and a line while the
    /// player is drawing it. While nobody is playing it shows every war there is.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FrontMapView : MonoBehaviour
    {
        // Where each layer goes among the map's own. Fills sit under the borders, lines over them.
        const int ContestedOrder = WorldMapView.SelectedOrder + 2;
        const int FrontFillOrder = WorldMapView.SelectedOrder + 3;
        const int FocusFillOrder = WorldMapView.SelectedOrder + 4;
        const int ObjectiveFillOrder = WorldMapView.SelectedOrder + 5;
        const int PreviewFillOrder = WorldMapView.SelectedOrder + 6;
        // These lie over the outline of what is selected, which runs along the same borders when
        // it is the player's own country. A front line mostly runs along a border at war, and the
        // border is drawn over it: the edge being fought across shows as that, the rest as the line.
        const int ObjectiveLineOrder = WorldMapView.SelectionOutlineOrder + 2;
        const int FrontLineOrder = WorldMapView.SelectionOutlineOrder + 4;
        const int WarBorderOrder = WorldMapView.SelectionOutlineOrder + 6;
        const int PreviewLineOrder = WorldMapView.SelectionOutlineOrder + 8;

        [SerializeField] WorldMapView map;
        [Tooltip("The game whose wars and fronts are drawn.")]
        [SerializeField] GameSession session;

        [Header("Wars")]
        [Tooltip("The border between two countries at war.")]
        public Color warBorderColor = new Color32(0xE2, 0x4B, 0x3A, 0xFF);
        [Min(0f)] public float warBorderWidth = 4.4f;
        [Tooltip("Laid over a province that is being fought for.")]
        public Color contestedTint = new Color(0.89f, 0.22f, 0.16f, 0.34f);

        [Header("Front lines")]
        [Tooltip("Laid over the provinces of the player's front lines.")]
        public Color frontTint = new Color(1f, 0.93f, 0.62f, 0.26f);
        [Tooltip("Laid over the front line that has been picked out, on top of the tint they all have.")]
        public Color focusTint = new Color(1f, 0.96f, 0.76f, 0.3f);
        public Color frontLineColor = new Color32(0xFF, 0xF0, 0xB4, 0xFF);
        [Min(0f)] public float frontLineWidth = 2.6f;

        [Header("Lines to advance to")]
        public Color objectiveTint = new Color(0.52f, 0.8f, 1f, 0.24f);
        public Color objectiveLineColor = new Color32(0x9C, 0xD8, 0xFF, 0xFF);
        [Min(0f)] public float objectiveLineWidth = 2.2f;

        [Header("A line being drawn")]
        public Color previewTint = new Color(1f, 1f, 1f, 0.36f);
        public Color previewLineColor = Color.white;
        [Min(0f)] public float previewLineWidth = 2.8f;

        MapOverlay warBorders, contested, frontFill, focusFill, frontLine, objectiveFill, objectiveLine, previewFill, previewLine;

        readonly List<int> provinces = new List<int>();
        readonly List<int> preview = new List<int>();
        bool previewIsObjective, previewDirty;
        bool[] marked = System.Array.Empty<bool>();

        // How things stood when each layer was last drawn.
        WorldEconomy shownEconomy;
        int shownTerritory = -1, shownDiplomacy = -1, shownFronts = -1, shownPlayer = -2, shownDay = -1;
        Front shownFocus;
        Front focus;

        /// <summary>The front line to pick out from the others, or null: the one the player is pointing at in a list, say.</summary>
        public Front Focus
        {
            get => focus;
            set => focus = value;
        }

        public void Configure(WorldMapView mapView, GameSession gameSession)
        {
            map = mapView;
            session = gameSession;
        }

        /// <summary>Shows a line of provinces as the player draws it.</summary>
        /// <param name="objective">Whether it is a line to advance to, rather than a front line.</param>
        public void ShowPreview(IReadOnlyList<int> line, bool objective)
        {
            preview.Clear();
            if (line != null) preview.AddRange(line);
            previewIsObjective = objective;
            previewDirty = true;
        }

        public void ClearPreview()
        {
            if (preview.Count == 0) return;

            preview.Clear();
            previewDirty = true;
        }

        void OnDisable()
        {
            Hide();
        }

        void LateUpdate()
        {
            if (map == null || !map.IsBuilt) return;

            WorldEconomy economy = session != null ? session.Economy : null;
            if (economy == null || economy.Territory != map.Territory)
            {
                Hide();
                return;
            }

            if (!EnsureLayers()) return;

            int player = session.PlayerCountry;
            int territory = economy.Territory.Version, diplomacy = economy.Diplomacy.Version, fronts = economy.Fronts.Version;
            bool world = economy != shownEconomy || territory != shownTerritory || diplomacy != shownDiplomacy || player != shownPlayer;

            if (world) DrawWarBorders(economy, player);
            if (world || economy.DaysPassed != shownDay) DrawContested(economy, player);
            if (world || fronts != shownFronts || focus != shownFocus) DrawFronts(economy, player);
            if (previewDirty) DrawPreview();

            shownEconomy = economy;
            shownTerritory = territory;
            shownDiplomacy = diplomacy;
            shownFronts = fronts;
            shownPlayer = player;
            shownDay = economy.DaysPassed;
            shownFocus = focus;
        }

        /// <summary>Makes the layers, the first time and again whenever the map has been rebuilt under them.</summary>
        bool EnsureLayers()
        {
            if (warBorders != null && warBorders.IsAlive) return true;

            contested = map.AddFillOverlay("Contested", contestedTint, ContestedOrder);
            frontFill = map.AddFillOverlay("Front Lines", frontTint, FrontFillOrder);
            focusFill = map.AddFillOverlay("Front Line Focus", focusTint, FocusFillOrder);
            objectiveFill = map.AddFillOverlay("Objectives", objectiveTint, ObjectiveFillOrder);
            previewFill = map.AddFillOverlay("Line Preview", previewTint, PreviewFillOrder);
            warBorders = map.AddLineOverlay("War Borders", warBorderColor, warBorderWidth, WarBorderOrder);
            objectiveLine = map.AddLineOverlay("Objective Outline", objectiveLineColor, objectiveLineWidth, ObjectiveLineOrder);
            frontLine = map.AddLineOverlay("Front Line Outline", frontLineColor, frontLineWidth, FrontLineOrder);
            previewLine = map.AddLineOverlay("Line Preview Outline", previewLineColor, previewLineWidth, PreviewLineOrder);

            // Everything has to be drawn again on the new layers.
            shownEconomy = null;
            previewDirty = true;
            if (marked.Length != map.Territory.ProvinceCount) marked = new bool[map.Territory.ProvinceCount];
            return warBorders != null;
        }

        void Hide()
        {
            foreach (MapOverlay layer in new[] { warBorders, contested, frontFill, focusFill, frontLine, objectiveFill, objectiveLine, previewFill, previewLine })
            {
                if (layer != null && layer.IsAlive) layer.Visible = false;
            }

            shownEconomy = null;
            previewDirty = preview.Count > 0;
        }

        /// <summary>Whether a war between two countries is one to show: any of the player's, or any at all while nobody is playing.</summary>
        static bool Shows(Diplomacy diplomacy, int player, int a, int b)
        {
            return a != b && (player < 0 || a == player || b == player) && diplomacy.AtWar(a, b);
        }

        void DrawWarBorders(WorldEconomy economy, int player)
        {
            Diplomacy diplomacy = economy.Diplomacy;
            if (!diplomacy.AnyWar || (player >= 0 && !diplomacy.AtWar(player)))
            {
                warBorders.Visible = false;
                return;
            }

            Territory territory = economy.Territory;
            map.BorderOverlay(warBorders, (left, right) => Shows(diplomacy, player, territory.OwnerOf(left), territory.OwnerOf(right)));
        }

        void DrawContested(WorldEconomy economy, int player)
        {
            Fronts fronts = economy.Fronts;
            Territory territory = economy.Territory;
            Diplomacy diplomacy = economy.Diplomacy;

            provinces.Clear();
            foreach (int province in fronts.Contested)
            {
                if (fronts.ProgressOf(province) <= 0) continue;

                int holder = territory.OwnerOf(province);
                if (player < 0 || holder == player || diplomacy.AtWar(player, holder)) provinces.Add(province);
            }

            map.FillOverlay(contested, provinces);
        }

        void DrawFronts(WorldEconomy economy, int player)
        {
            Fronts fronts = economy.Fronts;

            // The lines themselves, as one band: a province two fronts share is drawn once.
            provinces.Clear();
            foreach (Front front in fronts.All)
            {
                if (front.Country == player && !front.IsDissolved) Collect(front.Line);
            }

            map.FillOverlay(frontFill, provinces);
            map.OutlineOverlay(frontLine, provinces);
            Unmark();

            // Where the ones that are advancing to a line have been told to go.
            provinces.Clear();
            foreach (Front front in fronts.All)
            {
                if (front.Country == player && !front.IsDissolved && front.Order == FrontOrder.AdvanceToLine) Collect(front.Objective);
            }

            map.FillOverlay(objectiveFill, provinces);
            map.OutlineOverlay(objectiveLine, provinces);
            Unmark();

            provinces.Clear();
            if (focus != null && !focus.IsDissolved && focus.Country == player) Collect(focus.Line);
            map.FillOverlay(focusFill, provinces);
            Unmark();
        }

        void DrawPreview()
        {
            previewDirty = false;
            if (previewFill == null || !previewFill.IsAlive) return;

            provinces.Clear();
            Collect(preview);
            previewFill.Color = previewIsObjective ? Brighter(objectiveTint) : previewTint;
            previewLine.Color = previewIsObjective ? objectiveLineColor : previewLineColor;
            map.FillOverlay(previewFill, provinces);
            map.OutlineOverlay(previewLine, provinces);
            Unmark();
        }

        static Color Brighter(Color tint)
        {
            tint.a = Mathf.Min(1f, tint.a * 1.6f);
            return tint;
        }

        /// <summary>Adds provinces to the list being put together, each of them once.</summary>
        void Collect(IReadOnlyList<int> line)
        {
            for (int i = 0; i < line.Count; i++)
            {
                int province = line[i];
                if (province < 0 || province >= marked.Length || marked[province]) continue;

                marked[province] = true;
                provinces.Add(province);
            }
        }

        void Unmark()
        {
            foreach (int province in provinces) marked[province] = false;
        }
    }
}
