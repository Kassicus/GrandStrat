using System;
using System.Collections.Generic;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // The way in to everything: the menu down the left side, the windows it opens, the list of
    // countries to play, the lists of provinces to build or raise units in, the zoom buttons, and the
    // size the whole HUD is drawn at. Every window opens from a button; the keys are shortcuts to them.
    public sealed partial class MapHud
    {
        /// <summary>The windows share a place on the screen, so only one is open at a time.</summary>
        enum HudWindow { None, Countries, Research, Build, Trade, Military, War, Help }

        const string MenuOnClass = "rail__item--on";
        const string CallNoteClass = "rail__note--call";
        const string WarnMenuClass = "rail__note--warn";
        const string OnClass = "button--on";
        const string PrimaryClass = "button--primary";
        const string QuietClass = "button--quiet";
        const string RowOnClass = "list-row--on";
        const string ActiveNoteClass = "list-row__note--active";
        const string CompactClass = "hud--compact";
        const string WatchingSummary = "You are watching the world";

        const int WindowCount = 8;
        const int RegionCount = 6;
        const int SortCount = 3;
        const int SortByEconomy = 0;
        const int SortByPeople = 1;

        /// <summary>A canvas at least this many units across has room for a window's two lists side by side, the panel, and map between.</summary>
        const float WideCanvasWidth = 1760f;

        /// <summary>On a canvas narrower than this a window and the panel would leave no map showing, so the window is shown alone.</summary>
        const float RoomyCanvasWidth = 1400f;

        /// <summary>How far a press of a zoom button goes, in notches of the scroll wheel.</summary>
        const float ZoomStep = 1.5f;

        [Header("Size")]
        [Tooltip("Makes the whole HUD larger or smaller than the display calls for. It never grows past what fits on the screen.")]
        [SerializeField, Range(0.5f, 2f)] float hudSize = 1f;

        /// <summary>One country in the list of those that can be played.</summary>
        sealed class CountryRow
        {
            public int country;
            public VisualElement root;
            public Button play;
            public Label note, stamp;
            public long people;
            public double output;
        }

        /// <summary>One of the player's provinces, in a list to choose from.</summary>
        sealed class ProvinceRow
        {
            public int province;
            public Label note, work;
        }

        /// <summary>The player's provinces, listed in the build window or in the military window.</summary>
        sealed class ProvincePicker
        {
            public VisualElement list;
            public bool raising;                // for raising units, rather than building
            public readonly List<ProvinceRow> rows = new List<ProvinceRow>();
            public WorldEconomy economy;        // what the rows were made from...
            public int player = -1, territory = -1;
        }

        VisualElement hudRoot, menuRail, zoomBar, panelActions, countriesWindow, helpWindow, countriesList;
        VisualElement researchGate, researchContent, buildGate, buildContent, buildPicker, buildSite;
        VisualElement militaryGate, militaryContent, militaryPicker, militaryMain;
        Label countriesSummary, countriesStatus, countriesNone;
        Label countriesMenuNote, researchMenuNote, buildMenuNote, militaryMenuNote;
        Button stopPlayingButton, buildChangeButton, buildPickerBackButton, raiseChangeButton;
        readonly Button[] menuButtons = new Button[WindowCount];    // by window; there is none for None
        readonly Button[] regionButtons = new Button[RegionCount];
        readonly Button[] sortButtons = new Button[SortCount];
        Gauge researchMenuGauge;

        HudWindow openWindow;
        bool crowded;           // the screen has no room for a window and the panel at once
        bool welcomed;          // the list of countries has been put in front of the player once
        bool buildPicking;      // the player asked to choose another province to build in...
        bool militaryPicking;   // ...or one to raise units in

        CountryRow[] countryRows = Array.Empty<CountryRow>();
        readonly List<CountryRow> countryOrder = new List<CountryRow>();
        WorldMapData countryRowsData;   // the map the rows were made for
        int countryRegion, countrySort;
        int listedTerritory = -1;       // how the borders stood when the countries were last listed
        bool countriesStale = true;

        readonly ProvincePicker buildPick = new ProvincePicker();
        readonly ProvincePicker raisePick = new ProvincePicker { raising = true };

        PanelSettings assetSettings;    // the document's own settings, an asset that is left as it is...
        PanelSettings scaledSettings;   // ...and the copy of them the HUD is drawn with
        float appliedScale;

        int flyFrame = -1;      // the frame in which the HUD asked the camera to go somewhere, or -1
        bool flyToPoint;        // it asked for a point; otherwise for whatever is selected
        Vector2 flyPoint;
        float flyHeight;

        /// <summary>
        /// Makes the whole HUD larger or smaller than the display calls for: 1 is the size the display's
        /// own text is. The HUD never grows past what fits on the screen.
        /// </summary>
        public float HudSize
        {
            get => hudSize;
            set => hudSize = Mathf.Clamp(value, 0.5f, 2f);
        }

        bool HasSelection => shownCountry >= 0 && map.Data != null && shownCountry < map.Data.Count;
        bool ResearchOpen => openWindow == HudWindow.Research;
        bool BuildOpen => openWindow == HudWindow.Build;
        bool MilitaryOpen => openWindow == HudWindow.Military;

        void BindMenu()
        {
            hudRoot = root.Q("hud");
            menuRail = root.Q("menuRail");
            zoomBar = root.Q("zoomBar");
            panelActions = root.Q("panelActions");

            countriesWindow = root.Q("countriesWindow");
            countriesSummary = root.Q<Label>("countriesSummary");
            countriesStatus = root.Q<Label>("countriesStatus");
            countriesList = root.Q("countriesList");
            countriesNone = root.Q<Label>("countriesNone");
            helpWindow = root.Q("helpWindow");

            researchGate = root.Q("researchGate");
            researchContent = root.Q("researchContent");
            buildGate = root.Q("buildGate");
            buildContent = root.Q("buildContent");
            buildPicker = root.Q("buildPicker");
            buildSite = root.Q("buildSite");
            militaryGate = root.Q("militaryGate");
            militaryContent = root.Q("militaryContent");
            militaryPicker = root.Q("militaryPicker");
            militaryMain = root.Q("militaryMain");

            countriesMenuNote = root.Q<Label>("countriesMenuNote");
            researchMenuNote = root.Q<Label>("researchMenuNote");
            buildMenuNote = root.Q<Label>("buildMenuNote");
            militaryMenuNote = root.Q<Label>("militaryMenuNote");

            BindMenuButton(HudWindow.Countries, "countriesMenuButton");
            BindMenuButton(HudWindow.Research, "researchMenuButton");
            BindMenuButton(HudWindow.Build, "buildMenuButton");
            BindMenuButton(HudWindow.Trade, "tradeMenuButton");
            BindMenuButton(HudWindow.Military, "militaryMenuButton");
            BindMenuButton(HudWindow.War, "warMenuButton");
            BindMenuButton(HudWindow.Help, "helpMenuButton");

            // The bar is drawn rather than laid out, so it is made here and put where it belongs.
            researchMenuGauge = new Gauge();
            researchMenuGauge.AddToClassList(HiddenClass);
            root.Q("researchMenuText").Add(researchMenuGauge);

            foreach (string close in new[] { "countriesCloseButton", "researchCloseButton", "buildCloseButton", "tradeCloseButton", "militaryCloseButton", "warCloseButton", "helpCloseButton" })
            {
                Press(close, CloseWindows);
            }

            // Every way of being told to take a country leads to the list of them.
            Press("chooseCountryButton", () => SetWindow(HudWindow.Countries));
            root.Query<Button>(className: "gate-button").ForEach(button =>
            {
                button.focusable = false;
                button.clicked += () => SetWindow(HudWindow.Countries);
            });

            stopPlayingButton = Press("stopPlayingButton", () => session?.StopPlaying());
            buildChangeButton = Press("buildChangeButton", () => SetPicking(ref buildPicking, true));
            buildPickerBackButton = Press("buildPickerBackButton", () => SetPicking(ref buildPicking, false));
            raiseChangeButton = Press("raiseChangeButton", () => SetPicking(ref militaryPicking, true));
            Press("militaryPickerBackButton", () => SetPicking(ref militaryPicking, false));

            Press("zoomInButton", () => Zoom(ZoomStep));
            Press("zoomOutButton", () => Zoom(-ZoomStep));
            Press("zoomWorldButton", () => Zoom(-60f));

            VisualElement regions = root.Q("regionFilters");
            for (int r = 0; r < RegionCount; r++)
            {
                int region = r;
                regionButtons[r] = Segment(regions, RegionName(r), () => countryRegion = region);
            }

            VisualElement sorts = root.Q("countrySorts");
            for (int s = 0; s < SortCount; s++)
            {
                int sort = s;
                sortButtons[s] = Segment(sorts, SortName(s), () => countrySort = sort);
            }

            // The lists are new and empty, so what goes in them has to be made again.
            buildPick.list = root.Q("buildPickerList");
            raisePick.list = root.Q("militaryPickerList");
            buildPick.rows.Clear();
            raisePick.rows.Clear();
            buildPick.economy = raisePick.economy = null;
            countryRows = Array.Empty<CountryRow>();
            countryOrder.Clear();
            countryRowsData = null;
            countriesStale = true;

            // A new document starts with every window closed.
            openWindow = HudWindow.None;
            buildPicking = militaryPicking = false;
            if (input != null) input.EscapeTaken = false;
        }

        /// <summary>Finds a button and has it do something. No button may take the keyboard: Space would then press it as well as pause the game.</summary>
        Button Press(string name, Action onClick)
        {
            Button button = root.Q<Button>(name);
            button.focusable = false;
            button.clicked += onClick;
            return button;
        }

        void BindMenuButton(HudWindow window, string name)
        {
            menuButtons[(int)window] = Press(name, () => ToggleWindow(window));
        }

        /// <summary>One of a row of buttons of which one is chosen: a part of the world, or an order to list in.</summary>
        Button Segment(VisualElement row, string text, Action choose)
        {
            var button = new Button(() =>
            {
                choose();
                countriesStale = true;
                economyDirty = true;
            }) { text = text, focusable = false };
            button.AddToClassList("button");
            button.AddToClassList("button--small");
            button.AddToClassList(QuietClass);
            row.Add(button);
            return button;
        }

        void SetPicking(ref bool picking, bool value)
        {
            picking = value;
            economyDirty = true;
        }

        void Zoom(float notches)
        {
            cameraController.ZoomAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), notches);
        }

        // ---- Size ----

        /// <summary>Has the HUD drawn through a copy of its panel settings, so its size can follow the screen without changing the asset.</summary>
        void UseScaledPanel()
        {
            if (!Application.isPlaying || document == null || document.panelSettings == null || scaledSettings != null) return;

            assetSettings = document.panelSettings;
            scaledSettings = Instantiate(assetSettings);
            scaledSettings.name = assetSettings.name + " (scaled)";
            scaledSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            appliedScale = 0f;
            ApplyDisplayScale();
            document.panelSettings = scaledSettings;
        }

        void ReleaseScaledPanel()
        {
            if (scaledSettings == null) return;

            if (document != null && document.panelSettings == scaledSettings) document.panelSettings = assetSettings;
            Destroy(scaledSettings);
            scaledSettings = null;
            assetSettings = null;
        }

        /// <summary>Keeps the HUD the right size for the screen it is on. See <see cref="DisplayScale"/>.</summary>
        void ApplyDisplayScale()
        {
            if (scaledSettings == null) return;

            float scale = DisplayScale.For(Screen.width, Screen.height, DisplayScale.PixelRatio * hudSize);
            if (Mathf.Abs(scale - appliedScale) < 0.001f) return;

            appliedScale = scale;
            scaledSettings.scale = scale;
            layoutDirty = true;
        }

        /// <summary>Stacks each window's two lists where the screen is too narrow for them side by side.</summary>
        void ApplyCanvasWidth()
        {
            float width = hudRoot.resolvedStyle.width;
            if (float.IsNaN(width) || width <= 0f) return;

            bool narrow = width < WideCanvasWidth, tight = width < RoomyCanvasWidth;
            if (hudRoot.ClassListContains(CompactClass) == narrow && crowded == tight) return;

            hudRoot.EnableInClassList(CompactClass, narrow);
            crowded = tight;
            ShowInfoPanel();
            layoutDirty = true;
        }

        /// <summary>
        /// The panel shows whatever is selected. Where there is no room for it and a window at once, the
        /// window is shown alone, and the map shows beside it.
        /// </summary>
        void ShowInfoPanel()
        {
            // Nor does it show while a line is being drawn: the map is what is wanted then.
            infoPanel.EnableInClassList(HiddenClass, !HasSelection || drawing != Drawing.None || (crowded && (openWindow != HudWindow.None || tradeOnMap)));
        }

        // ---- Where the map shows ----

        /// <summary>Tells the camera which part of the view the HUD leaves clear, so that what it flies to can be seen.</summary>
        void ApplyClearView()
        {
            float width = hudRoot.resolvedStyle.width, height = hudRoot.resolvedStyle.height;
            if (float.IsNaN(width) || float.IsNaN(height) || width <= 0f || height <= 0f) return;

            float left = menuRail.worldBound.xMax;
            VisualElement window = OpenWindowElement();
            if (window != null) left = Mathf.Max(left, window.worldBound.xMax);

            float right = infoPanel.ClassListContains(HiddenClass) ? width : infoPanel.worldBound.xMin;
            float top = topBar.ClassListContains(HiddenClass) ? 0f : topBar.worldBound.yMax;

            // The bar that shows while a line is drawn, or trade is looked at, lies along the top, under the other.
            VisualElement bar = MapBar();
            if (bar != null) top = Mathf.Max(top, bar.worldBound.yMax);
            float bottom = statusBar.worldBound.yMin;

            // The HUD counts down from the top of the screen; the camera counts up from the bottom.
            cameraController.ClearView = Rect.MinMaxRect(left / width, 1f - bottom / height, right / width, 1f - top / height);
        }

        /// <summary>
        /// Flies to whatever is selected. Not at once: choosing something opens and closes parts of the
        /// HUD, and where the map shows is only known once they have been laid out again, a frame later.
        /// </summary>
        void FlyToSelection()
        {
            flyFrame = Time.frameCount;
            flyToPoint = false;
        }

        void FlyToPoint(Vector2 point, float viewHeight)
        {
            flyFrame = Time.frameCount;
            flyToPoint = true;
            flyPoint = point;
            flyHeight = viewHeight;
        }

        void Fly()
        {
            if (flyFrame < 0 || Time.frameCount <= flyFrame) return;

            flyFrame = -1;
            if (flyToPoint) cameraController.FocusPoint(flyPoint, flyHeight);
            else cameraController.FocusSelection();
        }

        // ---- Windows ----

        void ToggleWindow(HudWindow window)
        {
            SetWindow(openWindow == window ? HudWindow.None : window);
        }

        void CloseWindows()
        {
            SetWindow(HudWindow.None);
        }

        /// <summary>Opens one of the windows in place of whichever is open, or closes them all.</summary>
        void SetWindow(HudWindow window)
        {
            // Without a game running there is no research, building, trade, military or war to show.
            bool needsGame = window == HudWindow.Research || window == HudWindow.Build || window == HudWindow.Trade
                || window == HudWindow.Military || window == HudWindow.War;
            if (needsGame && Economy == null) window = HudWindow.None;

            // Opening a window gives up a line that was being drawn on the map.
            if (window != HudWindow.None) EndDrawing(false);

            openWindow = window;
            ShowInfoPanel();
            countriesWindow.EnableInClassList(HiddenClass, window != HudWindow.Countries);
            researchWindow.EnableInClassList(HiddenClass, window != HudWindow.Research);
            buildWindow.EnableInClassList(HiddenClass, window != HudWindow.Build);
            tradeWindow.EnableInClassList(HiddenClass, window != HudWindow.Trade);
            militaryWindow.EnableInClassList(HiddenClass, window != HudWindow.Military);
            warWindow.EnableInClassList(HiddenClass, window != HudWindow.War);
            helpWindow.EnableInClassList(HiddenClass, window != HudWindow.Help);

            for (int i = 1; i < WindowCount; i++)
            {
                menuButtons[i].EnableInClassList(MenuOnClass, i == (int)window);
            }

            if (window != HudWindow.Build) buildPicking = false;
            if (window != HudWindow.Military)
            {
                militaryPicking = false;
                Disarm();
            }

            if (window != HudWindow.War)
            {
                DisarmWar();
                FocusFront(null);
            }

            // Opening any window ends looking at trade on the map with none open.
            if (window != HudWindow.None) tradeOnMap = false;

            // While a window is open, Escape closes it and leaves the selection alone.
            if (input != null) input.EscapeTaken = window != HudWindow.None;
            layoutDirty = true;
            ShowWindows();
        }

        /// <summary>The window that is open, if one is.</summary>
        VisualElement OpenWindowElement()
        {
            switch (openWindow)
            {
                case HudWindow.Countries: return countriesWindow;
                case HudWindow.Research: return researchWindow;
                case HudWindow.Build: return buildWindow;
                case HudWindow.Trade: return tradeWindow;
                case HudWindow.Military: return militaryWindow;
                case HudWindow.War: return warWindow;
                case HudWindow.Help: return helpWindow;
                default: return null;
            }
        }

        /// <summary>The keys are shortcuts for the buttons of the menu, and do exactly what pressing those does.</summary>
        void HandleWindowKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || countriesWindow == null) return;
            if (HandleDrawingKeys(keyboard)) return;

            if (keyboard.escapeKey.wasPressedThisFrame && openWindow != HudWindow.None)
            {
                CloseWindows();
                return;
            }

            if (keyboard.cKey.wasPressedThisFrame) ToggleWindow(HudWindow.Countries);
            if (keyboard.rKey.wasPressedThisFrame) ToggleWindow(HudWindow.Research);
            if (keyboard.bKey.wasPressedThisFrame) ToggleWindow(HudWindow.Build);
            if (keyboard.tKey.wasPressedThisFrame) ToggleWindow(HudWindow.Trade);
            if (keyboard.mKey.wasPressedThisFrame) ToggleWindow(HudWindow.Military);
            if (keyboard.xKey.wasPressedThisFrame) ToggleWindow(HudWindow.War);
            if (keyboard.hKey.wasPressedThisFrame) ToggleWindow(HudWindow.Help);
        }

        /// <summary>Fills in whichever window is open.</summary>
        void ShowWindows()
        {
            WorldEconomy economy = Economy;
            switch (openWindow)
            {
                case HudWindow.Countries:
                    ShowCountriesWindow(economy);
                    break;

                case HudWindow.Research:
                    if (economy == null) CloseWindows();
                    else if (Gated(researchGate, researchContent)) researchSummary.text = WatchingSummary;
                    else
                    {
                        EnsureCards(economy);
                        ShowResearchWindow(economy, session.PlayerCountry);
                    }

                    break;

                case HudWindow.Build:
                    if (economy == null) CloseWindows();
                    else if (Gated(buildGate, buildContent))
                    {
                        buildTitle.text = "Build";
                        buildSummary.text = WatchingSummary;
                        buildChangeButton.AddToClassList(HiddenClass);
                    }
                    else
                    {
                        EnsureCards(economy);
                        ShowBuild(economy, session.PlayerCountry);
                    }

                    break;

                case HudWindow.Trade:
                    if (economy == null) CloseWindows();
                    else if (Gated(tradeGate, tradeContent)) tradeSummary.text = WatchingSummary;
                    else ShowTradeWindow(economy, session.PlayerCountry);
                    break;

                case HudWindow.Military:
                    if (economy == null) CloseWindows();
                    else if (Gated(militaryGate, militaryContent)) militarySummary.text = WatchingSummary;
                    else ShowMilitaryWindow(economy, session.PlayerCountry);
                    break;

                case HudWindow.War:
                    if (economy == null) CloseWindows();
                    else if (Gated(warGate, warContent)) warSummary.text = WatchingSummary;
                    else ShowWarWindow(economy, session.PlayerCountry);
                    break;
            }

            ShowTradeOnMap();
        }

        /// <summary>
        /// Shows a window's contents if the player has a country, and otherwise the note that says
        /// they need one, with the button that gets one. Returns true when it is the note that shows.
        /// </summary>
        bool Gated(VisualElement gate, VisualElement content)
        {
            bool playing = Playing;
            gate.EnableInClassList(HiddenClass, playing);
            content.EnableInClassList(HiddenClass, !playing);
            return !playing;
        }

        // ---- The menu ----

        /// <summary>The line under each name on the menu: what is going on there, or what it is waiting for.</summary>
        void ShowMenu()
        {
            WorldEconomy economy = Economy;
            bool game = economy != null;
            menuButtons[(int)HudWindow.Research].EnableInClassList(HiddenClass, !game);
            menuButtons[(int)HudWindow.Build].EnableInClassList(HiddenClass, !game);
            menuButtons[(int)HudWindow.Trade].EnableInClassList(HiddenClass, !game);
            menuButtons[(int)HudWindow.Military].EnableInClassList(HiddenClass, !game);
            menuButtons[(int)HudWindow.War].EnableInClassList(HiddenClass, !game);

            bool playing = game && session.HasPlayer && map.Data != null && session.PlayerCountry < map.Data.Count;
            countriesMenuNote.text = playing ? "Playing " + map.Data[session.PlayerCountry].name
                : game ? "Choose one to play"
                : "Look one up";
            countriesMenuNote.EnableInClassList(CallNoteClass, game && !playing);
            if (!game) return;

            if (!playing)
            {
                researchMenuNote.text = buildMenuNote.text = tradeMenuNote.text = militaryMenuNote.text = warMenuNote.text = "Needs a country";
                researchMenuNote.RemoveFromClassList(CallNoteClass);
                tradeMenuNote.RemoveFromClassList(WarnMenuClass);
                militaryMenuNote.RemoveFromClassList(WarnMenuClass);
                warMenuNote.RemoveFromClassList(WarnMenuClass);
                researchMenuGauge.AddToClassList(HiddenClass);
                return;
            }

            ShowPlayerResearch(economy, session.PlayerCountry);
            ShowPlayerBuilding(economy, session.PlayerCountry);
            ShowPlayerTrade(economy, session.PlayerCountry);
            ShowPlayerForces(economy, session.PlayerCountry);
            ShowPlayerWar(economy, session.PlayerCountry);
        }

        // ---- Countries ----

        static string RegionName(int region)
        {
            switch (region)
            {
                case 1: return "Africa";
                case 2: return "Americas";
                case 3: return "Asia";
                case 4: return "Europe";
                case 5: return "Oceania";
                default: return "Everywhere";
            }
        }

        static bool InRegion(CountryDefinition country, int region)
        {
            string continent = country.continent ?? string.Empty;
            switch (region)
            {
                case 1: return continent == "Africa";
                case 2: return continent.EndsWith("America", StringComparison.Ordinal);
                case 3: return continent == "Asia";
                case 4: return continent == "Europe";
                case 5: return continent == "Oceania";
                default: return true;
            }
        }

        static string SortName(int sort)
        {
            switch (sort)
            {
                case SortByEconomy: return "Economy";
                case SortByPeople: return "People";
                default: return "Name";
            }
        }

        /// <summary>Every country that holds land, with the button that puts the player in charge of it.</summary>
        void ShowCountriesWindow(WorldEconomy economy)
        {
            WorldMapData data = map.Data;
            Territory territory = map.Territory;
            if (data == null || territory == null) return;

            bool game = economy != null;
            int player = game && session.HasPlayer && session.PlayerCountry < data.Count ? session.PlayerCountry : -1;

            countriesStatus.text =
                player >= 0 ? $"You are playing {data[player].name}. Press Play beside another country to change sides."
                : game ? "You are watching the world. Press Play beside a country to run it: its research, its building and its armed forces."
                : "Press a country to look at it.";
            stopPlayingButton.EnableInClassList(HiddenClass, player < 0);

            if (countryRowsData != data)
            {
                countryRowsData = data;
                countryRows = new CountryRow[data.Count];
                for (int i = 0; i < countryRows.Length; i++) countryRows[i] = NewCountryRow(i);
                countriesStale = true;
            }

            if (countriesStale || listedTerritory != territory.Version) ListCountries(economy);

            foreach (CountryRow row in countryOrder)
            {
                bool mine = row.country == player;
                row.root.EnableInClassList(RowOnClass, mine);
                row.stamp.EnableInClassList(HiddenClass, !mine);
                row.play.EnableInClassList(HiddenClass, mine || !game || !session.CanPlay(row.country));
            }
        }

        /// <summary>Puts the countries of the chosen part of the world in the list, in the chosen order.</summary>
        void ListCountries(WorldEconomy economy)
        {
            WorldMapData data = map.Data;
            Territory territory = map.Territory;
            countriesStale = false;
            listedTerritory = territory.Version;

            countryOrder.Clear();
            foreach (CountryRow row in countryRows)
            {
                // A country with no land left has nothing to run.
                if (territory.ProvincesOf(row.country).Count == 0 || !InRegion(data[row.country], countryRegion)) continue;

                // A country is the provinces it holds, so its people and output move with its borders.
                row.people = economy != null ? economy.PopulationOf(row.country) : data[row.country].population;
                row.output = economy != null ? economy.OutputOf(row.country) : data[row.country].gdpMillionsUsd;
                row.note.text = $"{CountryFormat.Population(row.people)} people{Separator}{CountryFormat.Dollars(row.output * 1e6)} economy";
                countryOrder.Add(row);
            }

            countryOrder.Sort(CompareCountries);

            countriesList.Clear();
            foreach (CountryRow row in countryOrder) countriesList.Add(row.root);
            countriesNone.EnableInClassList(HiddenClass, countryOrder.Count > 0);

            for (int r = 0; r < RegionCount; r++) SetChosen(regionButtons[r], r == countryRegion);
            for (int s = 0; s < SortCount; s++) SetChosen(sortButtons[s], s == countrySort);
        }

        static void SetChosen(Button button, bool chosen)
        {
            button.EnableInClassList(OnClass, chosen);
            button.EnableInClassList(QuietClass, !chosen);
        }

        int CompareCountries(CountryRow a, CountryRow b)
        {
            int order = countrySort == SortByEconomy ? b.output.CompareTo(a.output)
                : countrySort == SortByPeople ? b.people.CompareTo(a.people)
                : 0;
            return order != 0 ? order : string.CompareOrdinal(map.Data[a.country].name, map.Data[b.country].name);
        }

        CountryRow NewCountryRow(int index)
        {
            CountryDefinition country = map.Data[index];
            var row = new CountryRow { country = index, root = new VisualElement() };
            row.root.AddToClassList("list-row");

            // Pressing the country goes to it; the button beside it takes it over.
            var main = new Button(() => SelectAndShowCountry(index)) { focusable = false };
            main.AddToClassList("list-row__main");
            row.root.Add(main);

            var colour = new VisualElement { pickingMode = PickingMode.Ignore };
            colour.AddToClassList("list-row__swatch");
            colour.style.backgroundColor = map.Style.CountryColor(country);
            main.Add(colour);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("list-row__text");
            main.Add(words);

            words.Add(RowLabel(country.name, "list-row__name"));
            row.note = RowLabel(string.Empty, "list-row__note");
            words.Add(row.note);

            var side = new VisualElement();
            side.AddToClassList("list-row__side");
            row.root.Add(side);

            row.stamp = RowLabel("PLAYING", "stamp");
            side.Add(row.stamp);

            row.play = new Button(() => Play(index)) { text = "Play", focusable = false };
            row.play.AddToClassList("button");
            row.play.AddToClassList("button--small");
            side.Add(row.play);
            return row;
        }

        /// <summary>Puts the player in charge of a country and goes to it.</summary>
        void Play(int country)
        {
            if (session == null || !session.PlayAs(country)) return;

            CloseWindows();
            SelectAndShowCountry(country);
        }

        // ---- Choosing a province ----

        /// <summary>The build window: the list of provinces to build in, or what can be built in the one chosen.</summary>
        void ShowBuild(WorldEconomy economy, int player)
        {
            bool here = CanBuildInSelection();
            bool picking = buildPicking || !here;
            buildPicker.EnableInClassList(HiddenClass, !picking);
            buildSite.EnableInClassList(HiddenClass, picking);
            buildChangeButton.EnableInClassList(HiddenClass, picking);
            buildPickerBackButton.EnableInClassList(HiddenClass, !here);

            if (!picking)
            {
                ShowBuildWindow(economy, player, map.SelectedProvince);
                return;
            }

            buildTitle.text = "Build";
            buildSummary.text = $"Treasury {CountryFormat.Money(economy.TreasuryOf(player))}{Separator}{Balance(economy.MonthlyBalanceOf(player))}";
            FillPicker(buildPick, economy, player);
        }

        /// <summary>Lists the player's provinces, richest first, each saying what is going on in it.</summary>
        void FillPicker(ProvincePicker picker, WorldEconomy economy, int player)
        {
            WorldMapData data = map.Data;
            Territory territory = map.Territory;

            if (picker.economy != economy || picker.player != player || picker.territory != territory.Version)
            {
                picker.economy = economy;
                picker.player = player;
                picker.territory = territory.Version;
                picker.list.Clear();
                picker.rows.Clear();

                IReadOnlyList<int> held = territory.ProvincesOf(player);
                indexScratch.Clear();
                for (int i = 0; i < held.Count; i++)
                {
                    // Units are raised at home, not on land that was taken.
                    if (picker.raising && territory.IsOccupied(held[i])) continue;
                    indexScratch.Add(held[i]);
                }

                indexScratch.Sort((a, b) =>
                {
                    int byOutput = economy.OutputOfProvince(b).CompareTo(economy.OutputOfProvince(a));
                    return byOutput != 0 ? byOutput : a.CompareTo(b);
                });

                foreach (int province in indexScratch) picker.rows.Add(NewProvinceRow(picker, province));

                if (picker.rows.Count == 0)
                {
                    picker.list.Add(RowLabel(picker.raising
                        ? "You hold no land that was yours from the start, so there is nowhere to raise units."
                        : "You hold no provinces, so there is nowhere to build.", "window__hint"));
                }
            }

            Infrastructure infrastructure = economy.Infrastructure;
            RuleSet rules = economy.Rules;
            foreach (ProvinceRow row in picker.rows)
            {
                ProvinceDefinition province = data.provinces[row.province];
                row.note.text = $"{CountryFormat.Dollars(economy.OutputOfProvince(row.province) * 1e6)} output{Separator}{(province.coastal ? "on the coast" : "inland")}";

                string work = string.Empty;
                bool active = false;
                if (picker.raising)
                {
                    int stationed = economy.Forces.UnitsIn(row.province).Count;
                    if (stationed > 0) work = CountWords(stationed) + " here";
                }
                else
                {
                    int site = infrastructure.BuildingIn(row.province);
                    if (site >= 0)
                    {
                        active = true;
                        work = $"Building {LevelName(rules.buildings[site], infrastructure.LevelOf(row.province, site) + 1)}{Separator}{Percent(infrastructure.ProgressIn(row.province))}";
                    }
                    else
                    {
                        int standing = 0;
                        for (int b = 0; b < rules.buildings.Count; b++)
                        {
                            if (infrastructure.LevelOf(row.province, b) > 0) standing++;
                        }

                        if (standing > 0) work = standing == 1 ? "1 thing built" : $"{standing} things built";
                    }
                }

                row.work.text = work;
                row.work.EnableInClassList(HiddenClass, work.Length == 0);
                row.work.EnableInClassList(ActiveNoteClass, active);
            }
        }

        ProvinceRow NewProvinceRow(ProvincePicker picker, int province)
        {
            var row = new ProvinceRow { province = province };

            var rowRoot = new VisualElement();
            rowRoot.AddToClassList("list-row");
            picker.list.Add(rowRoot);

            var main = new Button(() => PickProvince(picker, province)) { focusable = false };
            main.AddToClassList("list-row__main");
            rowRoot.Add(main);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("list-row__text");
            main.Add(words);

            words.Add(RowLabel(map.Data.provinces[province].name, "list-row__name"));
            row.note = RowLabel(string.Empty, "list-row__note");
            row.work = RowLabel(string.Empty, "list-row__note");
            words.Add(row.note);
            words.Add(row.work);

            // The whole row is the button, and this says what it does.
            Label go = RowLabel(picker.raising ? "Raise here" : "Build here", "button");
            go.AddToClassList("button--small");
            go.AddToClassList("list-row__go");
            main.Add(go);
            return row;
        }

        void PickProvince(ProvincePicker picker, int province)
        {
            if (picker.raising) militaryPicking = false;
            else buildPicking = false;

            SelectAndShowProvince(province);
            economyDirty = true;
        }

        /// <summary>Whether the selected province is the player's own from the start, and so can have units raised in it.</summary>
        bool CanRaiseInSelection()
        {
            return CanBuildInSelection() && !map.Territory.IsOccupied(map.SelectedProvince);
        }

        // ---- The panel's buttons ----

        /// <summary>The row of buttons under the panel's heading shows only while one of its buttons does.</summary>
        void ShowPanelActions()
        {
            bool any = !playButton.ClassListContains(HiddenClass) || !buildButton.ClassListContains(HiddenClass) ||
                       !raiseButton.ClassListContains(HiddenClass) || !warButton.ClassListContains(HiddenClass);
            panelActions.EnableInClassList(HiddenClass, !any);
        }
    }
}
