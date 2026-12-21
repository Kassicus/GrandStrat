using System;
using GrandStrat.Map;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The game in progress: the calendar, the economy that runs on it, and which country the player
    /// has taken. Until the player takes one they are an observer, and every country simply banks its
    /// income and saves its research. Only the player builds, researches and raises units.
    /// </summary>
    [DefaultExecutionOrder(-50)] // before the HUD, so it shows this frame's figures
    [DisallowMultipleComponent]
    public sealed class GameSession : MonoBehaviour
    {
        [SerializeField] WorldMapView map;

        [Header("Calendar")]
        [SerializeField] int startYear = 2026;
        [SerializeField, Range(1, 12)] int startMonth = 1;
        [SerializeField, Range(1, 31)] int startDay = 1;
        [Tooltip("How many days pass in a second at each speed, slowest first.")]
        [SerializeField] float[] daysPerSecond = { 2f, 8f, 30f };
        [Tooltip("Space pauses and resumes, and the number keys pick a speed.")]
        [SerializeField] bool keyboardShortcuts = true;

        [Header("Economy")]
        [SerializeField] EconomySettings economy = new EconomySettings();
        [Tooltip("What can be researched, built and raised. The game's own rules are used when this is empty.")]
        [SerializeField] GameRules rules;

        /// <summary>The calendar. Null until the component is enabled in a running game.</summary>
        public GameClock Clock { get; private set; }

        /// <summary>The economy. Null until the map is built.</summary>
        public WorldEconomy Economy { get; private set; }

        /// <summary>Index of the country the player has taken, or -1 while they are only watching.</summary>
        public int PlayerCountry { get; private set; } = -1;

        public bool HasPlayer => PlayerCountry >= 0;

        /// <summary>Raised when anything a HUD might show has changed: the date, the speed, a treasury, the player.</summary>
        public event Action Changed;

        /// <summary>Raised with a country and a technology when the country finishes researching it.</summary>
        public event Action<int, int> ResearchCompleted;

        /// <summary>Raised with a province and a building when the building is finished.</summary>
        public event Action<int, int> BuildingCompleted;

        /// <summary>Raised with a unit when it finishes training.</summary>
        public event Action<MilitaryUnit> UnitReady;

        /// <summary>Raised with a country in the month it first can't pay its units in full.</summary>
        public event Action<int> UpkeepShort;

        public void Configure(WorldMapView mapView, GameRules gameRules = null)
        {
            map = mapView;
            rules = gameRules;
        }

        /// <summary>Puts the player in charge of a country. Returns false if there is no such country.</summary>
        public bool PlayAs(int country)
        {
            if (map == null || map.Data == null || country < 0 || country >= map.Data.Count) return false;

            PlayerCountry = country;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Goes back to watching.</summary>
        public void StopPlaying()
        {
            if (PlayerCountry < 0) return;

            PlayerCountry = -1;
            Changed?.Invoke();
        }

        public void TogglePause()
        {
            if (Clock == null) return;

            Clock.Paused = !Clock.Paused;
            Changed?.Invoke();
        }

        /// <summary>Picks a speed, from 1 (slowest) up.</summary>
        public void SetSpeed(int speed)
        {
            if (Clock == null) return;

            Clock.Speed = speed;
            Changed?.Invoke();
        }

        /// <summary>Has the player's country pay for the next level of a building in a province it holds.</summary>
        public bool Build(int province, int building)
        {
            return Economy != null && Economy.TryBuild(PlayerCountry, province, building);
        }

        /// <summary>Sets the player's country to research a technology, in place of whatever it was working on.</summary>
        public bool StartResearch(int technology)
        {
            return Economy != null && Economy.TryResearch(PlayerCountry, technology);
        }

        /// <summary>Has the player's country pay for a unit and start training it in a province it owns.</summary>
        /// <returns>The new unit, or null if it couldn't be raised.</returns>
        public MilitaryUnit Raise(int province, int unitType)
        {
            return Economy != null && HasPlayer ? Economy.TryRaise(PlayerCountry, province, unitType) : null;
        }

        /// <summary>Sends one of the player's units on leave, or calls it back.</summary>
        public bool SetLeave(MilitaryUnit unit, bool onLeave)
        {
            return IsPlayers(unit) && Economy.SetLeave(unit, onLeave);
        }

        /// <summary>Breaks up one of the player's units for good.</summary>
        public bool Disband(MilitaryUnit unit)
        {
            return IsPlayers(unit) && Economy.Disband(unit);
        }

        bool IsPlayers(MilitaryUnit unit) => Economy != null && HasPlayer && unit != null && unit.Country == PlayerCountry;

        void OnEnable()
        {
            Clock = new GameClock(StartDate(), Speeds());
            Clock.DayPassed += OnDayPassed;
            Clock.MonthPassed += OnMonthPassed;
            if (map != null) map.OwnerChanged += OnOwnerChanged;
        }

        void OnDisable()
        {
            if (map != null) map.OwnerChanged -= OnOwnerChanged;
            EndEconomy();
            Clock = null;
        }

        void OnValidate()
        {
            // The rates may have been changed in the Inspector mid-game.
            Economy?.Refresh();
        }

        void Update()
        {
            if (Clock == null || map == null || !map.IsBuilt) return;

            // The map makes a new record of who holds what whenever it is rebuilt.
            if (Economy == null || Economy.Territory != map.Territory) StartEconomy();

            if (keyboardShortcuts) HandleKeyboard();
            Clock.Advance(Time.unscaledDeltaTime);
        }

        void StartEconomy()
        {
            EndEconomy();

            Economy = new WorldEconomy(map.Data.provinces, map.Territory, economy, rules != null ? rules.Rules : null);
            Economy.Changed += OnEconomyChanged;
            Economy.Research.Completed += OnResearchCompleted;
            Economy.Infrastructure.Completed += OnBuildingCompleted;
            Economy.Forces.Ready += OnUnitReady;
            Economy.UpkeepShort += OnUpkeepShort;
            if (PlayerCountry >= map.Data.Count) PlayerCountry = -1;
            Changed?.Invoke();
        }

        void EndEconomy()
        {
            if (Economy == null) return;

            Economy.Changed -= OnEconomyChanged;
            Economy.Research.Completed -= OnResearchCompleted;
            Economy.Infrastructure.Completed -= OnBuildingCompleted;
            Economy.Forces.Ready -= OnUnitReady;
            Economy.UpkeepShort -= OnUpkeepShort;
            Economy.Dispose();
            Economy = null;
        }

        void HandleKeyboard()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.spaceKey.wasPressedThisFrame) TogglePause();
            if (keyboard.digit1Key.wasPressedThisFrame) SetSpeed(1);
            if (keyboard.digit2Key.wasPressedThisFrame) SetSpeed(2);
            if (keyboard.digit3Key.wasPressedThisFrame) SetSpeed(3);
        }

        void OnDayPassed(DateTime date)
        {
            Changed?.Invoke();
        }

        void OnMonthPassed(DateTime date)
        {
            Economy?.AdvanceMonth();
        }

        void OnEconomyChanged()
        {
            Changed?.Invoke();
        }

        void OnResearchCompleted(int country, int technology)
        {
            ResearchCompleted?.Invoke(country, technology);
        }

        void OnBuildingCompleted(int province, int building)
        {
            BuildingCompleted?.Invoke(province, building);
        }

        void OnUnitReady(MilitaryUnit unit)
        {
            UnitReady?.Invoke(unit);
        }

        void OnUpkeepShort(int country)
        {
            UpkeepShort?.Invoke(country);
        }

        void OnOwnerChanged(int province, int previous, int current)
        {
            Changed?.Invoke();
        }

        DateTime StartDate()
        {
            int year = Mathf.Clamp(startYear, 1, 9999);
            int month = Mathf.Clamp(startMonth, 1, 12);
            int day = Mathf.Clamp(startDay, 1, DateTime.DaysInMonth(year, month));
            return new DateTime(year, month, day);
        }

        float[] Speeds()
        {
            float[] speeds = daysPerSecond != null ? Array.FindAll(daysPerSecond, rate => rate > 0f) : null;
            return speeds != null && speeds.Length > 0 ? speeds : new[] { 2f, 8f, 30f };
        }
    }
}
