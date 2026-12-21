using System;
using System.Globalization;
using System.Text;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // Research and building: the player's project in the top bar, the window that picks the next one,
    // the window that builds in the selected province, what stands there, and news of what was finished.
    public sealed partial class MapHud
    {
        /// <summary>The windows share a place on the screen, so only one is open at a time.</summary>
        enum HudWindow { None, Research, Build, Military }

        const string DoneClass = "card--done";
        const string ActiveClass = "card--active";
        const string LockedClass = "card--locked";
        const string ShortClass = "card__meta--short";
        const string IdleResearchClass = "top-bar__research--idle";
        const string Separator = "  ·  ";
        const int MaxNotices = 4;
        const long NoticeMilliseconds = 9000;

        /// <summary>One technology in the research window, or one kind of building in the build window.</summary>
        sealed class Card
        {
            public VisualElement root;
            public Label name, meta, detail, note, state;
            public Button button;
        }

        VisualElement researchWindow, buildWindow, noticeList, infrastructureSection, infrastructureList, researchRow, basesRow;
        VisualElement researchCivilList, researchMilitaryList, buildCivilList, buildMilitaryList;
        Label playerResearch, playerResearchNote, researchSummary, researchStatus, buildTitle, buildSummary, buildStatus;
        Label infrastructureTitle, infrastructureNone, infrastructureEffects, infrastructureWork, researchValue, basesValue;
        Button researchButton, buildButton;
        Gauge playerResearchGauge, researchGauge, buildGauge;

        Card[] technologyCards = Array.Empty<Card>();
        Card[] buildingCards = Array.Empty<Card>();
        RuleSet cardRules;      // the rules the cards were made for
        int tagsProvince = -1;  // the province whose buildings are listed in the panel...
        int tagsVersion = -1;   // ...and how things stood when they were listed
        int tagsCount;
        readonly StringBuilder line = new StringBuilder();

        bool ResearchOpen => researchWindow != null && !researchWindow.ClassListContains(HiddenClass);
        bool BuildOpen => buildWindow != null && !buildWindow.ClassListContains(HiddenClass);
        bool Playing => Economy != null && session.HasPlayer;

        string PlayHint => Playing ? "  ·  R for research  ·  B to build  ·  M for military" : string.Empty;

        void BindInfrastructure()
        {
            researchWindow = root.Q("researchWindow");
            researchSummary = root.Q<Label>("researchSummary");
            researchStatus = root.Q<Label>("researchStatus");
            researchCivilList = root.Q("researchCivilList");
            researchMilitaryList = root.Q("researchMilitaryList");

            buildWindow = root.Q("buildWindow");
            buildTitle = root.Q<Label>("buildTitle");
            buildSummary = root.Q<Label>("buildSummary");
            buildStatus = root.Q<Label>("buildStatus");
            buildCivilList = root.Q("buildCivilList");
            buildMilitaryList = root.Q("buildMilitaryList");

            noticeList = root.Q("noticeList");
            playerResearch = root.Q<Label>("playerResearch");
            playerResearchNote = root.Q<Label>("playerResearchNote");

            infrastructureSection = root.Q("infrastructureSection");
            infrastructureTitle = root.Q<Label>("infrastructureTitle");
            infrastructureList = root.Q("infrastructureList");
            infrastructureNone = root.Q<Label>("infrastructureNone");
            infrastructureEffects = root.Q<Label>("infrastructureEffects");
            infrastructureWork = root.Q<Label>("infrastructureWork");
            researchRow = root.Q("researchRow");
            researchValue = root.Q<Label>("researchValue");
            basesRow = root.Q("basesRow");
            basesValue = root.Q<Label>("basesValue");

            // The bars are drawn rather than laid out, so they are made here and put where they belong.
            playerResearchGauge = new Gauge();
            root.Q("researchButtonText").Add(playerResearchGauge);
            researchGauge = new Gauge();
            root.Q("researchStatusBlock").Add(researchGauge);
            buildGauge = new Gauge();
            root.Q("buildStatusBlock").Add(buildGauge);

            researchButton = root.Q<Button>("researchButton");
            researchButton.focusable = false;
            researchButton.clicked += ToggleResearchWindow;

            buildButton = root.Q<Button>("buildButton");
            buildButton.focusable = false;
            buildButton.clicked += ToggleBuildWindow;

            foreach (string close in new[] { "researchCloseButton", "buildCloseButton" })
            {
                Button button = root.Q<Button>(close);
                button.focusable = false;
                button.clicked += CloseWindows;
            }

            // The lists are new and empty, so the cards have to be made again.
            cardRules = null;
            technologyCards = buildingCards = Array.Empty<Card>();
            tagsProvince = tagsVersion = -1;
            if (input != null) input.EscapeTaken = false;
        }

        // ---- Windows ----

        void ToggleResearchWindow()
        {
            SetWindow(!ResearchOpen && Playing ? HudWindow.Research : HudWindow.None);
        }

        void ToggleBuildWindow()
        {
            SetWindow(!BuildOpen && CanBuildInSelection() ? HudWindow.Build : HudWindow.None);
        }

        void CloseWindows()
        {
            SetWindow(HudWindow.None);
        }

        /// <summary>Opens one of the windows in place of whichever is open, or closes them all.</summary>
        void SetWindow(HudWindow window)
        {
            researchWindow.EnableInClassList(HiddenClass, window != HudWindow.Research);
            buildWindow.EnableInClassList(HiddenClass, window != HudWindow.Build);
            militaryWindow.EnableInClassList(HiddenClass, window != HudWindow.Military);
            buildButton.text = window == HudWindow.Build ? "Close" : "Build…";
            if (window != HudWindow.Military) Disarm();

            // While a window is open, Escape closes it and leaves the selection alone.
            if (input != null) input.EscapeTaken = window != HudWindow.None;
            layoutDirty = true;
            ShowWindows();
        }

        /// <summary>Whether the player holds the selected province, and so may build in it.</summary>
        bool CanBuildInSelection()
        {
            return Playing && map.IsBuilt && map.SelectedProvince >= 0 &&
                   map.Territory.OwnerOf(map.SelectedProvince) == session.PlayerCountry;
        }

        void HandleWindowKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || session == null || researchWindow == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame && (ResearchOpen || BuildOpen || MilitaryOpen))
            {
                CloseWindows();
                return;
            }

            if (keyboard.rKey.wasPressedThisFrame) ToggleResearchWindow();
            if (keyboard.bKey.wasPressedThisFrame) ToggleBuildWindow();
            if (keyboard.mKey.wasPressedThisFrame) ToggleMilitaryWindow();
        }

        /// <summary>Fills in whichever window is open, and closes one that no longer has anything to show.</summary>
        void ShowWindows()
        {
            // A window with nothing left to show closes: the player stopped playing, or looked elsewhere.
            if (((ResearchOpen || MilitaryOpen) && !Playing) || (BuildOpen && !CanBuildInSelection()))
            {
                SetWindow(HudWindow.None);
                return;
            }

            WorldEconomy economy = Economy;
            if (economy == null) return;

            EnsureCards(economy);
            if (ResearchOpen) ShowResearchWindow(economy, session.PlayerCountry);
            if (BuildOpen) ShowBuildWindow(economy, session.PlayerCountry, map.SelectedProvince);
            if (MilitaryOpen) ShowMilitaryWindow(economy, session.PlayerCountry);
        }

        /// <summary>Makes a card for every technology and every building. They are made once and then only filled in.</summary>
        void EnsureCards(WorldEconomy economy)
        {
            RuleSet rules = economy.Rules;
            if (cardRules == rules) return;
            cardRules = rules;

            researchCivilList.Clear();
            researchMilitaryList.Clear();
            buildCivilList.Clear();
            buildMilitaryList.Clear();

            technologyCards = new Card[rules.technologies.Count];
            for (int t = 0; t < technologyCards.Length; t++)
            {
                Technology technology = rules.technologies[t];
                int index = t;

                Card card = NewCard(technology.name, "RESEARCH", () => session?.StartResearch(index));
                card.detail.text = technology.description;
                card.note.text = Unlocks(rules, technology);
                card.note.EnableInClassList(HiddenClass, string.IsNullOrEmpty(card.note.text));

                technologyCards[t] = card;
                (technology.branch == Branch.Military ? researchMilitaryList : researchCivilList).Add(card.root);
            }

            buildingCards = new Card[rules.buildings.Count];
            for (int b = 0; b < buildingCards.Length; b++)
            {
                BuildingType type = rules.buildings[b];
                int index = b;

                Card card = NewCard(type.name, "BUILD", () => session?.Build(map.SelectedProvince, index));
                card.note.AddToClassList(HiddenClass);

                buildingCards[b] = card;
                (type.branch == Branch.Military ? buildMilitaryList : buildCivilList).Add(card.root);
            }
        }

        static Card NewCard(string name, string action, Action onClick)
        {
            var card = new Card { root = new VisualElement() };
            card.root.AddToClassList("card");

            var words = new VisualElement();
            words.AddToClassList("card__text");
            card.root.Add(words);

            card.name = RowLabel(name, "card__name");
            card.meta = RowLabel(string.Empty, "card__meta");
            card.detail = RowLabel(string.Empty, "card__detail");
            card.note = RowLabel(string.Empty, "card__detail");
            words.Add(card.name);
            words.Add(card.meta);
            words.Add(card.detail);
            words.Add(card.note);

            var side = new VisualElement();
            side.AddToClassList("card__side");
            card.root.Add(side);

            card.button = new Button(onClick) { text = action, focusable = false };
            card.button.AddToClassList("card__button");
            card.state = RowLabel(string.Empty, "card__state");
            side.Add(card.button);
            side.Add(card.state);
            return card;
        }

        // ---- Research ----

        /// <summary>The player's project, in the top bar.</summary>
        void ShowPlayerResearch(WorldEconomy economy, int player)
        {
            Research research = economy.Research;
            int active = research.ActiveOf(player);
            researchButton.EnableInClassList(IdleResearchClass, active < 0);

            if (active < 0)
            {
                bool everything = research.ResearchedCount(player) >= research.TechnologyCount;
                playerResearch.text = everything ? "Everything researched" : "No project";
                playerResearchNote.text = everything ? string.Empty : "Choose one";
                playerResearchGauge.Value = 0f;
                return;
            }

            double cost = research.CostOf(active), have = research.PointsOf(player);
            playerResearch.text = economy.Rules.technologies[active].name;
            playerResearchNote.text = Percent(have / cost) + Separator + Months(MonthsFor(cost - have, economy.ResearchRateOf(player)));
            playerResearchGauge.Value = (float)(have / cost);
        }

        void ShowResearchWindow(WorldEconomy economy, int player)
        {
            Research research = economy.Research;
            RuleSet rules = economy.Rules;
            double rate = economy.ResearchRateOf(player);
            double have = research.PointsOf(player);
            int active = research.ActiveOf(player);
            int known = research.ResearchedCount(player);

            researchSummary.text = $"{Points(rate)} points a month{Separator}{known} of {research.TechnologyCount} technologies";

            if (active >= 0)
            {
                double cost = research.CostOf(active);
                researchStatus.text = $"Researching {rules.technologies[active].name}{Separator}{Whole(have)} of {Whole(cost)} points{Separator}{Months(MonthsFor(cost - have, rate))} to go";
                researchGauge.Value = (float)(have / cost);
            }
            else
            {
                double most = rate * economy.Settings.researchBankMonths;
                researchStatus.text =
                    known >= research.TechnologyCount ? "Everything has been researched."
                    : have < most ? $"No project: {Whole(have)} points are saved for the next one, and saving stops at {Whole(most)}. Choose a technology."
                    : $"No project: {Whole(have)} points are saved for the next one, and no more will be. Choose a technology.";
                researchGauge.Value = 0f;
            }

            for (int t = 0; t < technologyCards.Length; t++)
            {
                Card card = technologyCards[t];
                Technology technology = rules.technologies[t];
                bool done = research.IsResearched(player, t);
                bool current = active == t;
                int missing = done ? -1 : research.MissingFor(player, t);
                bool open = !done && !current && missing < 0;

                card.root.EnableInClassList(DoneClass, done);
                card.root.EnableInClassList(ActiveClass, current);
                card.root.EnableInClassList(LockedClass, missing >= 0);
                card.button.EnableInClassList(HiddenClass, !open);
                card.state.EnableInClassList(HiddenClass, open);
                card.state.text = done ? "RESEARCHED" : current ? "IN PROGRESS" : "LOCKED";

                double cost = research.CostOf(t);
                string tier = $"Tier {technology.tier}";
                card.meta.text =
                    done ? tier
                    : current ? $"{Whole(have)} of {Whole(cost)} points{Separator}{Months(MonthsFor(cost - have, rate))} to go"
                    : missing >= 0 ? $"{tier}{Separator}{Whole(cost)} points{Separator}needs {rules.technologies[missing].name}"
                    : $"{tier}{Separator}{Whole(cost)} points{Separator}{Months(MonthsFor(cost - have, rate))}";
            }
        }

        static string Unlocks(RuleSet rules, Technology technology)
        {
            var names = new StringBuilder();
            foreach (BuildingType type in rules.buildings)
            {
                if (type.technology != technology.id) continue;
                names.Append(names.Length == 0 ? "Unlocks " : ", ").Append(type.name);
            }

            foreach (UnitType type in rules.units)
            {
                if (type.technology != technology.id) continue;
                names.Append(names.Length == 0 ? "Unlocks " : ", ").Append(type.name);
            }

            return names.ToString();
        }

        // ---- Building ----

        void ShowBuildWindow(WorldEconomy economy, int player, int province)
        {
            Infrastructure infrastructure = economy.Infrastructure;
            RuleSet rules = economy.Rules;
            ProvinceDefinition definition = map.Data.provinces[province];
            double speed = infrastructure.SpeedOf(province);
            int site = infrastructure.BuildingIn(province);

            buildTitle.text = $"BUILD IN {definition.name.ToUpperInvariant()}";

            line.Clear();
            line.Append("Treasury ").Append(CountryFormat.Money(economy.TreasuryOf(player)));
            line.Append(Separator).Append(definition.coastal ? "On the coast" : "Landlocked");
            if (speed > 1) line.Append(Separator).Append("Builds ").Append(Percent(speed - 1)).Append(" faster");
            if (map.Territory.IsOccupied(province)) line.Append(Separator).Append("Occupied");
            buildSummary.text = line.ToString();

            if (site >= 0)
            {
                buildStatus.text = $"Building {LevelName(rules.buildings[site], infrastructure.LevelOf(province, site) + 1)}{Separator}{Percent(infrastructure.ProgressIn(province))}{Separator}{Months(infrastructure.MonthsLeftIn(province))} to go";
                buildGauge.Value = (float)infrastructure.ProgressIn(province);
            }
            else
            {
                buildStatus.text = "Nothing is being built here. A province builds one thing at a time, and it is paid for at the start.";
                buildGauge.Value = 0f;
            }

            for (int b = 0; b < buildingCards.Length; b++)
            {
                Card card = buildingCards[b];
                BuildingType type = rules.buildings[b];
                BuildBlock block = economy.CheckBuild(player, province, b);

                // What can never be built here isn't offered.
                bool offered = block != BuildBlock.NotHeld && block != BuildBlock.NeedsCoast;
                card.root.EnableInClassList(HiddenClass, !offered);
                if (!offered) continue;

                int level = infrastructure.LevelOf(province, b);
                bool done = level >= type.maxLevel;
                bool going = site == b;
                bool locked = !done && !going && block == BuildBlock.NotResearched;
                bool limited = !done && !going && block == BuildBlock.CountryLimit;
                bool button = !done && !going && !locked && !limited;

                card.root.EnableInClassList(DoneClass, done);
                card.root.EnableInClassList(ActiveClass, going);
                card.root.EnableInClassList(LockedClass, locked);

                card.name.text = level > 0 ? LevelName(type, level) : type.name;
                card.detail.text = Effects(type, definition) + (type.countryLimit == 1 ? Separator + "one per country" : string.Empty);

                card.button.EnableInClassList(HiddenClass, !button);
                card.button.text = level > 0 ? "UPGRADE" : "BUILD";
                card.button.SetEnabled(block == BuildBlock.None);

                card.state.EnableInClassList(HiddenClass, button);
                card.state.text =
                    going ? $"BUILDING  {Percent(infrastructure.ProgressIn(province))}"
                    : done ? "COMPLETE"
                    : locked ? "LOCKED"
                    : "LIMIT REACHED";

                card.meta.EnableInClassList(ShortClass, button && block == BuildBlock.CannotAfford);
                if (done)
                {
                    card.meta.text = type.maxLevel > 1 ? $"Level {level} of {type.maxLevel}" : "Built";
                }
                else if (locked)
                {
                    int technology = rules.IndexOfTechnology(type.technology);
                    card.meta.text = technology >= 0 ? $"Needs {rules.technologies[technology].name}" : "Needs research";
                }
                else
                {
                    int months = (int)Math.Ceiling(infrastructure.MonthsOf(province, b) / speed - 1e-9);
                    string step = type.maxLevel > 1 ? $"Level {level + 1} of {type.maxLevel}{Separator}" : string.Empty;
                    card.meta.text = $"{step}{CountryFormat.Money(infrastructure.CostOf(province, b))}{Separator}{Months(months)}";
                }
            }
        }

        /// <summary>What one level of a building does, in a province if one is given.</summary>
        string Effects(BuildingType type, ProvinceDefinition province)
        {
            line.Clear();
            foreach (BuildingEffect effect in type.effects)
            {
                if (line.Length > 0) line.Append(Separator);

                string amount = Amount(effect.amount);
                switch (effect.kind)
                {
                    case EffectKind.Output: line.Append('+').Append(amount).Append("% output"); break;
                    case EffectKind.Manpower: line.Append('+').Append(amount).Append("% manpower"); break;
                    case EffectKind.BuildSpeed: line.Append("builds ").Append(amount).Append("% faster"); break;
                    case EffectKind.Defence: line.Append('+').Append(amount).Append(" defence"); break;
                    case EffectKind.Research: line.Append('+').Append(amount).Append(" research"); break;
                    case EffectKind.ResearchPerOutput:
                        if (province != null) line.Append(Gain(effect.amount * province.gdpMillionsUsd / Infrastructure.OutputPerResearchPoint)).Append(" research");
                        else line.Append("research by output");
                        break;
                    case EffectKind.ArmyCapacity: line.Append('+').Append(amount).Append(" army capacity"); break;
                    case EffectKind.NavalCapacity: line.Append('+').Append(amount).Append(" naval capacity"); break;
                    case EffectKind.AirCapacity: line.Append('+').Append(amount).Append(" air capacity"); break;
                }
            }

            return line.ToString();
        }

        // ---- The selected province and country ----

        /// <summary>What stands in the selected province, what is going up, and the way in to building more.</summary>
        void ShowProvinceInfrastructure(int province, int owner)
        {
            WorldEconomy economy = Economy;
            infrastructureSection.EnableInClassList(HiddenClass, economy == null);
            if (economy == null) return;

            Infrastructure infrastructure = economy.Infrastructure;
            RuleSet rules = economy.Rules;

            if (tagsProvince != province || tagsVersion != infrastructure.Version)
            {
                tagsProvince = province;
                tagsVersion = infrastructure.Version;
                tagsCount = 0;

                infrastructureList.Clear();
                for (int b = 0; b < rules.buildings.Count; b++)
                {
                    int level = infrastructure.LevelOf(province, b);
                    if (level == 0) continue;

                    BuildingType type = rules.buildings[b];
                    Label tag = RowLabel(LevelName(type, level), "tag");
                    if (type.branch == Branch.Military) tag.AddToClassList("tag--military");
                    infrastructureList.Add(tag);
                    tagsCount++;
                }

                infrastructureTitle.text = tagsCount > 0 ? $"INFRASTRUCTURE{Separator}{tagsCount}" : "INFRASTRUCTURE";
                layoutDirty = true;
            }

            int site = infrastructure.BuildingIn(province);
            infrastructureNone.EnableInClassList(HiddenClass, tagsCount > 0 || site >= 0);

            string effects = tagsCount > 0 ? ProvinceEffects(economy, province) : string.Empty;
            infrastructureEffects.text = effects;
            infrastructureEffects.EnableInClassList(HiddenClass, effects.Length == 0);

            infrastructureWork.EnableInClassList(HiddenClass, site < 0);
            if (site >= 0)
            {
                infrastructureWork.text = $"Building {LevelName(rules.buildings[site], infrastructure.LevelOf(province, site) + 1)}{Separator}{Percent(infrastructure.ProgressIn(province))}{Separator}{Months(infrastructure.MonthsLeftIn(province))} to go";
            }

            // Only the player builds, and only on land they hold.
            bool mine = session.HasPlayer && session.PlayerCountry == owner;
            buildButton.EnableInClassList(HiddenClass, !mine);
        }

        /// <summary>What everything standing in a province adds up to.</summary>
        string ProvinceEffects(WorldEconomy economy, int province)
        {
            Infrastructure infrastructure = economy.Infrastructure;
            line.Clear();

            void Add(double amount, string before, string after)
            {
                if (!(amount > 0)) return;
                if (line.Length > 0) line.Append(Separator);
                line.Append(before).Append(Amount(amount)).Append(after);
            }

            Add(infrastructure.EffectOfProvince(EffectKind.Output, province), "+", "% output");
            Add(infrastructure.EffectOfProvince(EffectKind.Manpower, province), "+", "% manpower");
            Add(infrastructure.EffectOfProvince(EffectKind.BuildSpeed, province), "builds ", "% faster");

            double research = economy.ResearchOfProvince(province);
            if (research > 0)
            {
                if (line.Length > 0) line.Append(Separator);
                line.Append(Gain(research)).Append(" research");
            }

            Add(infrastructure.EffectOfProvince(EffectKind.Defence, province), "+", " defence");
            Add(infrastructure.EffectOfProvince(EffectKind.ArmyCapacity, province), "+", " army capacity");
            Add(infrastructure.EffectOfProvince(EffectKind.NavalCapacity, province), "+", " naval capacity");
            Add(infrastructure.EffectOfProvince(EffectKind.AirCapacity, province), "+", " air capacity");
            return line.ToString();
        }

        /// <summary>How fast the selected country researches, the forces it keeps, and how many its bases have room for.</summary>
        void ShowCountryInfrastructure(int country)
        {
            WorldEconomy economy = Economy;
            researchRow.EnableInClassList(HiddenClass, economy == null);
            militaryRow.EnableInClassList(HiddenClass, economy == null);
            basesRow.EnableInClassList(HiddenClass, economy == null);
            if (economy == null) return;

            Research research = economy.Research;
            researchValue.text = $"{Points(economy.ResearchRateOf(country))} a month{Separator}{research.ResearchedCount(country)} of {research.TechnologyCount} known";
            ShowCountryForces(economy, country);
        }

        // ---- News ----

        void OnResearchCompleted(int country, int technology)
        {
            WorldEconomy economy = Economy;
            if (economy == null || country != session.PlayerCountry) return;

            Research research = economy.Research;
            bool everything = research.ResearchedCount(country) >= research.TechnologyCount;
            string name = economy.Rules.technologies[technology].name;
            AddNotice(everything ? $"{name} researched: that is everything" : $"{name} researched: choose the next project",
                () => SetWindow(Playing ? HudWindow.Research : HudWindow.None));
        }

        void OnBuildingCompleted(int province, int building)
        {
            WorldEconomy economy = Economy;
            if (economy == null || !session.HasPlayer || map.Territory.OwnerOf(province) != session.PlayerCountry) return;

            BuildingType type = economy.Rules.buildings[building];
            string name = LevelName(type, economy.Infrastructure.LevelOf(province, building));
            AddNotice($"{name} finished in {map.Data.provinces[province].name}", () => SelectAndShowProvince(province));
        }

        /// <summary>Shows a line of news for a few seconds. Clicking it goes to whatever it is about.</summary>
        /// <param name="warning">Whether the news is bad.</param>
        void AddNotice(string message, Action onClick, bool warning = false)
        {
            if (noticeList == null || noticeList.panel == null) return;

            var notice = new Button { text = message, focusable = false };
            notice.AddToClassList("notice");
            if (warning) notice.AddToClassList("notice--warn");
            notice.clicked += () =>
            {
                notice.RemoveFromHierarchy();
                onClick();
            };

            noticeList.Add(notice);
            while (noticeList.childCount > MaxNotices) noticeList.RemoveAt(0);
            notice.schedule.Execute(notice.RemoveFromHierarchy).StartingIn(NoticeMilliseconds);
        }

        // ---- Words ----

        /// <summary>A building's name with its level, where it has more than one: "Rail network II".</summary>
        static string LevelName(BuildingType type, int level)
        {
            return type.maxLevel > 1 ? $"{type.name} {Roman(level)}" : type.name;
        }

        static string Roman(int number)
        {
            switch (number)
            {
                case 1: return "I";
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                case 5: return "V";
                default: return number.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>How many months it takes to make some research points, or -1 if it never will.</summary>
        static int MonthsFor(double points, double rate)
        {
            if (points <= 0) return 0;
            if (!(rate > 0)) return -1;
            return (int)Math.Min(100000, Math.Ceiling(points / rate - 1e-9));
        }

        static string Months(int months)
        {
            if (months < 0) return "never";
            if (months == 0) return "at once";
            if (months == 1) return "1 month";
            if (months < 36) return $"{months} months";
            return $"{Math.Round(months / 12.0).ToString("0", CultureInfo.InvariantCulture)} years";
        }

        /// <summary>A share that is on its way to complete, rounded down so that it reads 100% only when it is.</summary>
        static string Percent(double fraction)
        {
            double percent = Math.Floor(Math.Max(0, fraction) * 100 + 1e-6);
            return percent.ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        static string Whole(double value)
        {
            return Math.Floor(Math.Max(0, value) + 1e-6).ToString("#,0", CultureInfo.InvariantCulture);
        }

        /// <summary>A number from the rules: whole where it is whole.</summary>
        static string Amount(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Research points, with as many decimals as the size of the number calls for.</summary>
        static string Points(double value)
        {
            if (value > 0 && value < 0.005) return "under 0.01";
            return value.ToString(value >= 100 ? "#,0" : value >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Research points something adds: "+1.88", or "under 0.01" where it is next to nothing.</summary>
        static string Gain(double value)
        {
            return value > 0 && value < 0.005 ? Points(value) : "+" + Points(value);
        }
    }
}
