using System;
using System.Globalization;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // The parts of the HUD that show the game in progress: the clock, the player's country, and what
    // countries and provinces are worth. These change as time passes, so they are filled in on their
    // own, without rebuilding the rest of the panel.
    public sealed partial class MapHud
    {
        const string ActiveSpeedClass = "button--on";

        [Header("Game")]
        [Tooltip("The game whose clock and economy are shown. Without one the HUD shows the map's own figures.")]
        [SerializeField] GameSession session;

        VisualElement topBar, observerBlock, playerBlock, playerSwatch, treasuryStat, manpowerStat;
        Label dateLabel, clockNote, playerName, playerTreasury, playerIncome, playerManpower, playerManpowerNote;
        Label treasuryValue, treasuryNote, manpowerValue, manpowerNote;
        Label provincePopulationValue, provincePopulationNote, provinceOutputValue, provinceOutputNote;
        Label provinceIncomeValue, provinceManpowerValue;
        Button pauseButton, playButton;
        readonly Button[] speedButtons = new Button[3];
        bool economyDirty = true;

        WorldEconomy Economy => session != null ? session.Economy : null;

        public void Configure(WorldMapView mapView, MapCameraController controller, MapInputController inputController, GameSession gameSession)
        {
            Configure(mapView, controller, inputController);
            session = gameSession;
        }

        void OnSessionChanged()
        {
            economyDirty = true;
        }

        void BindEconomy()
        {
            topBar = root.Q("topBar");
            dateLabel = root.Q<Label>("dateLabel");
            clockNote = root.Q<Label>("clockNote");
            observerBlock = root.Q("observerBlock");
            playerBlock = root.Q("playerBlock");
            playerSwatch = root.Q("playerSwatch");
            playerName = root.Q<Label>("playerName");
            playerTreasury = root.Q<Label>("playerTreasury");
            playerIncome = root.Q<Label>("playerIncome");
            playerManpower = root.Q<Label>("playerManpower");
            playerManpowerNote = root.Q<Label>("playerManpowerNote");

            treasuryStat = root.Q("treasuryStat");
            treasuryValue = root.Q<Label>("treasuryValue");
            treasuryNote = root.Q<Label>("treasuryNote");
            manpowerStat = root.Q("manpowerStat");
            manpowerValue = root.Q<Label>("manpowerValue");
            manpowerNote = root.Q<Label>("manpowerNote");

            provincePopulationValue = root.Q<Label>("provincePopulationValue");
            provincePopulationNote = root.Q<Label>("provincePopulationNote");
            provinceOutputValue = root.Q<Label>("provinceOutputValue");
            provinceOutputNote = root.Q<Label>("provinceOutputNote");
            provinceIncomeValue = root.Q<Label>("provinceIncomeValue");
            provinceManpowerValue = root.Q<Label>("provinceManpowerValue");

            // None of these may take the keyboard: Space would then press the button as well as pause the game.
            pauseButton = root.Q<Button>("pauseButton");
            pauseButton.focusable = false;
            pauseButton.clicked += () => session?.TogglePause();

            for (int i = 0; i < speedButtons.Length; i++)
            {
                int speed = i + 1;
                speedButtons[i] = root.Q<Button>($"speed{speed}Button");
                speedButtons[i].focusable = false;
                speedButtons[i].clicked += () => session?.SetSpeed(speed);
            }

            Button player = root.Q<Button>("playerButton");
            player.focusable = false;
            player.clicked += () =>
            {
                if (session != null && session.HasPlayer) SelectAndShowCountry(session.PlayerCountry);
            };

            playButton = root.Q<Button>("playButton");
            playButton.focusable = false;
            playButton.clicked += () =>
            {
                if (session == null || map.SelectedCountry < 0) return;
                if (session.PlayerCountry == map.SelectedCountry) session.StopPlaying();
                else session.PlayAs(map.SelectedCountry);
            };
        }

        /// <summary>Fills in everything that changes as the game runs.</summary>
        void ShowEconomy()
        {
            economyDirty = false;
            ShowClock();
            ShowPlayer();
            CheckDrawing();
            ShowMenu();
            ShowWindows();
            CheckUnitBadges();

            WorldMapData data = map.Data;
            if (data == null || shownCountry < 0 || shownCountry >= data.Count) return;

            if (shownProvince >= 0 && shownProvince < data.provinces.Count) ShowProvinceEconomy(shownProvince);
            else ShowCountryEconomy(shownCountry);
        }

        void ShowClock()
        {
            GameClock clock = session != null ? session.Clock : null;
            bool running = clock != null && Economy != null;
            topBar.EnableInClassList(HiddenClass, !running);
            if (!running) return;

            dateLabel.text = clock.Date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            clockNote.text = clock.Paused ? "Paused" : $"{clock.DaysPerSecond.ToString("0.#", CultureInfo.InvariantCulture)} days a second";

            // While the clock is stopped, starting it is the thing to do next.
            pauseButton.text = clock.Paused ? "Resume" : "Pause";
            pauseButton.EnableInClassList(PrimaryClass, clock.Paused);
            for (int i = 0; i < speedButtons.Length; i++)
            {
                speedButtons[i].EnableInClassList(HiddenClass, i >= clock.SpeedCount);
                speedButtons[i].EnableInClassList(ActiveSpeedClass, clock.Speed == i + 1);
            }
        }

        void ShowPlayer()
        {
            WorldEconomy economy = Economy;
            bool playing = economy != null && session.HasPlayer && map.Data != null && session.PlayerCountry < map.Data.Count;
            observerBlock.EnableInClassList(HiddenClass, playing);
            playerBlock.EnableInClassList(HiddenClass, !playing);
            if (!playing) return;

            int player = session.PlayerCountry;
            CountryDefinition country = map.Data[player];
            playerSwatch.style.backgroundColor = map.Style.CountryColor(country);
            playerName.text = country.name;

            playerTreasury.text = CountryFormat.Money(economy.TreasuryOf(player));

            // What is left of a month's income once the units are paid.
            double balance = economy.MonthlyBalanceOf(player);
            playerIncome.text = Balance(balance);
            playerIncome.EnableInClassList(WarnNoteClass, balance < 0);
            playerManpower.text = CountryFormat.Short(economy.ManpowerOf(player));
            playerManpowerNote.text = $"of {CountryFormat.Short(economy.ManpowerCapOf(player))}";
        }

        void ShowCountryEconomy(int index)
        {
            CountryDefinition country = map.Data[index];
            WorldEconomy economy = Economy;
            bool isPlayer = session != null && session.PlayerCountry == index;

            panelStatus.text = isPlayer ? "YOUR COUNTRY" : CountryFormat.Status(country).ToUpperInvariant();
            // Taking a country over is the one thing to do with it, so it is the loudest button on the panel.
            playButton.EnableInClassList(HiddenClass, economy == null || (!isPlayer && !session.CanPlay(index)));
            playButton.text = isPlayer ? "Stop playing" : $"Play as {country.name}";
            playButton.EnableInClassList(PrimaryClass, !isPlayer);
            playButton.EnableInClassList(QuietClass, isPlayer);
            buildButton.AddToClassList(HiddenClass);
            raiseButton.AddToClassList(HiddenClass);
            ShowPanelWar();
            ShowPanelActions();

            // A country is the provinces it holds, so its people and output move with its borders.
            long people = economy != null ? economy.PopulationOf(index) : country.population;
            double output = economy != null ? economy.OutputOf(index) : country.gdpMillionsUsd;

            populationValue.text = CountryFormat.Population(people);
            populationNote.text = people != country.population
                ? $"Was {CountryFormat.Population(country.population)}"
                : people > 0 ? $"{CountryFormat.Number(people)} in {country.populationYear}" : string.Empty;

            gdpValue.text = CountryFormat.Dollars(output * 1e6);
            gdpNote.text = Math.Abs(output - country.gdpMillionsUsd) > 0.5
                ? $"Was {CountryFormat.Dollars(country.gdpMillionsUsd * 1e6)}"
                : output > 0 ? $"{country.gdpYear} estimate" : string.Empty;
            gdpPerPersonValue.text = people > 0 ? CountryFormat.Dollars(Math.Round(output * 1e6 / people)) : CountryFormat.Missing;

            double area = map.Territory.AreaOf(index);
            densityValue.text = area > 0 ? CountryFormat.Density(people / area) : CountryFormat.Missing;

            treasuryStat.EnableInClassList(HiddenClass, economy == null);
            manpowerStat.EnableInClassList(HiddenClass, economy == null);
            ShowCountryInfrastructure(index);
            ShowCountryTrade(index);
            if (economy == null) return;

            treasuryValue.text = CountryFormat.Money(economy.TreasuryOf(index));
            treasuryNote.text = economy.UpkeepOf(index) > 0
                ? $"{Balance(economy.MonthlyBalanceOf(index))} after upkeep"
                : Balance(economy.MonthlyIncomeOf(index));

            long men = economy.ManpowerOf(index), most = economy.ManpowerCapOf(index);
            manpowerValue.text = CountryFormat.Short(men);
            long serving = economy.Forces.MenOf(index);
            manpowerNote.text = most == 0 ? (serving > 0 ? "Every man is serving" : "No people of its own")
                : men < most ? $"Recovering to {CountryFormat.Short(most)}"
                : men > most ? $"Over its limit of {CountryFormat.Short(most)}"
                : serving > 0 ? $"{CountryFormat.Short(serving)} under arms"
                : "At full strength";
        }

        void ShowProvinceEconomy(int index)
        {
            WorldMapData data = map.Data;
            ProvinceDefinition province = data.provinces[index];
            Territory territory = map.Territory;
            WorldEconomy economy = Economy;
            int owner = territory.OwnerOf(index);
            bool occupied = territory.IsOccupied(index);

            // Only the player builds and raises units, and only on their own land; units are raised at home.
            bool mine = economy != null && session.HasPlayer && session.PlayerCountry == owner;
            playButton.AddToClassList(HiddenClass);
            buildButton.EnableInClassList(HiddenClass, !mine);
            raiseButton.EnableInClassList(HiddenClass, !mine || occupied);
            ShowPanelWar();
            ShowPanelActions();

            long ownerPeople = economy != null ? economy.PopulationOf(owner) : data[owner].population;
            provincePopulationValue.text = CountryFormat.Population(province.population);
            provincePopulationNote.text = province.population > 0 && ownerPeople > 0
                ? $"{Share((double)province.population / ownerPeople)} of {data[owner].name}"
                : string.Empty;

            double output = economy != null ? economy.OutputOfProvince(index) : province.gdpMillionsUsd;
            provinceOutputValue.text = CountryFormat.Dollars(output * 1e6);
            provinceOutputNote.text = output > 0 && province.population > 0
                ? $"{CountryFormat.Dollars(Math.Round(output * 1e6 / province.population))} per person"
                : string.Empty;

            ShowProvinceInfrastructure(index);
            ShowProvinceYields(index);
            ShowProvinceForces(index, owner);
            if (economy == null)
            {
                provinceIncomeValue.text = provinceManpowerValue.text = CountryFormat.Missing;
                return;
            }

            EconomySettings settings = economy.Settings;
            string income = $"{CountryFormat.Money(economy.IncomeOfProvince(index) / 12)} a month";
            provinceIncomeValue.text = occupied ? $"{income}  ·  occupied, {Share(settings.occupiedYield)}" : income;
            provinceManpowerValue.text = occupied
                ? "None while occupied"
                : $"{CountryFormat.Number(economy.ManpowerOfProvince(index))} men";
        }
    }
}
