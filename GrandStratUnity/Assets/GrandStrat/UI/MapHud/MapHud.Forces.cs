using System;
using System.Collections.Generic;
using System.Globalization;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // Military units: the player's forces on the menu, the window that raises units in the chosen
    // province and lists the ones there are, the units stationed in a province, how many a country
    // keeps, the count drawn on the map, and news of units made ready or left unpaid.
    public sealed partial class MapHud
    {
        const string WarnNoteClass = "top-bar__note--warn";
        const string ArmedClass = "button--armed";
        const string TrainingRowClass = "unit-row--training";
        const string LeaveRowClass = "unit-row--leave";
        const string ShortRowClass = "unit-row--short";
        const int CountryBadgeKey = 1 << 24;    // a badge's key is a province, or this plus a country
        const int RosterFold = 6;               // a longer list of units shows this many until it is asked for the rest
        const int RosterFoldSlack = 2;          // and a list this much longer is not worth folding
        const int MaxPanelUnits = 8;
        const long DisarmMilliseconds = 4000;

        /// <summary>One of the player's units, in the military window.</summary>
        sealed class UnitRow
        {
            public MilitaryUnit unit;
            public VisualElement root;
            public Button name, leave, disband;
            public Label meta, state;
            public Gauge gauge;
        }

        /// <summary>The units in one place, for the count drawn on the map.</summary>
        struct UnitBadge
        {
            public int count;
            public bool mine;       // some of them are the player's
            public bool active;     // some of them are under arms, rather than training or on leave
            public bool fighting;   // some of them fought today
        }

        VisualElement militaryWindow, raiseList, rosterList, forcesSection, forcesList, militaryRow;
        Label militarySummary, militaryStatus, militaryWarning, raiseTitle, raiseHint, rosterTitle, rosterNone;
        Label forcesTitle, forcesNone, militaryValue;
        Button raiseButton, leaveAllButton, recallAllButton, rosterMoreButton;
        Gauge militaryGauge;

        Card[] unitCards = Array.Empty<Card>();
        RuleSet unitCardRules;                  // the rules the cards were made for
        readonly List<UnitRow> unitRows = new List<UnitRow>();
        readonly List<MilitaryUnit> unitScratch = new List<MilitaryUnit>();
        Forces rosterForces;                    // what the list of units was last filled in from...
        int rosterVersion = -1, rosterPlayer = -1, rosterArmed;
        bool rosterOpen;                            // whether a long list of units is shown whole
        int armedUnit;                          // the unit whose DISBAND has been pressed once, or 0
        IVisualElementScheduledItem disarming;
        int forcesProvince = -1, forcesVersion = -1;
        int badgeVersion = -1, badgePlayer = -1;    // how things stood when the map's counts were drawn

        LabelPool unitPool;
        readonly Dictionary<int, UnitBadge> badges = new Dictionary<int, UnitBadge>();
        readonly Dictionary<int, string> countWords = new Dictionary<int, string>();

        void BindForces()
        {
            militaryWindow = root.Q("militaryWindow");
            militarySummary = root.Q<Label>("militarySummary");
            militaryStatus = root.Q<Label>("militaryStatus");
            militaryWarning = root.Q<Label>("militaryWarning");
            raiseTitle = root.Q<Label>("raiseTitle");
            raiseHint = root.Q<Label>("raiseHint");
            raiseList = root.Q("raiseList");
            rosterTitle = root.Q<Label>("rosterTitle");
            rosterNone = root.Q<Label>("rosterNone");
            rosterList = root.Q("rosterList");

            forcesSection = root.Q("forcesSection");
            forcesTitle = root.Q<Label>("forcesTitle");
            forcesList = root.Q("forcesList");
            forcesNone = root.Q<Label>("forcesNone");
            militaryRow = root.Q("militaryRow");
            militaryValue = root.Q<Label>("militaryValue");

            militaryGauge = new Gauge();
            root.Q("militaryStatusBlock").Add(militaryGauge);

            // On the panel of one of the player's provinces: raises units in that province.
            raiseButton = root.Q<Button>("raiseButton");
            raiseButton.focusable = false;
            raiseButton.clicked += () =>
            {
                militaryPicking = false;
                SetWindow(HudWindow.Military);
            };

            leaveAllButton = root.Q<Button>("leaveAllButton");
            leaveAllButton.focusable = false;
            leaveAllButton.clicked += () => SetLeaveForAll(true);

            recallAllButton = root.Q<Button>("recallAllButton");
            recallAllButton.focusable = false;
            recallAllButton.clicked += () => SetLeaveForAll(false);

            rosterMoreButton = root.Q<Button>("rosterMoreButton");
            rosterMoreButton.focusable = false;
            rosterMoreButton.clicked += () =>
            {
                rosterOpen = !rosterOpen;
                rosterForces = null;
                economyDirty = true;

                // Folded, the list is short again: back to the top of it rather than wherever that leaves the window.
                if (!rosterOpen && militaryMain is ScrollView scroll) scroll.scrollOffset = Vector2.zero;
            };

            // The lists are new and empty, so what goes in them has to be made again.
            unitCardRules = null;
            unitCards = Array.Empty<Card>();
            unitRows.Clear();
            rosterForces = null;
            rosterVersion = rosterPlayer = -1;
            rosterOpen = false;
            forcesProvince = forcesVersion = -1;
            badgeVersion = badgePlayer = -1;
            armedUnit = 0;
            disarming = null;
        }

        // ---- The menu ----

        /// <summary>How many units the player keeps, and whether they are being paid, on the menu.</summary>
        void ShowPlayerForces(WorldEconomy economy, int player)
        {
            int count = economy.Forces.CountOf(player);
            bool unpaid = count > 0 && economy.PaidShareOf(player) < 1;

            militaryMenuNote.text = count == 0 ? "No units"
                : unpaid ? $"{CountWords(count)}, {Percent(economy.PaidShareOf(player))} paid"
                : CountWords(count);
            militaryMenuNote.EnableInClassList(WarnMenuClass, unpaid);
        }

        /// <summary>What is left of a month's income after the units are paid: "+$5.5B a month".</summary>
        static string Balance(double balance)
        {
            return (balance < 0 ? string.Empty : "+") + CountryFormat.Money(balance) + " a month";
        }

        // ---- The window ----

        void EnsureUnitCards(WorldEconomy economy)
        {
            RuleSet rules = economy.Rules;
            if (unitCardRules == rules) return;
            unitCardRules = rules;

            raiseList.Clear();
            unitCards = new Card[rules.units.Count];
            for (int u = 0; u < unitCards.Length; u++)
            {
                int index = u;
                Card card = NewCard(rules.units[u].name, "Raise", () => session?.Raise(map.SelectedProvince, index));
                card.note.text = rules.units[u].description;
                card.note.EnableInClassList(HiddenClass, string.IsNullOrEmpty(card.note.text));

                unitCards[u] = card;
                raiseList.Add(card.root);
            }
        }

        void ShowMilitaryWindow(WorldEconomy economy, int player)
        {
            EnsureUnitCards(economy);

            Forces forces = economy.Forces;
            RuleSet rules = economy.Rules;
            EconomySettings settings = economy.Settings;

            // What the player has.
            int count = 0, training = 0, onLeave = 0;
            double fullPower = 0;
            unitScratch.Clear();
            foreach (MilitaryUnit unit in forces.Units)
            {
                if (unit.Country != player) continue;

                unitScratch.Add(unit);
                count++;
                if (unit.Status == UnitStatus.Training) training++;
                else fullPower += rules.units[unit.Type].power;
                if (unit.Status == UnitStatus.OnLeave) onLeave++;
            }

            double power = forces.PowerOf(player);
            double upkeep = economy.UpkeepOf(player);
            double paid = economy.PaidShareOf(player);

            line.Clear();
            if (count == 0)
            {
                line.Append("No units");
            }
            else
            {
                line.Append(CountWords(count));
                line.Append(Separator).Append("power ").Append(Strength(power));
                line.Append(Separator).Append(CountryFormat.Money(upkeep)).Append(" a month");
                line.Append(Separator).Append(CountryFormat.Short(forces.MenOf(player))).Append(" men under arms");
            }

            line.Append(Separator).Append(Balance(economy.MonthlyBalanceOf(player))).Append(" after upkeep");
            militarySummary.text = line.ToString();

            line.Clear();
            AppendCapacity(forces, player);
            if (training > 0) line.Append(Separator).Append(training).Append(" training");
            if (onLeave > 0) line.Append(Separator).Append(onLeave).Append(" on leave");
            militaryStatus.text = line.ToString();

            militaryWarning.EnableInClassList(HiddenClass, !(paid < 1));
            if (paid < 1)
            {
                militaryWarning.text = $"Last month the treasury covered {Percent(paid)} of your units' upkeep, and they are losing readiness. Send some on leave or disband them.";
            }

            militaryGauge.Value = fullPower > 0 ? (float)(power / fullPower) : 0f;

            // The list of provinces takes the place of everything else while one is being chosen.
            militaryPicker.EnableInClassList(HiddenClass, !militaryPicking);
            militaryMain.EnableInClassList(HiddenClass, militaryPicking);
            if (militaryPicking)
            {
                FillPicker(raisePick, economy, player);
                return;
            }

            ShowRaiseCards(economy, player);
            ShowRoster(economy, player, count, training, onLeave);
        }

        /// <summary>"Army 3 of 4 · Navy 0 of 2 · Air 0 of 0", added to the line being written.</summary>
        void AppendCapacity(Forces forces, int country)
        {
            line.Append("Army ").Append(forces.CountOf(country, Service.Army)).Append(" of ").Append(Amount(forces.CapacityOf(country, Service.Army)));
            line.Append(Separator).Append("Navy ").Append(forces.CountOf(country, Service.Navy)).Append(" of ").Append(Amount(forces.CapacityOf(country, Service.Navy)));
            line.Append(Separator).Append("Air ").Append(forces.CountOf(country, Service.AirForce)).Append(" of ").Append(Amount(forces.CapacityOf(country, Service.AirForce)));
        }

        /// <summary>Every kind of unit, with what it costs this country and whether it can be raised where the player is looking.</summary>
        void ShowRaiseCards(WorldEconomy economy, int player)
        {
            Forces forces = economy.Forces;
            RuleSet rules = economy.Rules;
            int province = map.SelectedProvince;
            bool mine = CanBuildInSelection();
            bool here = CanRaiseInSelection();

            // Until there is somewhere to raise a unit, choosing where is the thing to do next.
            raiseTitle.text = here ? $"Raise in {map.Data.provinces[province].name}" : "Raise a unit";
            raiseChangeButton.text = here ? "Change province" : "Choose a province";
            raiseChangeButton.EnableInClassList(PrimaryClass, !here);
            raiseHint.EnableInClassList(HiddenClass, here);
            if (!here)
            {
                raiseHint.text = mine
                    ? $"{map.Data.provinces[province].name} is occupied land, and units are raised at home. Choose a province that was yours from the start."
                    : "Choose a province to raise a unit in. A unit is paid for at the start, trains for some months, and then costs its upkeep every month.";
            }

            double leave = Math.Min(1, Math.Max(0, economy.Settings.leaveUpkeep));
            for (int u = 0; u < unitCards.Length; u++)
            {
                Card card = unitCards[u];
                UnitType type = rules.units[u];
                bool known = economy.Research.HasUnlockedUnit(player, u);
                RaiseBlock block = here ? economy.CheckRaise(player, province, u) : RaiseBlock.NotHeld;

                bool noCoast = known && block == RaiseBlock.NeedsCoast;
                bool noRoom = known && block == RaiseBlock.NoCapacity;
                bool button = known && here && !noCoast && !noRoom;

                card.root.EnableInClassList(LockedClass, !known || noCoast || noRoom);
                card.button.EnableInClassList(HiddenClass, !button);
                card.button.SetEnabled(block == RaiseBlock.None);

                card.state.EnableInClassList(HiddenClass, button || (known && !here));
                card.state.text = !known ? "LOCKED" : noCoast ? "NEEDS A COAST" : "NO ROOM";

                double upkeep = economy.UpkeepOfType(player, u);
                card.detail.text = $"Power {Amount(type.power)}{Separator}{CountryFormat.Money(upkeep)} a month{Separator}{CountryFormat.Money(upkeep * leave)} on leave";

                card.meta.EnableInClassList(ShortClass, button && (block == RaiseBlock.CannotAfford || block == RaiseBlock.NoManpower));
                if (!known)
                {
                    int technology = rules.IndexOfTechnology(type.technology);
                    card.meta.text = technology >= 0 ? $"Needs {rules.technologies[technology].name}" : "Needs research";
                }
                else if (noRoom)
                {
                    card.meta.text = $"{ServiceName(type.service)} {forces.CountOf(player, type.service)} of {Amount(forces.CapacityOf(player, type.service))}{Separator}build {BaseName(type.service)} for more";
                }
                else
                {
                    string cost = $"{CountryFormat.Money(economy.RaiseCostOf(player, u))}{Separator}{CountryFormat.Number(type.men)} men{Separator}{Months(type.months)} to train";
                    card.meta.text = button && block == RaiseBlock.NoManpower
                        ? $"{cost}{Separator}only {CountryFormat.Number(economy.ManpowerOf(player))} men free"
                        : cost;
                }
            }
        }

        /// <summary>The player's units, one to a row. Rows are kept and filled in again, so a press is never lost to a month going by.</summary>
        void ShowRoster(WorldEconomy economy, int player, int count, int training, int onLeave)
        {
            Forces forces = economy.Forces;
            if (rosterForces == forces && rosterVersion == forces.Version && rosterPlayer == player && rosterArmed == armedUnit) return;

            // Another country's list starts folded.
            if (rosterPlayer != player) rosterOpen = false;

            rosterForces = forces;
            rosterVersion = forces.Version;
            rosterPlayer = player;
            rosterArmed = armedUnit;

            rosterTitle.text = count > 0 ? $"Your units ({count})" : "Your units";
            rosterNone.EnableInClassList(HiddenClass, count > 0);
            if (count == 0) rosterNone.text = "You have no units yet. Raise one below or beside this list.";
            leaveAllButton.EnableInClassList(HiddenClass, count - training - onLeave < 2);
            recallAllButton.EnableInClassList(HiddenClass, onLeave < 2);

            // A long list is folded to its first few, so that what is under it stays within reach.
            bool folds = count > RosterFold + RosterFoldSlack;
            int shown = folds && !rosterOpen ? RosterFold : count;
            rosterMoreButton.EnableInClassList(HiddenClass, !folds);
            if (folds) rosterMoreButton.text = rosterOpen ? $"Show the first {RosterFold} only" : $"Show all {count} units";

            while (unitRows.Count < shown) unitRows.Add(NewUnitRow());

            RuleSet rules = economy.Rules;
            bool unpaid = economy.PaidShareOf(player) < 1;
            for (int i = 0; i < unitRows.Count; i++)
            {
                UnitRow row = unitRows[i];
                row.unit = i < shown ? unitScratch[i] : null;
                row.root.EnableInClassList(HiddenClass, row.unit == null);
                if (row.unit == null) continue;

                MilitaryUnit unit = row.unit;
                UnitType type = rules.units[unit.Type];
                string where = unit.Province >= 0 && unit.Province < map.Data.provinces.Count ? map.Data.provinces[unit.Province].name : CountryFormat.Missing;
                bool isTraining = unit.Status == UnitStatus.Training;
                bool isOnLeave = unit.Status == UnitStatus.OnLeave;
                bool isShort = unit.Status == UnitStatus.Active && unpaid && unit.Readiness < 1;

                row.name.text = forces.NameOf(unit);
                row.root.EnableInClassList(TrainingRowClass, isTraining);
                row.root.EnableInClassList(LeaveRowClass, isOnLeave);
                row.root.EnableInClassList(ShortRowClass, isShort);

                if (isTraining)
                {
                    row.state.text = "TRAINING";
                    row.meta.text = $"{where}{Separator}ready in {Months(unit.MonthsLeft)}";
                    row.gauge.Value = 1f - unit.MonthsLeft / (float)Math.Max(1, type.months);
                }
                else
                {
                    string ready = Percent(unit.Readiness);
                    row.state.text =
                        isOnLeave ? $"ON LEAVE  {ready}"
                        : unit.Fighting ? $"FIGHTING  {ready}"
                        : unit.IsMarching ? $"MARCHING  {ready}"
                        : isShort ? $"UNPAID  {ready}"
                        : unit.Readiness < 1 ? $"RECOVERING  {ready}"
                        : "READY";

                    // A unit on a front line says which; the rest say where they are and no more.
                    string post = unit.Front != null ? $"{where}, {unit.Front.Name}" : where;
                    row.meta.text = $"{post}{Separator}power {Strength(forces.PowerOf(unit))}{Separator}{CountryFormat.Money(economy.UpkeepOf(unit))} a month";
                    row.gauge.Value = (float)unit.Readiness;
                }

                row.leave.EnableInClassList(HiddenClass, isTraining);
                row.leave.text = isOnLeave ? "Recall" : "Send on leave";

                bool armed = armedUnit == unit.Id;
                row.disband.text = armed ? "Confirm" : "Disband";
                row.disband.EnableInClassList(ArmedClass, armed);
            }
        }

        UnitRow NewUnitRow()
        {
            var row = new UnitRow { root = new VisualElement() };
            row.root.AddToClassList("unit-row");

            var words = new VisualElement();
            words.AddToClassList("unit-row__text");
            row.root.Add(words);

            row.name = new Button(() =>
            {
                if (row.unit != null) SelectAndShowProvince(row.unit.Province);
            }) { focusable = false };
            row.name.AddToClassList("unit-row__name");
            row.meta = RowLabel(string.Empty, "unit-row__meta");
            row.gauge = new Gauge();
            words.Add(row.name);
            words.Add(row.meta);
            words.Add(row.gauge);

            var side = new VisualElement();
            side.AddToClassList("unit-row__side");
            row.root.Add(side);

            row.state = RowLabel(string.Empty, "stamp");
            row.state.AddToClassList("unit-row__state");
            side.Add(row.state);

            var buttons = new VisualElement();
            buttons.AddToClassList("unit-row__buttons");
            side.Add(buttons);

            row.leave = new Button(() =>
            {
                Disarm();
                if (row.unit != null) session?.SetLeave(row.unit, row.unit.Status == UnitStatus.Active);
            }) { focusable = false };
            buttons.Add(row.leave);

            row.disband = new Button(() => PressDisband(row)) { focusable = false };
            buttons.Add(row.disband);

            foreach (Button button in new[] { row.leave, row.disband })
            {
                button.AddToClassList("button");
                button.AddToClassList("button--small");
                button.AddToClassList(QuietClass);
            }

            rosterList.Add(row.root);
            return row;
        }

        /// <summary>Disbanding can't be undone, so it takes two presses: the first asks, the second does it.</summary>
        void PressDisband(UnitRow row)
        {
            if (row.unit == null) return;

            if (armedUnit == row.unit.Id)
            {
                Disarm();
                session?.Disband(row.unit);
                return;
            }

            armedUnit = row.unit.Id;
            economyDirty = true;

            disarming?.Pause();
            disarming = militaryWindow.schedule.Execute(Disarm).StartingIn(DisarmMilliseconds);
        }

        void Disarm()
        {
            disarming?.Pause();
            disarming = null;
            if (armedUnit == 0) return;

            armedUnit = 0;
            economyDirty = true;
        }

        void SetLeaveForAll(bool onLeave)
        {
            Disarm();
            WorldEconomy economy = Economy;
            if (economy == null || !session.HasPlayer) return;

            UnitStatus from = onLeave ? UnitStatus.Active : UnitStatus.OnLeave;
            foreach (MilitaryUnit unit in economy.Forces.Units)
            {
                if (unit.Country == session.PlayerCountry && unit.Status == from) session.SetLeave(unit, onLeave);
            }
        }

        // ---- The selected province and country ----

        /// <summary>The units stationed in the selected province.</summary>
        void ShowProvinceForces(int province, int owner)
        {
            WorldEconomy economy = Economy;
            forcesSection.EnableInClassList(HiddenClass, economy == null);
            if (economy == null) return;

            Forces forces = economy.Forces;
            if (forcesProvince == province && forcesVersion == forces.Version) return;
            forcesProvince = province;
            forcesVersion = forces.Version;

            IReadOnlyList<MilitaryUnit> units = forces.UnitsIn(province);
            forcesList.Clear();
            for (int i = 0; i < units.Count && i < MaxPanelUnits; i++)
            {
                MilitaryUnit unit = units[i];
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("unit-line");
                row.Add(RowLabel(forces.NameOf(unit), "unit-line__name"));

                string state = StateOf(unit, economy.PaidShareOf(unit.Country) < 1);
                row.Add(RowLabel(unit.Country == owner ? state : $"{map.Data[unit.Country].name}{Separator}{state}", "unit-line__state"));
                forcesList.Add(row);
            }

            if (units.Count > MaxPanelUnits) forcesList.Add(RowLabel($"and {units.Count - MaxPanelUnits} more", "section__none"));

            forcesTitle.text = units.Count > 0 ? $"Forces ({units.Count})" : "Forces";
            forcesNone.EnableInClassList(HiddenClass, units.Count > 0);
            layoutDirty = true;
        }

        /// <summary>What a country keeps under arms, and the room its bases have.</summary>
        void ShowCountryForces(WorldEconomy economy, int country)
        {
            Forces forces = economy.Forces;
            int count = forces.CountOf(country);
            militaryValue.text = count == 0
                ? "No units"
                : $"{CountWords(count)}{Separator}power {Strength(forces.PowerOf(country))}{Separator}{CountryFormat.Money(economy.UpkeepOf(country))} a month";

            line.Clear();
            AppendCapacity(forces, country);
            basesValue.text = line.ToString();
        }

        // ---- On the map ----

        /// <summary>Has the counts on the map drawn again if units have come, gone or changed state since they were.</summary>
        void CheckUnitBadges()
        {
            WorldEconomy economy = Economy;
            int version = economy != null ? economy.Forces.Version : -1;
            int player = session != null ? session.PlayerCountry : -1;
            int diplomacy = economy != null ? economy.Diplomacy.Version : -1;
            if (badgeVersion == version && badgePlayer == player && badgeDiplomacy == diplomacy) return;

            badgeVersion = version;
            badgePlayer = player;
            badgeDiplomacy = diplomacy;
            layoutDirty = true;
        }

        /// <summary>
        /// Draws how many units there are in each province in view, or in each country when the map
        /// is too far out to pick provinces. The count goes just under the place's name, or just over it.
        /// Every country keeps an army, so only the ones that matter now are counted: the player's,
        /// their enemies', and the selected country's.
        /// </summary>
        void LayoutUnitBadges(Rect panelRect, float pixelsPerUnit)
        {
            unitPool.Begin();

            WorldEconomy economy = Economy;
            if (economy != null && economy.Forces.Units.Count > 0)
            {
                bool byProvince = map.Style.ShowsProvinces(cameraController.ViewHeight);
                int player = session.PlayerCountry;
                Diplomacy diplomacy = economy.Diplomacy;

                badges.Clear();
                foreach (MilitaryUnit unit in economy.Forces.Units)
                {
                    if (!ShowsOnMap(unit, diplomacy, player)) continue;

                    int key = byProvince ? unit.Province : CountryBadgeKey + unit.Country;
                    badges.TryGetValue(key, out UnitBadge badge);
                    badge.count++;
                    badge.mine |= unit.Country == player;
                    badge.active |= unit.Status == UnitStatus.Active;
                    badge.fighting |= unit.Fighting;
                    badges[key] = badge;
                }

                foreach (KeyValuePair<int, UnitBadge> entry in badges)
                {
                    Vector2 point;
                    float drop;
                    if (entry.Key >= CountryBadgeKey)
                    {
                        int country = entry.Key - CountryBadgeKey;
                        if (country >= labels.Length || labels[country].fitSize <= 0f) continue;

                        point = labels[country].mapPoint;
                        drop = Mathf.Min(labels[country].fitSize * pixelsPerUnit, maxLabelSize) * 0.65f + 12f;
                    }
                    else
                    {
                        if (entry.Key < 0 || entry.Key >= provinceLabels.Length) continue;

                        point = provinceLabels[entry.Key].mapPoint;
                        drop = 20f;
                    }

                    string words = CountWords(entry.Value.count);
                    float width = EstimateWidthEm(words, 1f, 0f) * 11f + 16f;
                    Vector2 name = ToPanel(point);

                    // Under the name if there is room, otherwise over it, otherwise a line further off:
                    // a city or the marker of the selected one is often in the way.
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        float offset = (drop + (attempt >= 2 ? 20f : 0f)) * (attempt % 2 == 0 ? 1f : -1f);
                        var position = new Vector2(name.x, name.y + offset);
                        var rect = new Rect(position.x - width * 0.5f, position.y - 9f, width, 18f);
                        if (!panelRect.Contains(position) || OverlapsPlaced(rect)) continue;

                        placedLabels.Add(rect);
                        unitPool.Show(entry.Key, words, position, 0f, entry.Value.mine, !entry.Value.active, entry.Value.fighting);
                        break;
                    }
                }
            }

            unitPool.End();
        }

        // ---- News ----

        void OnUnitReady(MilitaryUnit unit)
        {
            WorldEconomy economy = Economy;
            if (economy == null || unit == null || unit.Country != session.PlayerCountry) return;

            int province = unit.Province;
            AddNotice($"{economy.Forces.NameOf(unit)} is ready in {map.Data.provinces[province].name}", () => SelectAndShowProvince(province));
        }

        void OnUpkeepShort(int country)
        {
            if (Economy == null || country != session.PlayerCountry) return;

            AddNotice("The treasury can't cover your units' upkeep, and they are losing readiness",
                () => SetWindow(HudWindow.Military), true);
        }

        // ---- Words ----

        /// <summary>"1 unit", "12 units".</summary>
        string CountWords(int count)
        {
            if (count == 1) return "1 unit";
            if (!countWords.TryGetValue(count, out string words))
            {
                words = count.ToString(CultureInfo.InvariantCulture) + " units";
                countWords[count] = words;
            }

            return words;
        }

        /// <summary>A unit's state in a few words: "Ready", "Training, 3 months", "On leave, 25%".</summary>
        /// <param name="unpaid">Whether its country fell short of its upkeep last month.</param>
        static string StateOf(MilitaryUnit unit, bool unpaid)
        {
            switch (unit.Status)
            {
                case UnitStatus.Training: return $"Training, {Months(unit.MonthsLeft)}";
                case UnitStatus.OnLeave: return $"On leave, {Percent(unit.Readiness)}";
                case UnitStatus.Active:
                    return unit.Readiness >= 1 ? "Ready"
                        : unpaid ? $"Unpaid, {Percent(unit.Readiness)}"
                        : $"Recovering, {Percent(unit.Readiness)}";
                default: return "Disbanded";
            }
        }

        static string ServiceName(Service service)
        {
            switch (service)
            {
                case Service.Navy: return "Navy";
                case Service.AirForce: return "Air";
                default: return "Army";
            }
        }

        static string BaseName(Service service)
        {
            switch (service)
            {
                case Service.Navy: return "naval bases";
                case Service.AirForce: return "air bases";
                default: return "army bases";
            }
        }
    }
}
