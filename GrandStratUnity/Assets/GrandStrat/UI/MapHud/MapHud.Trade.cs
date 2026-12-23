using System;
using System.Collections.Generic;
using System.Globalization;
using GrandStrat.Map;
using GrandStrat.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace GrandStrat.UI
{
    // Trade: what the player's country makes and needs of each resource, the routes it buys and
    // sells by, who else has some to spare, and the news of routes cut and shortages. Choosing a
    // resource in the window shows it on the map as well.
    public sealed partial class MapHud
    {
        /// <summary>A country with a hundred customers has a hundred routes; the window lists those that carry most.</summary>
        const int MostRouteRows = 12;
        const int MostSellerRows = 8;
        const string ScarceRowClass = "list-row--short";
        const string ScarceNoteClass = "list-row__note--warn";

        /// <summary>One resource, in the trade window.</summary>
        sealed class ResourceRow
        {
            public int resource;
            public VisualElement root, swatch;
            public Label name, percent, note, flow;
            public Gauge gauge;
        }

        /// <summary>A route the player buys or sells by, or a country they could buy from.</summary>
        sealed class RouteRow
        {
            public TradeRoute route;
            public int country = -1;
            public VisualElement root, swatch;
            public Label name, note;
            public Button act;
        }

        [Header("Trade")]
        [Tooltip("Draws resources and trade routes on the map. Without one the trade window still works, but the map doesn't show what it is about.")]
        [SerializeField] TradeMapView tradeView;

        VisualElement tradeWindow, tradeGate, tradeContent, tradeLists, resourceList, routeList, sellerList, tradeRow, provinceYieldRow;
        VisualElement tradeBar, tradeBarResources;
        Label tradeSummary, tradeStatus, tradeMenuNote, tradeAbout, routesTitle, routesNone, routesMore, sellersTitle, sellersNone;
        Label tradeValue, provinceYieldValue, tradeBarTitle;
        Button tradeAutoButton;

        readonly List<ResourceRow> resourceRows = new List<ResourceRow>();
        readonly List<RouteRow> routeRows = new List<RouteRow>();
        readonly List<RouteRow> sellerRows = new List<RouteRow>();
        readonly List<Button> tradeBarButtons = new List<Button>();
        readonly List<TradeRoute> routeScratch = new List<TradeRoute>();
        readonly List<int> sellerScratch = new List<int>();
        readonly Comparison<TradeRoute> byValue = (a, b) => b.Value.CompareTo(a.Value);
        RuleSet resourceRowRules;   // the rules the rows of resources were made from
        int tradeResource;          // the resource whose routes are listed and shown on the map
        bool tradeOnMap;            // the map goes on showing it with the window closed, under a bar that says so
        int tradeCutPartner = -1, tradeCutFrame = -1;

        bool TradeOpen => openWindow == HudWindow.Trade;

        public void Configure(WorldMapView mapView, MapCameraController controller, MapInputController inputController,
            GameSession gameSession, FrontMapView fronts, TradeMapView trade)
        {
            Configure(mapView, controller, inputController, gameSession, fronts);
            tradeView = trade;
        }

        void BindTrade()
        {
            tradeWindow = root.Q("tradeWindow");
            tradeGate = root.Q("tradeGate");
            tradeContent = root.Q("tradeContent");
            tradeLists = root.Q("tradeLists");
            tradeSummary = root.Q<Label>("tradeSummary");
            tradeStatus = root.Q<Label>("tradeStatus");
            tradeMenuNote = root.Q<Label>("tradeMenuNote");
            tradeAbout = root.Q<Label>("tradeAbout");
            resourceList = root.Q("resourceList");
            routesTitle = root.Q<Label>("routesTitle");
            routesNone = root.Q<Label>("routesNone");
            routesMore = root.Q<Label>("routesMore");
            routeList = root.Q("routeList");
            sellersTitle = root.Q<Label>("sellersTitle");
            sellersNone = root.Q<Label>("sellersNone");
            sellerList = root.Q("sellerList");

            // On the panel of a country, and of a province.
            tradeRow = root.Q("tradeRow");
            tradeValue = root.Q<Label>("tradeValue");
            provinceYieldRow = root.Q("provinceYieldRow");
            provinceYieldValue = root.Q<Label>("provinceYieldValue");

            tradeAutoButton = Press("tradeAutoButton", () =>
            {
                if (session != null && Playing) session.SetAutomaticTrade(!session.AutomaticTrade);
            });

            // The window covers much of the map, so the map can be looked at without it: a bar takes its place.
            tradeBar = root.Q("tradeBar");
            tradeBarTitle = root.Q<Label>("tradeBarTitle");
            tradeBarResources = root.Q("tradeBarResources");
            Press("tradeMapButton", () =>
            {
                if (!Playing) return;
                tradeOnMap = true;
                SetWindow(HudWindow.None);
            });
            Press("tradeBarBackButton", () => SetWindow(HudWindow.Trade));
            Press("tradeBarHideButton", () =>
            {
                tradeOnMap = false;
                ShowTradeOnMap();
            });

            // The lists are new and empty, so what goes in them has to be made again.
            resourceRows.Clear();
            routeRows.Clear();
            sellerRows.Clear();
            tradeBarButtons.Clear();
            resourceRowRules = null;
            tradeOnMap = false;
            ClearTradeView();
        }

        void ListenToTrade()
        {
            if (tradeView == null && map != null) tradeView = map.GetComponent<TradeMapView>();
            if (session == null) return;

            session.TradeRouteClosed += OnTradeRouteClosed;
            session.ShortageBegan += OnShortageBegan;
            session.ShortageEnded += OnShortageEnded;
        }

        void StopListeningToTrade()
        {
            if (session != null)
            {
                session.TradeRouteClosed -= OnTradeRouteClosed;
                session.ShortageBegan -= OnShortageBegan;
                session.ShortageEnded -= OnShortageEnded;
            }

            tradeOnMap = false;
            ClearTradeView();
        }

        void ClearTradeView()
        {
            if (tradeView == null) return;

            tradeView.Resource = -1;
            tradeView.Country = -1;
        }

        /// <summary>
        /// Has the map show the chosen resource and the player's routes for it while the trade
        /// window is open, or after it was closed to look at the map, and shows the bar that says so
        /// in the second case.
        /// </summary>
        void ShowTradeOnMap()
        {
            bool can = Playing && Economy.Trade.Active && drawing == Drawing.None;
            if (!can) tradeOnMap = false;

            bool show = can && (TradeOpen || tradeOnMap);
            if (show) tradeResource = Mathf.Clamp(tradeResource, 0, Economy.Trade.ResourceCount - 1);
            if (tradeView != null)
            {
                tradeView.Resource = show ? tradeResource : -1;
                tradeView.Country = show ? session.PlayerCountry : -1;
            }

            bool bar = show && !TradeOpen;
            if (tradeBar.ClassListContains(HiddenClass) == bar)
            {
                tradeBar.EnableInClassList(HiddenClass, !bar);
                ShowInfoPanel();
                layoutDirty = true;
            }

            if (!bar) return;

            EnsureResourceRows(Economy);
            tradeBarTitle.text = $"{Economy.Rules.resources[tradeResource].name} on the map";
            for (int r = 0; r < tradeBarButtons.Count; r++) SetChosen(tradeBarButtons[r], r == tradeResource);
        }

        /// <summary>The bar lying along the top of the map, if one shows: for a line being drawn, or for trade looked at on the map.</summary>
        VisualElement MapBar()
        {
            if (drawing != Drawing.None) return drawBar;
            return tradeBar != null && !tradeBar.ClassListContains(HiddenClass) ? tradeBar : null;
        }

        // ---- The menu ----

        /// <summary>What trade brings in or costs the player, or what they are short of, on the menu.</summary>
        void ShowPlayerTrade(WorldEconomy economy, int player)
        {
            Trade trade = economy.Trade;
            if (!trade.Active)
            {
                tradeMenuNote.text = "Nothing to trade";
                tradeMenuNote.RemoveFromClassList(WarnMenuClass);
                return;
            }

            string missing = ShortOf(economy, player);
            double balance = trade.BalanceOf(player);
            tradeMenuNote.text = missing != null ? "Short of " + missing
                : balance > 0.5 ? $"Earns {CountryFormat.Money(balance)} a month"
                : balance < -0.5 ? $"Costs {CountryFormat.Money(-balance)} a month"
                : "Nothing bought or sold";
            tradeMenuNote.EnableInClassList(WarnMenuClass, missing != null);
        }

        /// <summary>The resources a country is short of, as words: "oil and metals". Null if it is short of none.</summary>
        string ShortOf(WorldEconomy economy, int country)
        {
            Trade trade = economy.Trade;
            int count = 0;
            for (int r = 0; r < trade.ResourceCount; r++)
            {
                if (trade.IsShort(country, r)) count++;
            }

            if (count == 0) return null;

            line.Clear();
            int written = 0;
            for (int r = 0; r < trade.ResourceCount; r++)
            {
                if (!trade.IsShort(country, r)) continue;

                if (written > 0) line.Append(written == count - 1 ? " and " : ", ");
                line.Append(economy.Rules.resources[r].name.ToLowerInvariant());
                written++;
            }

            return line.ToString();
        }

        // ---- The window ----

        void ShowTradeWindow(WorldEconomy economy, int player)
        {
            Trade trade = economy.Trade;
            tradeSummary.text = $"What {map.Data[player].name} makes, needs, buys and sells";
            tradeLists.EnableInClassList(HiddenClass, !trade.Active);
            tradeAutoButton.EnableInClassList(HiddenClass, !trade.Active);
            if (!trade.Active)
            {
                tradeStatus.text = "This game's rules have no resources, so nobody needs or trades anything.";
                tradeStatus.RemoveFromClassList("window__status-text--alert");
                return;
            }

            EnsureResourceRows(economy);
            tradeResource = Mathf.Clamp(tradeResource, 0, trade.ResourceCount - 1);

            bool automatic = session.AutomaticTrade;
            string missing = ShortOf(economy, player);
            double balance = trade.BalanceOf(player);
            line.Clear();
            if (missing != null) line.Append("Short of ").Append(missing).Append(Separator);
            line.Append(balance > 0.5 ? $"Trade earns {CountryFormat.Money(balance)} a month"
                : balance < -0.5 ? $"Trade costs {CountryFormat.Money(-balance)} a month"
                : "Nothing bought or sold");
            line.Append(Separator).Append(automatic ? "your ministers buy wherever is cheapest" : "you choose who you buy from");
            tradeStatus.text = line.ToString();
            tradeStatus.EnableInClassList("window__status-text--alert", missing != null);
            tradeAutoButton.text = automatic ? "Choose sellers yourself" : "Let ministers buy";

            foreach (ResourceRow row in resourceRows) FillResourceRow(row, economy, player);

            ResourceType chosen = economy.Rules.resources[tradeResource];
            tradeAbout.text = chosen.description;
            ShowRoutes(economy, player, chosen, automatic);
            ShowSellers(economy, player, chosen, automatic);
        }

        void EnsureResourceRows(WorldEconomy economy)
        {
            if (resourceRowRules == economy.Rules && resourceRows.Count == economy.Trade.ResourceCount) return;

            resourceRowRules = economy.Rules;
            resourceList.Clear();
            resourceRows.Clear();
            tradeBarResources.Clear();
            tradeBarButtons.Clear();
            for (int r = 0; r < economy.Trade.ResourceCount; r++)
            {
                ResourceType type = economy.Rules.resources[r];
                resourceRows.Add(NewResourceRow(r, type));

                int resource = r;
                tradeBarButtons.Add(Tool(tradeBarResources, type.name, () =>
                {
                    tradeResource = resource;
                    economyDirty = true;
                }));
            }
        }

        ResourceRow NewResourceRow(int resource, ResourceType type)
        {
            var row = new ResourceRow { resource = resource, root = new VisualElement() };
            row.root.AddToClassList("list-row");

            // The whole row is pressed to choose the resource.
            var main = new Button(() =>
            {
                tradeResource = row.resource;
                economyDirty = true;
            }) { focusable = false };
            main.AddToClassList("list-row__main");
            main.AddToClassList("resource-row");
            row.root.Add(main);

            row.swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            row.swatch.AddToClassList("list-row__swatch");
            row.swatch.AddToClassList("resource-row__swatch");
            row.swatch.style.backgroundColor = (Color)type.color;
            main.Add(row.swatch);

            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("list-row__text");
            main.Add(words);

            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.AddToClassList("resource-row__top");
            words.Add(top);
            row.name = RowLabel(type.name, "list-row__name");
            row.name.AddToClassList("resource-row__name");
            row.percent = RowLabel(string.Empty, "resource-row__percent");
            top.Add(row.name);
            top.Add(row.percent);

            row.gauge = new Gauge();
            row.gauge.AddToClassList("resource-row__gauge");
            row.gauge.style.color = (Color)type.color;
            words.Add(row.gauge);

            row.note = RowLabel(string.Empty, "list-row__note");
            row.flow = RowLabel(string.Empty, "list-row__note");
            words.Add(row.note);
            words.Add(row.flow);

            resourceList.Add(row.root);
            return row;
        }

        void FillResourceRow(ResourceRow row, WorldEconomy economy, int player)
        {
            Trade trade = economy.Trade;
            int r = row.resource;
            ResourceType type = economy.Rules.resources[r];
            double made = trade.ProductionOf(player, r), needed = trade.NeedOf(player, r);
            double bought = trade.ImportsOf(player, r), sold = trade.ExportsOf(player, r), spare = trade.SpareOf(player, r);
            double supply = trade.SupplyOf(player, r);
            bool isShort = trade.IsShort(player, r);

            row.root.EnableInClassList(RowOnClass, r == tradeResource);
            row.root.EnableInClassList(ScarceRowClass, isShort);
            row.percent.text = needed <= 0 ? "None needed" : supply >= 1 ? "All you need" : Percent(supply) + " of what you need";
            row.percent.EnableInClassList("resource-row__percent--warn", isShort);
            row.gauge.Value = needed <= 0 ? 1f : (float)supply;

            row.note.text = $"Makes {Units(made)}{Separator}needs {Units(needed)}";

            // What going short costs, or failing that what is bought and sold.
            if (supply < 1 && needed > 0)
            {
                row.flow.text = ShortageWords(type, supply);
            }
            else
            {
                double price = trade.PriceOf(r);
                row.flow.text = bought > 0.005 ? $"Buys {Units(bought)} a month"
                    : sold > 0.005 ? $"Sells {Units(sold)} a month" + (spare > 0.005 ? $"{Separator}{Units(spare)} unsold" : string.Empty)
                    : spare > 0.005 ? $"{Units(spare)} to spare, and no buyer"
                    : price > 0 ? $"Worth {UnitPrice(price)} each" : string.Empty;
            }

            row.flow.EnableInClassList(ScarceNoteClass, supply < 1 && needed > 0);
        }

        /// <summary>What having only part of a resource costs: "Units can be kept only 78% ready".</summary>
        static string ShortageWords(ResourceType type, double supply)
        {
            double left = Math.Max(0, 1 - Math.Min(1, Math.Max(0, type.penalty)) * (1 - Math.Min(1, Math.Max(0, supply))));
            string lost = Math.Max(1, Math.Round((1 - left) * 100)).ToString("0", CultureInfo.InvariantCulture) + "%";
            switch (type.effect)
            {
                case ShortageEffect.Income: return $"Income is down {lost}";
                case ShortageEffect.Readiness: return $"Units can be kept only {Percent(left)} ready";
                case ShortageEffect.BuildSpeed: return $"Building is {lost} slower";
                default: return $"Research is {lost} slower";
            }
        }

        void ShowRoutes(WorldEconomy economy, int player, ResourceType type, bool automatic)
        {
            Trade trade = economy.Trade;
            routeScratch.Clear();
            foreach (TradeRoute route in trade.Routes)
            {
                if (route.Resource != tradeResource || (route.Importer != player && route.Exporter != player)) continue;

                // A route that carries nothing is the ministers' to keep or drop, unless the player opened it and can close it.
                bool chosen = !automatic && route.Importer == player;
                if (route.Amount > 0.005 || chosen) routeScratch.Add(route);
            }

            routeScratch.Sort(byValue);
            int count = routeScratch.Count, shown = Math.Min(count, MostRouteRows);
            string name = type.name.ToLowerInvariant();
            routesTitle.text = count > 0 ? $"{type.name} routes ({count})" : $"{type.name} routes";

            routesNone.EnableInClassList(HiddenClass, count > 0);
            if (count == 0)
            {
                double needed = trade.NeedOf(player, tradeResource), made = trade.ProductionOf(player, tradeResource);
                routesNone.text = made >= needed
                    ? (made > needed ? $"You make all the {name} you need, and nobody is buying the rest." : $"You make all the {name} you need.")
                    : automatic ? $"Nobody has {name} to sell you. Your ministers will buy as soon as somebody does."
                    : $"You buy {name} from nobody. Open a route with a seller below.";
            }

            routesMore.EnableInClassList(HiddenClass, count <= shown);
            if (count > shown) routesMore.text = $"And {count - shown} smaller routes.";

            while (routeRows.Count < shown) routeRows.Add(NewRouteRow(routeList, false));
            for (int i = 0; i < routeRows.Count; i++)
            {
                RouteRow row = routeRows[i];
                row.route = i < shown ? routeScratch[i] : null;
                row.root.EnableInClassList(HiddenClass, row.route == null);
                if (row.route == null)
                {
                    row.country = -1;
                    continue;
                }

                TradeRoute route = row.route;
                bool buying = route.Importer == player;
                row.country = buying ? route.Exporter : route.Importer;
                CountryDefinition partner = map.Data[row.country];
                row.swatch.style.backgroundColor = map.Style.CountryColor(partner);
                row.name.text = (buying ? "From " : "To ") + partner.name;
                row.note.text = route.Amount > 0.005
                    ? $"{Units(route.Amount)} a month at {UnitPrice(route.Price)}{Separator}{(buying ? "costs" : "earns")} {CountryFormat.Money(route.Value)}"
                    : "Carries nothing: the seller has none to spare, or you need none";

                // Only what the player buys is theirs to stop, and only while they are choosing for themselves.
                row.act.parent.EnableInClassList(HiddenClass, !buying || automatic);
            }
        }

        void ShowSellers(WorldEconomy economy, int player, ResourceType type, bool automatic)
        {
            Trade trade = economy.Trade;
            string name = type.name.ToLowerInvariant();
            sellersTitle.text = $"Who has {name} to spare";

            sellerScratch.Clear();
            if (!automatic) trade.GetSellers(player, tradeResource, sellerScratch);
            int shown = Math.Min(sellerScratch.Count, MostSellerRows);

            sellersNone.EnableInClassList(HiddenClass, shown > 0);
            if (shown == 0)
            {
                sellersNone.text = automatic
                    ? "Your ministers find the sellers. To pick them yourself, press Choose sellers yourself above."
                    : $"Nobody you could buy from has {name} to spare just now.";
            }

            while (sellerRows.Count < shown) sellerRows.Add(NewRouteRow(sellerList, true));
            for (int i = 0; i < sellerRows.Count; i++)
            {
                RouteRow row = sellerRows[i];
                row.country = i < shown ? sellerScratch[i] : -1;
                row.root.EnableInClassList(HiddenClass, row.country < 0);
                if (row.country < 0) continue;

                CountryDefinition seller = map.Data[row.country];
                row.swatch.style.backgroundColor = map.Style.CountryColor(seller);
                row.name.text = seller.name;
                row.note.text = $"{Units(trade.SpareOf(row.country, tradeResource))} to spare at {UnitPrice(trade.PriceBetween(row.country, player, tradeResource))}";
            }
        }

        /// <param name="seller">Whether the row is a country to buy from, rather than a route there already is.</param>
        RouteRow NewRouteRow(VisualElement list, bool seller)
        {
            var row = new RouteRow { root = new VisualElement() };
            row.root.AddToClassList("list-row");

            // Pressing the country goes to it; the button beside it opens or closes the route.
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
            row.act = Tool(side, seller ? "Buy here" : "Stop buying", () =>
            {
                if (session == null || !Playing) return;
                if (seller && row.country >= 0) session.OpenTradeRoute(row.country, tradeResource);
                else if (!seller && row.route != null) session.CloseTradeRoute(row.route);
            });

            list.Add(row.root);
            return row;
        }

        // ---- The panel ----

        /// <summary>What trade brings a country or costs it, and what it sells or is short of, on its panel.</summary>
        void ShowCountryTrade(int country)
        {
            WorldEconomy economy = Economy;
            bool shown = economy != null && economy.Trade.Active && economy.Territory.ProvincesOf(country).Count > 0;
            tradeRow.EnableInClassList(HiddenClass, !shown);
            if (!shown) return;

            Trade trade = economy.Trade;
            double balance = trade.BalanceOf(country);
            string missing = ShortOf(economy, country);
            string money = balance > 0.5 ? $"Earns {CountryFormat.Money(balance)} a month"
                : balance < -0.5 ? $"Costs {CountryFormat.Money(-balance)} a month"
                : "Buys and sells nothing";
            if (missing != null)
            {
                tradeValue.text = $"{money}{Separator}short of {missing}";
                return;
            }

            // What it sells most of, by what it earns.
            int best = -1;
            double most = 0;
            for (int r = 0; r < trade.ResourceCount; r++)
            {
                double earned = trade.ExportsOf(country, r) * trade.PriceOf(r);
                if (earned > most)
                {
                    most = earned;
                    best = r;
                }
            }

            tradeValue.text = best >= 0 ? $"{money}{Separator}sells {economy.Rules.resources[best].name.ToLowerInvariant()}" : money;
        }

        /// <summary>What a province yields each month, on its panel.</summary>
        void ShowProvinceYields(int province)
        {
            WorldEconomy economy = Economy;
            line.Clear();
            if (economy != null && economy.Trade.Active)
            {
                Trade trade = economy.Trade;
                for (int r = 0; r < trade.ResourceCount; r++)
                {
                    double yield = trade.YieldOfProvince(province, r);
                    if (yield < 0.05) continue;

                    if (line.Length > 0) line.Append(Separator);
                    line.Append(economy.Rules.resources[r].name).Append(' ').Append(Units(yield));
                }
            }

            provinceYieldRow.EnableInClassList(HiddenClass, line.Length == 0);
            if (line.Length > 0) provinceYieldValue.text = line.Append(" a month").ToString();
        }

        // ---- News ----

        void OnTradeRouteClosed(TradeRoute route, RouteEnd end)
        {
            if (Economy == null || map.Data == null || !session.HasPlayer || end != RouteEnd.War) return;

            int player = session.PlayerCountry;
            if (route.Importer != player && route.Exporter != player) return;

            // A war ends every route between the two at once, and one line of news says so.
            int partner = route.Importer == player ? route.Exporter : route.Importer;
            if (partner == tradeCutPartner && Time.frameCount == tradeCutFrame) return;

            tradeCutPartner = partner;
            tradeCutFrame = Time.frameCount;
            AddNotice($"The war has ended your trade with {map.Data[partner].name}", () => SetWindow(HudWindow.Trade), true);
        }

        void OnShortageBegan(int country, int resource)
        {
            if (Economy == null || !session.HasPlayer || country != session.PlayerCountry) return;

            ResourceType type = Economy.Rules.resources[resource];
            string cost = ShortageWords(type, Economy.Trade.SupplyOf(country, resource));
            AddNotice($"You are short of {type.name.ToLowerInvariant()}: {char.ToLowerInvariant(cost[0])}{cost.Substring(1)}", () => OpenTradeAt(resource), true);
        }

        void OnShortageEnded(int country, int resource)
        {
            if (Economy == null || !session.HasPlayer || country != session.PlayerCountry) return;

            AddNotice($"You have enough {Economy.Rules.resources[resource].name.ToLowerInvariant()} again", () => OpenTradeAt(resource));
        }

        void OpenTradeAt(int resource)
        {
            tradeResource = resource;
            SetWindow(HudWindow.Trade);
        }

        // ---- Words ----

        /// <summary>An amount of a resource: "1,250", "42", "3.5".</summary>
        static string Units(double amount)
        {
            if (amount < 0.05) return "0";
            return amount.ToString(amount >= 100 ? "#,0" : "0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>What one unit of a resource costs: "$3.41M", "$400K".</summary>
        static string UnitPrice(double millions)
        {
            return millions >= 1
                ? "$" + millions.ToString("0.##", CultureInfo.InvariantCulture) + "M"
                : "$" + (millions * 1000).ToString("0", CultureInfo.InvariantCulture) + "K";
        }
    }
}
