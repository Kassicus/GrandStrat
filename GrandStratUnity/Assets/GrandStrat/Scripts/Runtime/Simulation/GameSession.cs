using System;
using System.Collections.Generic;
using GrandStrat.Map;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GrandStrat.Simulation
{
    /// <summary>
    /// The game in progress: the calendar, the economy that runs on it, and which country the player
    /// has taken. Until the player takes one they are an observer, and every country simply banks its
    /// income, trades for what it is short of and saves its research. Only the player builds,
    /// researches, raises units and declares war. A country the player goes to war with fights back
    /// on its own.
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

        [Header("Trade")]
        [Tooltip("Gives the world its resources, which countries then need and trade. Without it nobody needs anything.")]
        [SerializeField] bool resources = true;

        [Header("War")]
        [Tooltip("Gives every country the army it would have had before the game began. Without it only the player has units.")]
        [SerializeField] bool standingArmies = true;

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

        /// <summary>Raised when a war begins: the country that declared it, then the one it was declared on.</summary>
        public event Action<int, int> WarDeclared;

        /// <summary>Raised when two countries make peace.</summary>
        public event Action<int, int> PeaceMade;

        /// <summary>Raised when a province is taken in battle: the province, who held it, who holds it now, and the front that took it.</summary>
        public event Action<int, int, int, Front> ProvinceTaken;

        /// <summary>Raised with a unit that was destroyed when its province fell, and that province.</summary>
        public event Action<MilitaryUnit, int> UnitLost;

        /// <summary>Raised with a front that was advancing to a line when the whole line is its country's.</summary>
        public event Action<Front> LineReached;

        /// <summary>Raised with a front that was advancing to a line when it can get no nearer to it.</summary>
        public event Action<Front> FrontStalled;

        /// <summary>Raised when a country loses its last province: the country, and who took it.</summary>
        public event Action<int, int> CountryDefeated;

        /// <summary>Raised with a trade route that has ended, and why.</summary>
        public event Action<TradeRoute, RouteEnd> TradeRouteClosed;

        /// <summary>Raised with a country and a resource in the month the country first has less of it than it needs.</summary>
        public event Action<int, int> ShortageBegan;

        /// <summary>Raised with a country and a resource in the month the country has enough of it again.</summary>
        public event Action<int, int> ShortageEnded;

        public void Configure(WorldMapView mapView, GameRules gameRules = null)
        {
            map = mapView;
            rules = gameRules;
        }

        /// <summary>
        /// Whether a country can be taken over: there is such a country, and it still holds land.
        /// One that has lost its last province in a war is gone.
        /// </summary>
        public bool CanPlay(int country)
        {
            if (map == null || map.Data == null || country < 0 || country >= map.Data.Count) return false;
            return Economy == null || Economy.Territory.ProvincesOf(country).Count > 0;
        }

        /// <summary>Puts the player in charge of a country. Returns false if it cannot be played.</summary>
        public bool PlayAs(int country)
        {
            if (!CanPlay(country)) return false;

            LeaveTradeToMinisters();
            PlayerCountry = country;
            if (Economy != null) Economy.PlayerCountry = country;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Goes back to watching.</summary>
        public void StopPlaying()
        {
            if (PlayerCountry < 0) return;

            LeaveTradeToMinisters();
            PlayerCountry = -1;
            if (Economy != null) Economy.PlayerCountry = -1;
            Changed?.Invoke();
        }

        /// <summary>A country nobody plays any more has its ministers buy for it again.</summary>
        void LeaveTradeToMinisters()
        {
            if (Economy != null && HasPlayer) Economy.Trade.SetAutomatic(PlayerCountry, true);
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

        // ---- War ----

        /// <summary>Whether the player's country is at war with a country.</summary>
        public bool AtWarWith(int country) => Economy != null && HasPlayer && Economy.Diplomacy.AtWar(PlayerCountry, country);

        /// <summary>Has the player's country declare war on another that still holds land.</summary>
        public bool DeclareWar(int country)
        {
            if (Economy == null || !HasPlayer || country < 0 || country >= Economy.Territory.CountryCount) return false;
            if (Economy.Territory.ProvincesOf(country).Count == 0) return false;
            return Economy.Diplomacy.DeclareWar(PlayerCountry, country);
        }

        /// <summary>Ends the player's war with a country. Everybody keeps what they hold.</summary>
        public bool MakePeace(int country)
        {
            return Economy != null && HasPlayer && Economy.Diplomacy.MakePeace(PlayerCountry, country);
        }

        /// <summary>
        /// Makes a front for the player along a line of provinces, and sends every army unit that is
        /// ready and on no front to it.
        /// </summary>
        /// <returns>The new front, or null if none of the line is the player's land.</returns>
        public Front DrawFront(IReadOnlyList<int> line)
        {
            if (Economy == null || !HasPlayer) return null;

            Front front = Economy.Fronts.Create(PlayerCountry, line);
            if (front == null) return null;

            Economy.Fronts.AssignIdle(front);
            Changed?.Invoke();
            return front;
        }

        /// <summary>Moves one of the player's fronts to a new line.</summary>
        public bool RedrawFront(Front front, IReadOnlyList<int> line)
        {
            return IsPlayers(front) && Told(Economy.Fronts.Redraw(front, line));
        }

        /// <summary>Breaks up one of the player's fronts. Its units stay where they are.</summary>
        public bool DissolveFront(Front front)
        {
            return IsPlayers(front) && Told(Economy.Fronts.Dissolve(front));
        }

        /// <summary>Tells one of the player's fronts to hold, to advance, or to advance to a line of provinces.</summary>
        public bool SetFrontOrder(Front front, FrontOrder order, IReadOnlyList<int> objective = null)
        {
            return IsPlayers(front) && Told(Economy.Fronts.SetOrder(front, order, objective));
        }

        /// <summary>Sends every army unit of the player's that is ready and on no front to this one.</summary>
        public int AddIdleUnitsTo(Front front)
        {
            if (!IsPlayers(front)) return 0;

            int added = Economy.Fronts.AssignIdle(front);
            if (added > 0) Changed?.Invoke();
            return added;
        }

        /// <summary>Sends one more unit to a front: the first of the player's army units that is ready and on no front.</summary>
        public bool AddUnitTo(Front front)
        {
            if (!IsPlayers(front)) return false;

            foreach (MilitaryUnit unit in Economy.Forces.Units)
            {
                if (unit.Country == PlayerCountry && unit.Front == null && Economy.Fronts.Assign(unit, front)) return Told(true);
            }

            return false;
        }

        /// <summary>Takes a unit off a front: one that isn't fighting, if there is one. It stays where it stands.</summary>
        public bool RemoveUnitFrom(Front front)
        {
            if (!IsPlayers(front) || front.Units.Count == 0) return false;

            MilitaryUnit pick = null;
            foreach (MilitaryUnit unit in front.Units)
            {
                if (pick == null || (pick.Fighting && !unit.Fighting) || (pick.Fighting == unit.Fighting && unit.Id > pick.Id)) pick = unit;
            }

            return Told(Economy.Fronts.Assign(pick, null));
        }

        /// <summary>How many of the player's army units are ready and on no front.</summary>
        public int IdleArmyUnits()
        {
            if (Economy == null || !HasPlayer) return 0;

            int idle = 0;
            foreach (MilitaryUnit unit in Economy.Forces.Units)
            {
                if (unit.Country == PlayerCountry && unit.Front == null && unit.Status == UnitStatus.Active && Economy.Forces.IsArmy(unit)) idle++;
            }

            return idle;
        }

        // ---- Trade ----

        /// <summary>
        /// Whether the player's ministers buy what the country is short of wherever it is cheapest.
        /// They do until told otherwise; with it off, the player opens and closes the routes.
        /// </summary>
        public bool AutomaticTrade => Economy == null || !HasPlayer || Economy.Trade.IsAutomatic(PlayerCountry);

        public void SetAutomaticTrade(bool automatic)
        {
            if (Economy == null || !HasPlayer || Economy.Trade.IsAutomatic(PlayerCountry) == automatic) return;

            Economy.Trade.SetAutomatic(PlayerCountry, automatic);
            Economy.SettleTrade();
        }

        /// <summary>Has the player's country start buying a resource from another. What the route carries shows at once; it is paid for from the next month.</summary>
        /// <returns>The route, or null if it couldn't be opened.</returns>
        public TradeRoute OpenTradeRoute(int exporter, int resource)
        {
            if (Economy == null || !HasPlayer) return null;

            TradeRoute route = Economy.Trade.Open(exporter, PlayerCountry, resource);
            if (route != null) Economy.SettleTrade();
            return route;
        }

        /// <summary>Has the player's country stop buying by a route. Others decide for themselves what they buy from the player.</summary>
        public bool CloseTradeRoute(TradeRoute route)
        {
            if (Economy == null || !HasPlayer || route == null || route.Importer != PlayerCountry) return false;
            if (!Economy.Trade.Close(route)) return false;

            Economy.SettleTrade();
            return true;
        }

        bool IsPlayers(Front front) => Economy != null && HasPlayer && front != null && !front.IsDissolved && front.Country == PlayerCountry;

        bool Told(bool done)
        {
            if (done) Changed?.Invoke();
            return done;
        }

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

            RuleSet ruleSet = rules != null ? rules.Rules : DefaultRules.Create();
            ResourceMap yields = null;
            if (resources)
            {
                var problems = new List<string>();
                yields = ResourceMap.Create(ruleSet, map.Data.provinces, map.Data.countries, problems);
                foreach (string problem in problems) Debug.LogWarning(problem, this);
            }

            Economy = new WorldEconomy(map.Data.provinces, map.Territory, economy, ruleSet, yields);
            Economy.Changed += OnEconomyChanged;
            Economy.Research.Completed += OnResearchCompleted;
            Economy.Infrastructure.Completed += OnBuildingCompleted;
            Economy.Forces.Ready += OnUnitReady;
            Economy.UpkeepShort += OnUpkeepShort;
            Economy.Diplomacy.WarDeclared += OnWarDeclared;
            Economy.Diplomacy.PeaceMade += OnPeaceMade;
            Economy.Fronts.ProvinceTaken += OnProvinceTaken;
            Economy.Fronts.UnitLost += OnUnitLost;
            Economy.Fronts.LineReached += OnLineReached;
            Economy.Fronts.Stalled += OnFrontStalled;
            Economy.Fronts.CountryDefeated += OnCountryDefeated;
            Economy.Trade.RouteClosed += OnTradeRouteClosed;
            Economy.Trade.ShortageBegan += OnShortageBegan;
            Economy.Trade.ShortageEnded += OnShortageEnded;
            if (PlayerCountry >= map.Data.Count) PlayerCountry = -1;
            Economy.PlayerCountry = PlayerCountry;

            // The world's first routes, then its armies, which are paid for out of what trade leaves
            // and need fuel of their own, and then the routes again.
            Economy.SettleTrade();
            if (standingArmies && Economy.MusterStandingArmies() > 0) Economy.SettleTrade();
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
            Economy.Diplomacy.WarDeclared -= OnWarDeclared;
            Economy.Diplomacy.PeaceMade -= OnPeaceMade;
            Economy.Fronts.ProvinceTaken -= OnProvinceTaken;
            Economy.Fronts.UnitLost -= OnUnitLost;
            Economy.Fronts.LineReached -= OnLineReached;
            Economy.Fronts.Stalled -= OnFrontStalled;
            Economy.Fronts.CountryDefeated -= OnCountryDefeated;
            Economy.Trade.RouteClosed -= OnTradeRouteClosed;
            Economy.Trade.ShortageBegan -= OnShortageBegan;
            Economy.Trade.ShortageEnded -= OnShortageEnded;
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
            Economy?.AdvanceDay();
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

        void OnWarDeclared(int attacker, int defender)
        {
            WarDeclared?.Invoke(attacker, defender);
            Changed?.Invoke();
        }

        void OnPeaceMade(int a, int b)
        {
            PeaceMade?.Invoke(a, b);
            Changed?.Invoke();
        }

        void OnProvinceTaken(int province, int from, int to, Front front)
        {
            ProvinceTaken?.Invoke(province, from, to, front);
        }

        void OnUnitLost(MilitaryUnit unit, int province)
        {
            UnitLost?.Invoke(unit, province);
        }

        void OnTradeRouteClosed(TradeRoute route, RouteEnd end)
        {
            TradeRouteClosed?.Invoke(route, end);
        }

        void OnShortageBegan(int country, int resource)
        {
            ShortageBegan?.Invoke(country, resource);
        }

        void OnShortageEnded(int country, int resource)
        {
            ShortageEnded?.Invoke(country, resource);
        }

        void OnLineReached(Front front)
        {
            LineReached?.Invoke(front);
        }

        void OnFrontStalled(Front front)
        {
            FrontStalled?.Invoke(front);
        }

        void OnCountryDefeated(int country, int by)
        {
            CountryDefeated?.Invoke(country, by);

            // A player whose country is gone goes back to watching.
            if (country == PlayerCountry) StopPlaying();
            else Changed?.Invoke();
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
