using System;
using System.Collections.Generic;
using System.Globalization;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // War: who the player is fighting and who they could be, the front lines they have drawn and
    // what each has been told to do, drawing a line on the map, the lines' names on the map, and
    // news from the fighting.
    public sealed partial class MapHud
    {
        const string FightingRowClass = "front-row--fighting";
        const string EmptyRowClass = "front-row--empty";
        const int UnitStride = 5;       // how many units the larger steps move to or from a front line

        /// <summary>What the player is drawing on the map, if anything.</summary>
        enum Drawing { None, Front, Redraw, Objective }

        /// <summary>One of the player's front lines, in the war window.</summary>
        sealed class FrontRow
        {
            public Front front;
            public VisualElement root;
            public Button name, hold, advance, toLine, fewer, fewerMany, more, moreMany, addIdle, redraw, dissolve;
            public Label meta, stamp, status, count;
        }

        /// <summary>A country the player is at war with, or one they could be.</summary>
        sealed class WarRow
        {
            public int country = -1;
            public VisualElement root, swatch;
            public Button act;
            public Label name, note;
        }

        [Header("War")]
        [Tooltip("Draws front lines on the map. Without one a line can still be drawn, but doesn't show while it is.")]
        [SerializeField] FrontMapView frontView;

        VisualElement warWindow, warGate, warContent, frontList, enemyList, neighbourList, drawBar;
        Label warSummary, warStatus, warMenuNote, frontsTitle, frontsNone, enemiesTitle, enemiesNone, neighboursNone;
        Label drawTitle, drawHint, drawCount;
        Button warButton, drawFrontButton, drawDoneButton, drawUndoButton;

        readonly List<FrontRow> frontRows = new List<FrontRow>();
        readonly List<WarRow> enemyRows = new List<WarRow>();
        readonly List<WarRow> neighbourRows = new List<WarRow>();
        readonly List<Front> frontScratch = new List<Front>();
        readonly List<int> countryScratch = new List<int>();

        int armedWar = -1;          // the country whose DECLARE WAR has been pressed once, or -1
        Front armedFront;           // the front whose DISSOLVE has been pressed once
        IVisualElementScheduledItem warDisarming;

        Drawing drawing;
        Front drawFront;            // the front being redrawn or given a line to advance to
        readonly List<int> stroke = new List<int>();        // the line drawn so far
        readonly List<int> strokeStarts = new List<int>();  // how long it was when each drag began, to undo them one at a time
        readonly List<int> pathScratch = new List<int>();
        bool[] inStroke = Array.Empty<bool>();
        int strokeTail = -1;        // the last province of the drag in progress
        bool strokeOpen;            // a drag is in progress
        Func<int, bool> strokeAllows;

        LabelPool frontPool;
        Button tookNotice, lostNotice;      // the news of provinces taken and lost, added to while it still shows
        int tookCount, lostCount;
        int badgeDiplomacy = -1;

        bool WarOpen => openWindow == HudWindow.War;

        public void Configure(WorldMapView mapView, MapCameraController controller, MapInputController inputController,
            GameSession gameSession, FrontMapView fronts)
        {
            Configure(mapView, controller, inputController, gameSession);
            frontView = fronts;
        }

        void BindWar()
        {
            warWindow = root.Q("warWindow");
            warGate = root.Q("warGate");
            warContent = root.Q("warContent");
            warSummary = root.Q<Label>("warSummary");
            warStatus = root.Q<Label>("warStatus");
            warMenuNote = root.Q<Label>("warMenuNote");
            frontsTitle = root.Q<Label>("frontsTitle");
            frontsNone = root.Q<Label>("frontsNone");
            frontList = root.Q("frontList");
            enemiesTitle = root.Q<Label>("enemiesTitle");
            enemiesNone = root.Q<Label>("enemiesNone");
            enemyList = root.Q("enemyList");
            neighboursNone = root.Q<Label>("neighboursNone");
            neighbourList = root.Q("neighbourList");

            drawBar = root.Q("drawBar");
            drawTitle = root.Q<Label>("drawTitle");
            drawHint = root.Q<Label>("drawHint");
            drawCount = root.Q<Label>("drawCount");

            drawFrontButton = Press("drawFrontButton", () => BeginDrawing(Drawing.Front, null));
            drawDoneButton = Press("drawDoneButton", FinishDrawing);
            drawUndoButton = Press("drawUndoButton", UndoStroke);
            Press("drawCancelButton", CancelDrawing);

            // On the panel of another country, or of a province of one.
            warButton = Press("warButton", PressPanelWar);

            // The lists are new and empty, so what goes in them has to be made again.
            frontRows.Clear();
            enemyRows.Clear();
            neighbourRows.Clear();
            armedWar = -1;
            armedFront = null;
            warDisarming = null;
            tookNotice = lostNotice = null;
            badgeDiplomacy = -1;
            strokeAllows = StrokeAllows;

            // A line half drawn can't outlive the elements that showed it.
            drawing = Drawing.None;
            drawFront = null;
            ClearStroke();
            if (input != null) input.Painting = false;
            if (frontView != null)
            {
                frontView.ClearPreview();
                frontView.Focus = null;
            }
        }

        void ListenToWar()
        {
            if (session != null)
            {
                session.WarDeclared += OnWarDeclared;
                session.PeaceMade += OnPeaceMade;
                session.ProvinceTaken += OnProvinceTaken;
                session.UnitLost += OnUnitLost;
                session.LineReached += OnLineReached;
                session.FrontStalled += OnFrontStalled;
                session.CountryDefeated += OnCountryDefeated;
            }

            if (input != null)
            {
                input.Painted += OnPainted;
                input.PaintEnded += OnPaintEnded;
            }
        }

        void StopListeningToWar()
        {
            if (session != null)
            {
                session.WarDeclared -= OnWarDeclared;
                session.PeaceMade -= OnPeaceMade;
                session.ProvinceTaken -= OnProvinceTaken;
                session.UnitLost -= OnUnitLost;
                session.LineReached -= OnLineReached;
                session.FrontStalled -= OnFrontStalled;
                session.CountryDefeated -= OnCountryDefeated;
            }

            if (input != null)
            {
                input.Painted -= OnPainted;
                input.PaintEnded -= OnPaintEnded;
                input.Painting = false;
            }

            if (frontView != null)
            {
                frontView.ClearPreview();
                frontView.Focus = null;
            }

            drawing = Drawing.None;
        }

        // ---- The menu ----

        /// <summary>Who the player is fighting and how many front lines they have, on the menu.</summary>
        void ShowPlayerWar(WorldEconomy economy, int player)
        {
            IReadOnlyList<int> enemies = economy.Diplomacy.EnemiesOf(player);
            economy.Fronts.GetFrontsOf(player, frontScratch);
            int fronts = frontScratch.Count;

            string lines = fronts == 0 ? "no front lines" : fronts == 1 ? "1 front line" : $"{fronts} front lines";
            warMenuNote.text = enemies.Count == 0 ? $"At peace, {lines}"
                : enemies.Count == 1 ? $"At war with {map.Data[enemies[0]].name}"
                : $"{enemies.Count} wars, {lines}";
            warMenuNote.EnableInClassList(WarnMenuClass, enemies.Count > 0);
        }

        // ---- The window ----

        void ShowWarWindow(WorldEconomy economy, int player)
        {
            Forces forces = economy.Forces;
            IReadOnlyList<int> enemies = economy.Diplomacy.EnemiesOf(player);
            warSummary.text = enemies.Count == 0 ? "At peace" : "At war with " + Names(enemies);

            int army = 0;
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (unit.Country == player && unit.Status == UnitStatus.Active && forces.IsArmy(unit)) army++;
            }

            int idle = session.IdleArmyUnits();
            warStatus.text = army == 0
                ? "You have no army units ready. Raise some in Military: only the army holds a front line."
                : $"{CountWords(army)} of the army ready, power {Strength(forces.ArmyPowerOf(player))}{Separator}" +
                  (idle == 0 ? "all of it on a front line" : idle == army ? "none of it on a front line" : $"{idle} on no front line");

            ShowFronts(economy, player, idle);
            ShowEnemies(economy, player, enemies);
            ShowNeighbours(economy, player);
        }

        void ShowFronts(WorldEconomy economy, int player, int idle)
        {
            Fronts fronts = economy.Fronts;
            Territory territory = economy.Territory;
            bool atWar = economy.Diplomacy.AtWar(player);

            // An army of some size is moved between front lines several units at a time as well as singly.
            bool strides = economy.Forces.CountOf(player, Service.Army) >= 2 * UnitStride;

            fronts.GetFrontsOf(player, frontScratch);
            int count = frontScratch.Count;
            frontsTitle.text = count > 0 ? $"Front lines ({count})" : "Front lines";
            frontsNone.EnableInClassList(HiddenClass, count > 0);
            while (frontRows.Count < count) frontRows.Add(NewFrontRow());

            for (int i = 0; i < frontRows.Count; i++)
            {
                FrontRow row = frontRows[i];
                row.front = i < count ? frontScratch[i] : null;
                row.root.EnableInClassList(HiddenClass, row.front == null);
                if (row.front == null) continue;

                Front front = row.front;
                int units = front.Units.Count;
                bool contact = fronts.InContact(front), fighting = false, marching = false;
                foreach (MilitaryUnit unit in front.Units)
                {
                    fighting |= unit.Fighting;
                    marching |= unit.IsMarching;
                }

                int toTake = 0;
                foreach (int province in front.Objective)
                {
                    if (territory.OwnerOf(province) != player) toTake++;
                }

                row.name.text = front.Name;
                row.stamp.text = front.Order == FrontOrder.Hold ? "HOLDING"
                    : front.Order == FrontOrder.Advance ? "ADVANCING"
                    : "ADVANCING TO A LINE";

                line.Clear();
                line.Append(ProvinceWords(front.Line.Count)).Append(Separator).Append(units == 0 ? "no units" : CountWords(units));
                if (units > 0) line.Append(Separator).Append("power ").Append(Strength(fronts.PowerOf(front)));
                if (contact) line.Append(" against ").Append(Strength(fronts.EnemyPowerFacing(front)));
                row.meta.text = line.ToString();

                row.status.text = FrontStatus(front, contact, fighting, marching, toTake);
                row.root.EnableInClassList(FightingRowClass, fighting);
                row.root.EnableInClassList(EmptyRowClass, units == 0);

                row.hold.EnableInClassList(OnClass, front.Order == FrontOrder.Hold);
                row.advance.EnableInClassList(OnClass, front.Order == FrontOrder.Advance);
                row.toLine.EnableInClassList(OnClass, front.Order == FrontOrder.AdvanceToLine);
                row.toLine.SetEnabled(atWar);

                row.count.text = units.ToString(CultureInfo.InvariantCulture);
                row.fewer.SetEnabled(units > 0);
                row.more.SetEnabled(idle > 0);
                row.fewerMany.EnableInClassList(HiddenClass, !strides);
                row.moreMany.EnableInClassList(HiddenClass, !strides);
                row.fewerMany.SetEnabled(units > 0);
                row.moreMany.SetEnabled(idle > 0);
                row.addIdle.EnableInClassList(HiddenClass, idle < 2);
                if (idle >= 2) row.addIdle.text = $"Add all {idle} spare";

                bool armed = armedFront == front;
                row.dissolve.text = armed ? "Confirm" : "Dissolve";
                row.dissolve.EnableInClassList(ArmedClass, armed);
            }
        }

        static string FrontStatus(Front front, bool contact, bool fighting, bool marching, int toTake)
        {
            if (front.Units.Count == 0) return "Nobody is on this line. Give it units, or it holds nothing.";

            switch (front.Order)
            {
                case FrontOrder.Hold:
                    return fighting ? "Under attack, and holding"
                        : marching ? "Units are marching to their places"
                        : contact ? "Dug in along the border"
                        : "Standing by. No enemy beside it";

                case FrontOrder.Advance:
                    return !contact ? (marching ? "Moving up" : "No enemy beside it to attack")
                        : fighting ? "Attacking"
                        : marching ? "Moving up"
                        : "Gathering strength to attack";

                default:
                    string left = toTake == 1 ? "1 province of its line still to take" : $"{toTake} provinces of its line still to take";
                    return fighting ? $"Attacking{Separator}{left}"
                        : marching ? $"Moving up{Separator}{left}"
                        : $"Gathering strength{Separator}{left}";
            }
        }

        FrontRow NewFrontRow()
        {
            var row = new FrontRow { root = new VisualElement() };
            row.root.AddToClassList("front-row");

            // Pointing at a front line in the list picks it out on the map.
            row.root.RegisterCallback<PointerEnterEvent>(_ => FocusFront(row.front));
            row.root.RegisterCallback<PointerLeaveEvent>(_ => FocusFront(null));

            VisualElement head = Box(row.root, "front-row__head");
            row.name = new Button(() => FlyToFront(row.front)) { focusable = false };
            row.name.AddToClassList("unit-row__name");
            row.name.AddToClassList("front-row__name");
            head.Add(row.name);
            row.stamp = RowLabel(string.Empty, "stamp");
            row.stamp.AddToClassList("front-row__stamp");
            head.Add(row.stamp);

            row.meta = RowLabel(string.Empty, "unit-row__meta");
            row.root.Add(row.meta);
            row.status = RowLabel(string.Empty, "front-row__status");
            row.root.Add(row.status);

            VisualElement orders = Box(row.root, "front-row__tools");
            orders.Add(RowLabel("Orders", "front-row__label"));
            row.hold = Tool(orders, "Hold", () => GiveOrder(row.front, FrontOrder.Hold));
            row.advance = Tool(orders, "Advance", () => GiveOrder(row.front, FrontOrder.Advance));
            row.toLine = Tool(orders, "Advance to a line", () =>
            {
                if (row.front != null) BeginDrawing(Drawing.Objective, row.front);
            });

            VisualElement units = Box(row.root, "front-row__tools");
            units.Add(RowLabel("Units", "front-row__label"));
            row.fewerMany = Tool(units, $"−{UnitStride}", () => ChangeUnits(row.front, false, UnitStride));
            row.fewerMany.AddToClassList("front-row__step");
            row.fewerMany.AddToClassList("front-row__step--wide");
            row.fewer = Tool(units, "−", () => ChangeUnits(row.front, false));
            row.fewer.AddToClassList("front-row__step");
            row.count = RowLabel("0", "front-row__count");
            units.Add(row.count);
            row.more = Tool(units, "+", () => ChangeUnits(row.front, true));
            row.more.AddToClassList("front-row__step");
            row.moreMany = Tool(units, $"+{UnitStride}", () => ChangeUnits(row.front, true, UnitStride));
            row.moreMany.AddToClassList("front-row__step");
            row.moreMany.AddToClassList("front-row__step--wide");
            row.addIdle = Tool(units, string.Empty, () =>
            {
                DisarmWar();
                if (row.front != null) session?.AddIdleUnitsTo(row.front);
            });

            // What is done to the line itself keeps to the right, and goes to a row of its own together
            // when the window is too narrow for everything.
            VisualElement lineTools = Box(units, "front-row__line-tools");
            row.redraw = Tool(lineTools, "Redraw", () =>
            {
                if (row.front != null) BeginDrawing(Drawing.Redraw, row.front);
            });
            row.dissolve = Tool(lineTools, "Dissolve", () => PressDissolve(row));

            frontList.Add(row.root);
            return row;
        }

        static VisualElement Box(VisualElement parent, string className)
        {
            var box = new VisualElement();
            box.AddToClassList(className);
            parent.Add(box);
            return box;
        }

        /// <summary>A small button in a row of them.</summary>
        static Button Tool(VisualElement parent, string text, Action onClick)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList("button");
            button.AddToClassList("button--small");
            button.AddToClassList(QuietClass);
            parent.Add(button);
            return button;
        }

        void GiveOrder(Front front, FrontOrder order)
        {
            DisarmWar();
            if (front != null) session?.SetFrontOrder(front, order);
        }

        /// <summary>Sends units to a front line or takes them off it, one at a time or several.</summary>
        void ChangeUnits(Front front, bool more, int count = 1)
        {
            DisarmWar();
            if (front == null || session == null) return;

            for (int i = 0; i < count; i++)
            {
                if (!(more ? session.AddUnitTo(front) : session.RemoveUnitFrom(front))) break;
            }
        }

        /// <summary>Breaking a front line up loses the line that was drawn, so it takes two presses.</summary>
        void PressDissolve(FrontRow row)
        {
            if (row.front == null) return;

            if (armedFront == row.front)
            {
                Front front = row.front;
                DisarmWar();
                FocusFront(null);
                session?.DissolveFront(front);
                return;
            }

            DisarmWar();
            armedFront = row.front;
            ArmWar();
        }

        void FocusFront(Front front)
        {
            if (frontView != null) frontView.Focus = front;
        }

        /// <summary>Flies to a front line: to its middle, from far enough out to see all of it.</summary>
        void FlyToFront(Front front)
        {
            if (front == null || front.Line.Count == 0 || map.Data == null) return;

            Vector2 middle = map.ProvincePoint(front.Line[front.Line.Count / 2]);
            Vector2 low = middle, high = middle;
            foreach (int province in front.Line)
            {
                Vector2 point = map.ProvincePoint(province);

                // A line across the edge of the map would look as wide as the world. Go by its middle then.
                if (Mathf.Abs(point.x - middle.x) > MapProjection.MapWidth * 0.25f) continue;

                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }

            Vector2 extent = high - low;
            FlyToPoint((low + high) * 0.5f, Mathf.Max(cityViewHeight, extent.y * 1.9f, extent.x * 1.1f));
        }

        void ShowEnemies(WorldEconomy economy, int player, IReadOnlyList<int> enemies)
        {
            enemiesTitle.text = enemies.Count > 0 ? $"At war with ({enemies.Count})" : "At war with";
            enemiesNone.EnableInClassList(HiddenClass, enemies.Count > 0);
            while (enemyRows.Count < enemies.Count) enemyRows.Add(NewWarRow(enemyList, true));

            economy.Territory.GetNeighbors(player, countryScratch);
            for (int i = 0; i < enemyRows.Count; i++)
            {
                WarRow row = enemyRows[i];
                bool shown = i < enemies.Count;
                row.root.EnableInClassList(HiddenClass, !shown);
                if (!shown)
                {
                    row.country = -1;
                    continue;
                }

                FillWarRow(row, economy, enemies[i]);
                if (!countryScratch.Contains(enemies[i])) row.note.text += $"{Separator}no land border with you";
                row.act.text = "Make peace";
            }
        }

        void ShowNeighbours(WorldEconomy economy, int player)
        {
            Diplomacy diplomacy = economy.Diplomacy;
            economy.Territory.GetNeighbors(player, countryScratch);
            countryScratch.RemoveAll(country => diplomacy.AtWar(player, country));
            countryScratch.Sort(CompareNames);

            int count = countryScratch.Count;
            neighboursNone.EnableInClassList(HiddenClass, count > 0);
            while (neighbourRows.Count < count) neighbourRows.Add(NewWarRow(neighbourList, false));

            for (int i = 0; i < neighbourRows.Count; i++)
            {
                WarRow row = neighbourRows[i];
                bool shown = i < count;
                row.root.EnableInClassList(HiddenClass, !shown);
                if (!shown)
                {
                    row.country = -1;
                    continue;
                }

                FillWarRow(row, economy, countryScratch[i]);
                bool armed = armedWar == row.country;
                row.act.text = armed ? "Confirm war" : "Declare war";
                row.act.EnableInClassList(ArmedClass, armed);
            }
        }

        int CompareNames(int a, int b)
        {
            return string.Compare(map.Data[a].name, map.Data[b].name, StringComparison.OrdinalIgnoreCase);
        }

        void FillWarRow(WarRow row, WorldEconomy economy, int country)
        {
            if (row.country != country)
            {
                row.country = country;
                row.name.text = map.Data[country].name;
                row.swatch.style.backgroundColor = map.Style.CountryColor(map.Data[country]);
            }

            int units = 0;
            foreach (MilitaryUnit unit in economy.Forces.Units)
            {
                if (unit.Country == country && unit.Status == UnitStatus.Active && economy.Forces.IsArmy(unit)) units++;
            }

            row.note.text = units == 0
                ? $"No army{Separator}{ProvinceWords(economy.Territory.ProvincesOf(country).Count)}"
                : $"Army power {Strength(economy.Forces.ArmyPowerOf(country))}{Separator}{ProvinceWords(economy.Territory.ProvincesOf(country).Count)}";
        }

        /// <param name="enemy">Whether the row is for a country at war with the player, to make peace with, rather than one to declare war on.</param>
        WarRow NewWarRow(VisualElement list, bool enemy)
        {
            var row = new WarRow { root = new VisualElement() };
            row.root.AddToClassList("list-row");

            // Pressing the country goes to it; the button beside it starts or ends the war.
            var main = new Button(() =>
            {
                if (row.country >= 0) SelectAndShowCountry(row.country);
            }) { focusable = false };
            main.AddToClassList("list-row__main");
            row.root.Add(main);

            row.swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            row.swatch.AddToClassList("list-row__swatch");
            main.Add(row.swatch);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("list-row__text");
            main.Add(words);
            row.name = RowLabel(string.Empty, "list-row__name");
            row.note = RowLabel(string.Empty, "list-row__note");
            words.Add(row.name);
            words.Add(row.note);

            VisualElement side = Box(row.root, "list-row__side");
            row.act = Tool(side, string.Empty, () =>
            {
                if (row.country < 0) return;
                if (enemy) session?.MakePeace(row.country);
                else PressDeclare(row.country);
            });

            list.Add(row.root);
            return row;
        }

        // ---- Starting and ending wars ----

        /// <summary>A war can't be taken back for nothing, so declaring one takes two presses: the first asks, the second does it.</summary>
        void PressDeclare(int country)
        {
            if (session == null || !Playing) return;

            if (armedWar == country)
            {
                DisarmWar();
                session.DeclareWar(country);
                return;
            }

            DisarmWar();
            armedWar = country;
            ArmWar();
        }

        void ArmWar()
        {
            economyDirty = true;
            warDisarming?.Pause();
            warDisarming = warWindow.schedule.Execute(DisarmWar).StartingIn(DisarmMilliseconds);
        }

        void DisarmWar()
        {
            warDisarming?.Pause();
            warDisarming = null;
            if (armedWar < 0 && armedFront == null) return;

            armedWar = -1;
            armedFront = null;
            economyDirty = true;
        }

        /// <summary>The country the panel's war button is about: the selected country, or the holder of the selected province.</summary>
        int PanelWarCountry()
        {
            if (!HasSelection || !Playing) return -1;

            int country = shownProvince >= 0 && shownProvince < map.Territory.ProvinceCount ? map.Territory.OwnerOf(shownProvince) : shownCountry;
            return country == session.PlayerCountry || map.Territory.ProvincesOf(country).Count == 0 ? -1 : country;
        }

        void PressPanelWar()
        {
            int country = PanelWarCountry();
            if (country < 0) return;

            if (session.AtWarWith(country)) session.MakePeace(country);
            else PressDeclare(country);
        }

        /// <summary>The button on the panel of another country, or of one of its provinces, that starts or ends a war with it.</summary>
        void ShowPanelWar()
        {
            int country = PanelWarCountry();
            warButton.EnableInClassList(HiddenClass, country < 0);
            if (country < 0) return;

            // The panel is about that country already, so the button needn't name it.
            bool atWar = session.AtWarWith(country), armed = armedWar == country;
            warButton.text = atWar ? "Make peace" : armed ? "Confirm war" : "Declare war";
            warButton.EnableInClassList(ArmedClass, armed && !atWar);
        }

        // ---- Drawing a line on the map ----

        /// <summary>
        /// Has the player draw a line on the map: a new front line, a new place for one there is, or
        /// the line one is to advance to. The windows give way to a bar along the top that says what
        /// to do, and come back when the line is made or given up.
        /// </summary>
        void BeginDrawing(Drawing kind, Front front)
        {
            if (kind == Drawing.None || !Playing || input == null) return;
            if (kind != Drawing.Front && (front == null || front.IsDissolved)) return;

            DisarmWar();
            FocusFront(null);
            tradeOnMap = false;
            SetWindow(HudWindow.None);

            drawing = kind;
            drawFront = front;
            ClearStroke();
            if (inStroke.Length != map.Territory.ProvinceCount) inStroke = new bool[map.Territory.ProvinceCount];

            input.Painting = true;
            input.EscapeTaken = true;
            drawBar.RemoveFromClassList(HiddenClass);
            ShowInfoPanel();
            ShowDrawing();
            layoutDirty = true;

            // A line for a front that is there already is drawn at or beside it, so that is where to look.
            if (front != null) FlyToFront(front);
        }

        /// <param name="reopen">Whether to go back to the war window, where the drawing was asked for.</param>
        void EndDrawing(bool reopen)
        {
            if (drawing == Drawing.None) return;

            drawing = Drawing.None;
            drawFront = null;
            ClearStroke();
            if (input != null) input.Painting = false;
            drawBar.AddToClassList(HiddenClass);
            if (frontView != null) frontView.ClearPreview();
            layoutDirty = true;

            if (reopen) SetWindow(HudWindow.War);
            else
            {
                if (input != null) input.EscapeTaken = openWindow != HudWindow.None;
                ShowInfoPanel();
            }
        }

        void CancelDrawing()
        {
            EndDrawing(true);
        }

        /// <summary>Makes what was drawn into what it was drawn for.</summary>
        void FinishDrawing()
        {
            if (drawing == Drawing.None || stroke.Count == 0 || session == null) return;

            switch (drawing)
            {
                case Drawing.Front:
                    Front made = session.DrawFront(stroke);
                    if (made != null && made.Units.Count == 0)
                    {
                        AddNotice($"{made.Name} has no units. Raise army units, then add them to it", () => SetWindow(HudWindow.Military), true);
                    }

                    break;

                case Drawing.Redraw:
                    session.RedrawFront(drawFront, stroke);
                    break;

                case Drawing.Objective:
                    session.SetFrontOrder(drawFront, FrontOrder.AdvanceToLine, stroke);
                    break;
            }

            EndDrawing(true);
        }

        /// <summary>Gives a drawing up if what it was for has gone: the player's country, or the front line.</summary>
        void CheckDrawing()
        {
            if (drawing == Drawing.None) return;

            if (!Playing || (drawing != Drawing.Front && (drawFront == null || drawFront.IsDissolved || drawFront.Country != session.PlayerCountry)))
            {
                EndDrawing(false);
            }
        }

        /// <summary>Whether a province can be part of the line being drawn: the player's own land for a front line, the enemy's for a line to advance to.</summary>
        bool StrokeAllows(int province)
        {
            if (drawing == Drawing.None || !Playing || province < 0 || province >= map.Territory.ProvinceCount) return false;

            int holder = map.Territory.OwnerOf(province);
            return drawing == Drawing.Objective
                ? Economy.Diplomacy.AtWar(session.PlayerCountry, holder)
                : holder == session.PlayerCountry;
        }

        void OnPainted(int province)
        {
            if (drawing == Drawing.None || !StrokeAllows(province)) return;

            if (!strokeOpen)
            {
                strokeOpen = true;
                strokeStarts.Add(stroke.Count);
            }

            // The pointer may have crossed land that can't be drawn on, or gone too fast to catch
            // every province. The line is carried on by the shortest way there is to where it is now.
            int before = stroke.Count;
            if (strokeTail >= 0 && strokeTail != province && Economy.Fronts.Trace(strokeTail, province, strokeAllows, pathScratch))
            {
                foreach (int step in pathScratch) AddToStroke(step);
            }
            else
            {
                AddToStroke(province);
            }

            strokeTail = province;
            if (stroke.Count != before) ShowDrawing();
        }

        void AddToStroke(int province)
        {
            if (inStroke[province]) return;

            inStroke[province] = true;
            stroke.Add(province);
        }

        void OnPaintEnded()
        {
            // A drag that drew nothing isn't one to undo.
            if (strokeOpen && strokeStarts.Count > 0 && strokeStarts[strokeStarts.Count - 1] == stroke.Count)
            {
                strokeStarts.RemoveAt(strokeStarts.Count - 1);
            }

            strokeOpen = false;
            strokeTail = -1;
        }

        /// <summary>Takes back the last drag of the line.</summary>
        void UndoStroke()
        {
            if (drawing == Drawing.None || strokeStarts.Count == 0) return;

            int keep = strokeStarts[strokeStarts.Count - 1];
            strokeStarts.RemoveAt(strokeStarts.Count - 1);
            for (int i = stroke.Count - 1; i >= keep; i--) inStroke[stroke[i]] = false;
            stroke.RemoveRange(keep, stroke.Count - keep);
            strokeTail = -1;
            ShowDrawing();
        }

        void ClearStroke()
        {
            foreach (int province in stroke)
            {
                if (province < inStroke.Length) inStroke[province] = false;
            }

            stroke.Clear();
            strokeStarts.Clear();
            strokeTail = -1;
            strokeOpen = false;
        }

        /// <summary>Fills in the bar that shows while a line is drawn, and shows the line on the map.</summary>
        void ShowDrawing()
        {
            if (drawing == Drawing.None) return;

            if (frontView != null) frontView.ShowPreview(stroke, drawing == Drawing.Objective);

            switch (drawing)
            {
                case Drawing.Front:
                    drawTitle.text = "Draw a front line";
                    drawHint.text = "Drag with the left button across your own provinces. The right button moves the map.";
                    drawDoneButton.text = "Create front line";
                    break;

                case Drawing.Redraw:
                    drawTitle.text = $"Redraw {drawFront.Name}";
                    drawHint.text = "Drag with the left button across the provinces of yours it should hold instead. The right button moves the map.";
                    drawDoneButton.text = "Move it here";
                    break;

                default:
                    drawTitle.text = $"Draw the line {drawFront.Name} advances to";
                    drawHint.text = "Drag with the left button across the enemy provinces to take. The right button moves the map.";
                    drawDoneButton.text = "Advance to it";
                    break;
            }

            drawCount.text = stroke.Count == 0 ? "Nothing drawn yet" : $"{ProvinceWords(stroke.Count)} drawn";
            drawDoneButton.SetEnabled(stroke.Count > 0);
            drawUndoButton.SetEnabled(strokeStarts.Count > 0);
        }

        /// <summary>While a line is being drawn, Enter makes it and Escape gives it up. Returns true if a key was used.</summary>
        bool HandleDrawingKeys(Keyboard keyboard)
        {
            if (drawing == Drawing.None) return false;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                CancelDrawing();
                return true;
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                FinishDrawing();
                return true;
            }

            return false;
        }

        // ---- On the map ----

        /// <summary>Whether a unit is one to count on the map: the player's, their enemies', or the selected country's. While nobody is playing, anyone's who is at war.</summary>
        bool ShowsOnMap(MilitaryUnit unit, Diplomacy diplomacy, int player)
        {
            if (unit.Country == player || unit.Country == shownCountry) return true;
            return player >= 0 ? diplomacy.AtWar(player, unit.Country) : diplomacy.AtWar(unit.Country);
        }

        /// <summary>Writes each of the player's front lines' names beside the middle of it.</summary>
        void LayoutFrontLabels(Rect panelRect)
        {
            if (frontPool == null) frontPool = new LabelPool(labelLayer, "front-label", "front-label--advancing", null);
            frontPool.Begin();

            WorldEconomy economy = Economy;
            if (economy != null && session.HasPlayer)
            {
                foreach (Front front in economy.Fronts.All)
                {
                    if (front.Country != session.PlayerCountry || front.IsDissolved || front.Line.Count == 0) continue;

                    int province = front.Line[front.Line.Count / 2];
                    if (province < 0 || province >= provinceLabels.Length) continue;

                    Vector2 name = ToPanel(provinceLabels[province].mapPoint);
                    float width = EstimateWidthEm(front.Name, 1f, 0f) * 12f + 18f;

                    // Over the province's name if there is room, otherwise under it, clear of the count of units there.
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        float offset = attempt % 2 == 0 ? -(22f + attempt * 10f) : 42f + attempt * 10f;
                        var position = new Vector2(name.x, name.y + offset);
                        var rect = new Rect(position.x - width * 0.5f, position.y - 10f, width, 20f);
                        if (!panelRect.Contains(position) || OverlapsPlaced(rect)) continue;

                        placedLabels.Add(rect);
                        frontPool.Show(front.Id, front.Name, position, 0f, front.Order != FrontOrder.Hold, false);
                        break;
                    }
                }
            }

            frontPool.End();
        }

        // ---- News ----

        void OnWarDeclared(int attacker, int defender)
        {
            if (Economy == null || map.Data == null) return;

            int player = session.PlayerCountry;
            if (attacker == player)
            {
                AddNotice($"You are at war with {map.Data[defender].name}", () => SetWindow(HudWindow.War), true);
            }
            else if (defender == player)
            {
                AddNotice($"{map.Data[attacker].name} has declared war on you", () => SetWindow(HudWindow.War), true);
            }
            else
            {
                AddNotice($"{map.Data[attacker].name} has declared war on {map.Data[defender].name}", () => SelectAndShowCountry(defender));
            }
        }

        void OnPeaceMade(int a, int b)
        {
            if (Economy == null || map.Data == null) return;

            // A country with no land left has been beaten, and that has its own news.
            Territory territory = Economy.Territory;
            if (territory.ProvincesOf(a).Count == 0 || territory.ProvincesOf(b).Count == 0) return;

            int player = session.PlayerCountry;
            if (a == player || b == player)
            {
                int other = a == player ? b : a;
                AddNotice($"You are at peace with {map.Data[other].name}", () => SelectAndShowCountry(other));
            }
            else
            {
                AddNotice($"{map.Data[a].name} and {map.Data[b].name} have made peace", () => SelectAndShowCountry(a));
            }
        }

        void OnProvinceTaken(int province, int from, int to, Front front)
        {
            if (Economy == null || map.Data == null || !session.HasPlayer) return;

            int player = session.PlayerCountry;
            string name = map.Data.provinces[province].name;
            if (to == player)
            {
                // Provinces can fall one after another: the news of them is kept to one line.
                if (tookNotice != null && tookNotice.panel != null)
                {
                    tookCount++;
                    tookNotice.text = $"Took {tookCount} provinces, the latest {name}";
                    return;
                }

                tookCount = 1;
                tookNotice = AddNotice($"Took {name} from {map.Data[from].name}", () => SelectAndShowProvince(province));
            }
            else if (from == player)
            {
                if (lostNotice != null && lostNotice.panel != null)
                {
                    lostCount++;
                    lostNotice.text = $"Lost {lostCount} provinces, the latest {name}";
                    return;
                }

                lostCount = 1;
                lostNotice = AddNotice($"Lost {name} to {map.Data[to].name}", () => SelectAndShowProvince(province), true);
            }
        }

        void OnUnitLost(MilitaryUnit unit, int province)
        {
            WorldEconomy economy = Economy;
            if (economy == null || unit == null || unit.Country != session.PlayerCountry) return;

            AddNotice($"{economy.Forces.NameOf(unit)} was cut off and destroyed in {map.Data.provinces[province].name}",
                () => SelectAndShowProvince(province), true);
        }

        void OnLineReached(Front front)
        {
            if (Economy == null || front == null || front.Country != session.PlayerCountry) return;

            AddNotice($"{front.Name} has taken its line, and is holding it", () => SetWindow(HudWindow.War));
        }

        void OnFrontStalled(Front front)
        {
            if (Economy == null || front == null || front.Country != session.PlayerCountry) return;

            AddNotice($"{front.Name} can get no nearer its line, and is holding where it stands", () => SetWindow(HudWindow.War), true);
        }

        void OnCountryDefeated(int country, int by)
        {
            if (Economy == null || map.Data == null || country < 0 || country >= map.Data.Count) return;

            string victor = by >= 0 && by < map.Data.Count ? map.Data[by].name : null;
            if (country == session.PlayerCountry)
            {
                AddNotice(victor != null ? $"Your last province has fallen to {victor}. Your country is gone" : "Your last province has fallen. Your country is gone",
                    () => SetWindow(HudWindow.Countries), true);
            }
            else if (by == session.PlayerCountry && session.HasPlayer)
            {
                AddNotice($"{map.Data[country].name} is beaten. It holds nothing more", () => SelectAndShowCountry(session.PlayerCountry));
            }
            else if (victor != null)
            {
                AddNotice($"{map.Data[country].name} has fallen to {victor}", () => SelectAndShowCountry(by));
            }
        }

        // ---- Words ----

        /// <summary>The strength of an army, to the nearest whole: it changes by the day as units tire and rest.</summary>
        static string Strength(double power)
        {
            return Math.Round(Math.Max(0, power)).ToString("N0", CultureInfo.InvariantCulture);
        }

        static string ProvinceWords(int count)
        {
            return count == 1 ? "1 province" : count.ToString(CultureInfo.InvariantCulture) + " provinces";
        }

        /// <summary>"France", "France and Spain", "France, Spain and 2 more".</summary>
        string Names(IReadOnlyList<int> countries)
        {
            WorldMapData data = map.Data;
            switch (countries.Count)
            {
                case 0: return string.Empty;
                case 1: return data[countries[0]].name;
                case 2: return $"{data[countries[0]].name} and {data[countries[1]].name}";
                default: return $"{data[countries[0]].name}, {data[countries[1]].name} and {countries.Count - 2} more";
            }
        }
    }
}
