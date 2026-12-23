# GrandStrat

A grand strategy game in the making. The goal is a strategy game that blends Hearts of Iron, Age of History and Ages of Conflict with the AI-assisted gameplay of Pax Historia.

What is in place so far:

- **The map** the game will be played on: 242 countries and territories, divided into 3,472 provinces, with 4,471 cities. Click a country, a province or a city to see basic facts about it. Provinces can change hands, and the countries on the map redraw themselves when they do.
- **A simple economy** on top of it. Every province has people and an output. A calendar runs, each country banks income from the provinces it holds and keeps a pool of manpower, and you can take charge of a country.
- **Research and infrastructure.** A country researches technologies, and each one unlocks things to build in its provinces: civil ones such as rail networks, data centers and a space center, and military ones such as army bases, naval bases and air bases.
- **Military units.** A country raises divisions, squadrons and air wings in its provinces. A unit is paid for at the start, takes men from the manpower pool, trains for some months, and then costs upkeep every month. It can be sent on leave, which cuts the upkeep and lets its readiness run down.
- **War and front lines.** Every country starts with a standing army. You declare war, draw a front line across your provinces with the mouse, and tell it to hold, to advance, or to advance to a line you draw on the enemy's land. Your army spreads along the line, fights battles day by day, and takes provinces. The countries you don't play man their own borders and attack where nobody stands against them.
- **Resources and trade.** Provinces yield grain, oil, metals and rare earths. A country needs some of each every month, buys what it lacks from countries with some to spare, and pays for it. Going short costs it income, unit readiness, building speed or research. A war ends the trade between the two sides.

## Running it

1. Open the `GrandStratUnity/` folder with Unity 6000.7.1f1.
2. Open the scene `Assets/GrandStrat/Scenes/WorldMap.unity`.
3. Press Play.

## Playing it

Everything you can do has a button on the screen. Nothing needs the keyboard.

| Part of the screen | What is there |
| --- | --- |
| Top bar | The date, **Pause** / **Resume**, and the speeds **1×**, **2×** and **3×**. Beside them is **Choose a country** while you are watching, or the country you play with its treasury and manpower once you have one. Click the country to go to it |
| Menu, on the left | **Countries**, **Research**, **Build**, **Trade**, **Military**, **War** and **Help**. Each opens a window beside the menu, and a second click closes it. The line under each name says how things stand: what is being researched, how many sites are building, how many units you have, whom you are at war with |
| Countries window | Every country, in order of economy, people or name, for the whole world or one region. Click a country to see it on the map, and **Play** beside it to take charge of it. **Stop playing** hands it back. The window opens by itself when the game starts |
| Research window | The technologies, with a **Research** button on each one you can start |
| Build window | Your provinces, richest first. **Build here** chooses one, and then each building has a **Build** or **Upgrade** button. **Change province** goes back to the list |
| Trade window | The four resources: what you make and need of each, what you buy or sell, and what going short is costing you. Click one to list its routes, biggest first. **Choose sellers yourself** takes buying out of your ministers' hands: each route you buy by then has **Stop buying**, and each country with some to spare has **Buy here**. **Let ministers buy** hands it back. **Show on the map** closes the window and leaves the resource on the map |
| Bar along the top, while trade is on the map | Which resource is shown, a button for each of the four, **Back to Trade** and **Hide** |
| Military window | Your units, each with **Send on leave** or **Recall**, and **Disband**, which asks you to confirm. With two or more there is **Send all on leave** and **Recall all**. A list of more than eight shows its first six, with **Show all** under them. To add one, **Choose a province** and press **Raise** beside a kind of unit. Click a unit's name to go to its province |
| War window | Your front lines, whom you are at war with, and your neighbours. **Draw a front line** starts one. Each front line has its orders, **Hold**, **Advance** and **Advance to a line**, a **−** and **+** to take units off it or put spare ones on, **−5** and **+5** beside them once your army has ten units, **Redraw** and **Dissolve**. Click a front line's name to go to it. A neighbour has **Declare war**, which asks you to confirm, and an enemy has **Make peace** |
| Bar along the top, while you draw | What you are drawing, how many provinces are in it so far, and **Create front line** (or **Move it here**, or **Advance to it**), **Undo** and **Cancel** |
| Help window | How to start, and every control |
| Panel, on the right | What you clicked on the map. **Locate** centres the map on it and × closes it. A country has **Play as**; a province has **Build here** and **Raise a unit here** when you can, which open those windows for that province. Another country, or a province of one, has **Declare war** or **Make peace** |
| Notices, under the menu | What has just finished, news from the fighting (provinces taken and lost, units lost, a line reached), trade ended by a war, and a shortage beginning or ending. Click one to go to it |
| Bottom right | **−**, **+** and **Whole map** |

Research, Build, Trade, Military and War need a country. Until you have one, each of them says so and offers **Choose a country**.

On the map:

| Input | What it does |
| --- | --- |
| Drag with any mouse button | Pan the map |
| Scroll wheel | Zoom in and out |
| Click the map from far out | Select a country and open its panel |
| Click the map from close in | Select a province and open its panel |
| Click a city's dot | Select the province the city is in |
| Click a country, province or city named in the panel | Jump to it |
| Click on the sea | Clear the selection |
| While drawing a line: drag with the left button | Add the provinces you cross to the line. The right and middle buttons still pan |

The keys are shortcuts for the same things:

| Key | Same as |
| --- | --- |
| `C` `R` `B` `T` `M` `X` `H` | Countries, Research, Build, Trade, Military, War and Help in the menu. Each menu button shows its key |
| `Esc` | Close the open window. With none open, clear the selection. While drawing a line, give it up |
| `Enter` | While drawing a line, finish it |
| `Space` | Pause / Resume. The game starts paused |
| `1` `2` `3` | The speeds: 2, 8 or 30 days a second |
| `=` and `-` | Zoom in and out |
| `W` `A` `S` `D` or the arrow keys | Pan the map |
| `F` | Locate |

Provinces appear, and take over from countries as what a click selects, once you zoom in to about the size of a continent. Cities appear in four steps as you zoom: world cities first, then capitals and cities of a million or more, then large cities, then the rest. Capitals have a gold dot.

### Size on screen

The display is laid out once and scaled to fit, so its text stays readable on a small window, a laptop and a 4K monitor. It is never given less room than 1120 × 630 of its own units, and never more than 1440 units of height: a smaller window shrinks it, a taller screen enlarges it.

Where there is less room it rearranges itself. Under 1760 units wide a window stacks its two columns into one. Under 1400, an open window takes the place of the panel on the right, which comes back when the window closes. The map allows for all of this: going to a country or province frames it in the part of the map that nothing covers.

To make everything larger or smaller, change **Hud Size** on the `HUD` object in the scene, from 0.5 to 2.

The map wraps around east to west, so you can keep panning across the Pacific.

## The economy

The game starts on 1 January 2026, paused, with you watching. Until you take a country you are an observer, and every country simply banks its income.

| Rule | How it works | Setting |
| --- | --- | --- |
| Income | Each month a country banks a twelfth of 3% of the yearly output of the provinces it holds. | `budgetShare` |
| Occupied land | A province held by a country other than the one it started in pays half, and gives no manpower. | `occupiedYield` |
| Manpower | A country can call on 1.5% of the people in the provinces that are its own. The pool starts full. | `manpowerShare` |
| Recovery | Manpower that has been spent comes back over 24 months. A pool that is over its limit, after losing land, is kept but does not grow. | `manpowerRecoveryMonths` |
| Starting money | A country begins with a year of income in its treasury. | `startingTreasuryMonths` |

The settings are on the `Game` object in the scene, under **Economy**. Every month a country pays the upkeep of its units, described under Military units below, and pays for the resources it buys, or is paid for those it sells, described under Resources and trade. The figure beside the treasury in the top bar is the month's income after both.

A country's population and GDP on its panel are those of the provinces it holds, so they move with its borders. When they differ from where the country started, the panel shows the starting figure beside them.

## Research

Every country makes research points each month and spends them on one technology at a time. A technology is finished when its cost is covered, and what is left over goes to the next one.

| Rule | How it works | Setting |
| --- | --- | --- |
| Research each month | 1 point, plus half the square root of the output reaching the country in billions of dollars, plus what its universities, data centers and space center add. France, at $2,716 billion, makes 1 + ½ × √2,716 ≈ 27. Big economies research faster, but not in proportion. | `researchBase`, `researchPerRootBillion` |
| Occupied land | Counts at half towards research, as it does towards income. | `occupiedYield` |
| No project | Points are saved for the next project, up to a year's worth. Changing project costs nothing: the points move with you. | `researchBankMonths` |
| Head start | A country begins with what it would have researched in three years, taken in the order the technologies are listed. The United States starts with nine of the twelve, France with six, Burundi with none. | `headStartMonths` |

| Technology | Tier | Points | Needs | Unlocks |
| --- | --- | --- | --- | --- |
| Modern Logistics | 1 | 100 | | Rail network, Commercial port |
| Grid Modernisation | 1 | 100 | | Power grid |
| Field Engineering | 1 | 100 | | Fortifications |
| Naval Engineering | 1 | 100 | | Naval base |
| Military Aviation | 2 | 250 | Field Engineering | Air base |
| Industrial Automation | 2 | 250 | Grid Modernisation | Industrial zone |
| Digital Networks | 2 | 250 | Grid Modernisation | Data center |
| Rocketry | 3 | 600 | Military Aviation | Missile battery |
| Carrier Aviation | 3 | 600 | Naval Engineering, Military Aviation | Carrier dock |
| Advanced Reactors | 3 | 600 | Industrial Automation | Nuclear plant |
| High-Speed Rail | 3 | 600 | Modern Logistics, Industrial Automation | High-speed line |
| Orbital Launch | 4 | 1,200 | Rocketry, Digital Networks | Space center |

Only the country you play chooses projects and builds. The others keep what they started with for now.

## Infrastructure

Buildings are how a province is developed. They are bought from the treasury in the Build window.

- A building is **paid for at the start** and does nothing until it is finished.
- A province builds **one thing at a time**.
- Most buildings have **levels**. Each level costs and takes as much again as the first: level 2 costs twice the first level and takes twice as long.
- The price is a fixed sum plus a share of the province's starting output, so a building that raises output pays back at the same rate in a rich province as in a poor one.
- Buildings **stay with the land** and work for whoever holds it. An occupier may build. What was still being built when a province changes hands is lost, and not paid back.
- Roads and railways make everything after them in the province **build faster**.

| Civil building | Needs | Each level gives | Levels | Cost of the first level | Months |
| --- | --- | --- | --- | --- | --- |
| Road network | | +3% output, builds 10% faster | 2 | $20M + 0.5% of output | 6 |
| University | | Research: 0.5 a month for each $100B of the province's output | 2 | $100M + 0.8% | 12 |
| Mines and wells | | +20% of every resource the province yields | 3 | $150M + 0.2% | 9 |
| Rail network | Modern Logistics | +5% output, builds 20% faster | 2 | $300M + 1.2% | 18 |
| Commercial port | Modern Logistics, a coast | +6% output | 2 | $200M + 1% | 12 |
| Power grid | Grid Modernisation | +6% output | 2 | 1.2% | 9 |
| Industrial zone | Industrial Automation | +10% output | 3 | 2% | 12 |
| Data center | Digital Networks | Research: 1 a month for each $100B of output, and +2% output | 3 | $1B + 1% | 12 |
| Nuclear plant | Advanced Reactors | +12% output | 1 | $6B + 1.5% | 30 |
| High-speed line | High-Speed Rail | +8% output, builds 30% faster | 1 | $2B + 2% | 24 |
| Space center | Orbital Launch | +25 research a month. One per country | 1 | $15B | 36 |

| Military building | Needs | Each level gives | Levels | Cost of the first level | Months |
| --- | --- | --- | --- | --- | --- |
| Army base | | +2 army capacity, +10% manpower from the province | 2 | $400M | 9 |
| Fortifications | Field Engineering | +1 defence | 3 | $300M + 0.2% | 9 |
| Naval base | Naval Engineering, a coast | +4 naval capacity | 2 | $3B | 18 |
| Air base | Military Aviation | +3 air capacity | 2 | $2B | 12 |
| Missile battery | Rocketry | +2 defence | 1 | $2.5B | 12 |
| Carrier dock | Carrier Aviation, a coast | +6 naval capacity, +2 air capacity | 1 | $8B | 30 |

Output, manpower, research and build speed take effect today, and capacity is the room a country has for units. **Defence** makes a province harder to take: each point adds a quarter to what defends it, so three levels of fortifications make its defenders worth three quarters as much again.

The technologies, buildings and units are data, in `Settings/GameRules.asset`. Select it to change a cost, add a building, a technology or a kind of unit. The asset checks itself and warns in the Console about anything that does not add up, such as a building that needs a technology that is not there. **Reset to the game's own rules** in its context menu puts back the lists in this file.

## Resources and trade

There are four resources. Each one feeds one part of a country, and a country that has less than it needs loses part of that.

| Resource | A country needs, each month | Price at the start | With none of it |
| --- | --- | --- | --- |
| Grain | 1 for every million people | $400K | Income is down 30% |
| Oil | 0.05 for every $1B of yearly output, and 0.1 for every $1M a month its units' equipment costs to run | $3M | Units can be kept only 25% ready |
| Metals | 0.03 for every $1B of output | $2M | Building is 60% slower |
| Rare earths | 0.01 for every $1B of output | $6M | Research is 50% slower |

A country with half of what it needs loses half as much. It counts as short, and the menu and a notice say so, below 95%.

**Where it comes from.** Every province yields a fixed amount of each resource a month. The world as a whole starts with a little more than it needs: a tenth more grain, metals and rare earths, and a quarter more oil than its people and industry use, most of which its armies burn. Most grain is grown where people live. The rest, and nearly all the oil, metals and rare earths, is in the countries known for them: oil in the Gulf, Russia and North America, metals in Australia, China and Brazil, rare earths mostly in China. A province held by an occupier yields half. **Mines and wells** raise what a province yields by 20% a level.

**Trade.** Each month a country that makes less than it needs buys the rest from countries that make more than they need, and pays them from its treasury. A seller always keeps what it needs itself.

- A **route** is a standing arrangement: one country buys one resource from another. Routes are opened and dropped by each country's ministers, who buy from the cheapest seller they can reach. A route that has carried nothing for 3 months is dropped.
- The **price** is the world price plus shipping: 4% for every 1,000 km between the two countries' richest provinces. So countries buy from their neighbours first.
- The **world price** rises when the world makes less than it did at the start, as it does when oilfields are occupied, and falls when it makes more. It stays between half and four times the starting price.
- When there is **not enough to go round**, the buyers share it: nobody is left with nothing while others have all they want. A country with an empty treasury buys only what it can pay for.
- **War** ends every route between the two sides at once, and they open none while it lasts. The buyer's ministers look for other sellers the next month.

You can take buying into your own hands with **Choose sellers yourself** in the Trade window. Your country then buys only by the routes you keep or open, and none are dropped for you. Selling is not yours to refuse: any country at peace with you may buy what you have to spare.

While the Trade window is open, or after **Show on the map**, the map shows the resource you picked. The provinces it comes from are tinted in its colour, more strongly where there is most, and the rest of the land is dimmed. Bright curved lines are the routes you buy by, and paler ones those you sell by. A country with very many customers shows its 60 biggest.

A country's panel has a **Trade** line with what trade earns or costs it and what it sells or is short of. A province's panel has **Yields**.

The settings are with the economy's on the `Game` object, under the heading **Trade**: `shippingPer10000Km`, `priceElasticity`, `lowestPrice`, `highestPrice` and `idleRouteMonths`. The resources themselves, with their needs, prices and where they are found, are in `GameRules.asset`. Unticking **Resources** on the `Game` object starts a game without any.

What there is not, yet: embargoes and blockades, routes that can be cut at sea, and stockpiles. A country can't refuse a buyer, and nothing is stored from one month to the next.

## Military units

A unit is raised in a province, from the Military window. The province has to be one the country started with and still holds: units are raised at home, not on occupied land. A naval unit needs a province with a coast.

| Unit | Needs | Men | Equipment to raise | Equipment a month | Months to train | Power |
| --- | --- | --- | --- | --- | --- | --- |
| Infantry division | | 10,000 | $20M | $0.5M | 4 | 10 |
| Mechanised division | Field Engineering | 10,000 | $400M | $6M | 6 | 22 |
| Armoured division | Industrial Automation | 10,000 | $1.5B | $20M | 9 | 40 |
| Naval squadron | Naval Engineering, a coast | 3,000 | $2.5B | $25M | 12 | 30 |
| Carrier group | Carrier Aviation, a coast | 7,000 | $12B | $110M | 24 | 110 |
| Air wing | Military Aviation | 2,000 | $2B | $30M | 9 | 35 |

Equipment costs the same everywhere. Men do not: a soldier is paid three times the output per head of his country. That is about $10,100 a month in France, $16,300 in the United States and $65 in Burundi.

| Rule | How it works | Setting |
| --- | --- | --- |
| Cost to raise | The equipment, plus the men's pay for the months they train. It is paid at the start, and the men leave the manpower pool. An infantry division costs France $425M and Burundi $22.6M. | `soldierPay` |
| Training | A unit in training has no power and costs no upkeep: its training is already paid for. When it is done the unit is ready, at full readiness. | |
| Upkeep | Each month, after income, a country pays for every trained unit: its equipment, plus its men's pay. An infantry division costs France $102M a month. | `soldierPay` |
| Room | A country can keep 4 army units, and 1.5 more for the square root of its own people in millions: 5 for Luxembourg, 9 for Belgium, 16 for France, 31 for the United States, 60 for China. The root keeps the largest armies within reach of the rest: four times the people is twice the room. People in provinces a country occupies do not count, and a country that loses its own land loses the room. Army bases add 2 a level on top. Naval and air units need naval bases, air bases or a carrier dock: without one a country can keep none. A unit in training takes its place from the day it is raised. | `armyCapacity`, `armyCapacityPerRootMillion` |
| Readiness | A unit's power is its type's power times its readiness. Readiness moves towards where it should be once a month: up by 10 points, down by 15. It never falls below 10%. | `readinessGain`, `readinessLoss`, `lowestReadiness` |
| Leave | A unit on leave costs 30% of its upkeep, and its readiness runs down to 25%. Recalling it puts the upkeep back at once. The readiness takes months to return. | `leaveUpkeep`, `leaveReadiness` |
| Short of money | A country that cannot cover its upkeep pays what it has, and the units get that share: with 60% paid, readiness falls towards 60%. A notice says so in the month it starts. | |
| Disbanding | The men go back to the manpower pool. The money does not come back. | |
| Manpower | Men under arms count against the pool's limit, so they are not replaced while they serve. | |

Every country starts the game with a standing army: the strongest it has room for and can keep on half its income. It takes whichever kind of unit it knows adds up to the most power within its room, that money and its men, and spends what is left over on something cheaper. A large country fills its room: the United States starts with 31 armoured divisions, China with 60, France with 16. A smaller one runs out of money first: Belgium has room for 9 and starts with 5 mechanised divisions. Luxembourg has not the men for one. There are about 1,290 units in the world on the first day.

The army starts spread over the country: one unit to a province, the most populous first, and round the provinces again if there are more units than provinces. After that, only the country you play raises units.

A unit stays where it was raised until it is put on a front line, described next.

On the map, a small count ("3 units") by a province's name shows where units are, or by a country's name when you are zoomed out. A dark one means nothing there is ready to fight: everything is in training or on leave. One edged in red is in a battle. The map shows your own units, those of the countries you are at war with, and those of the country you have selected. While you are only watching, it shows the units of every country at war.

## War and front lines

War is run from the War window. Only you declare wars. The countries you don't play never start one, with you or with each other, and always accept peace. Peace leaves every province with whoever holds it.

### Drawing a front line

1. Press **Draw a front line**. The windows make way for a bar along the top, and the map is yours to draw on.
2. Hold the left mouse button and drag across your own provinces. Every province you cross joins the line and lights up. If you move fast and skip one, the gap is filled in along the shortest way through your land. You can lift the button and drag again to add more.
3. **Undo** takes back the last drag. **Cancel** gives the line up.
4. Press **Create front line**. Your spare army units go to it at once.

A front line is a set of your provinces. It takes its name from the province in the middle of it. A country can have as many as it likes.

| Rule | How it works | Setting |
| --- | --- | --- |
| Who holds a line | Army units only. Naval squadrons and air wings take no part yet. A unit is on one front line or on none. | |
| Places on the line | The units spread out along it, more of them where more enemy provinces touch it. | |
| Marching | A unit walks to its place through its own country, 250 km a day, and never takes less than a day from one province to the next. It does not attack until it is there. | `marchKmPerDay` |
| A lost province | Comes off the line, and the line falls back to the provinces behind it. A line with no land left is dissolved. | |

### Orders

| Order | What the front line does |
| --- | --- |
| **Hold** | Attacks nothing. Its units defend the provinces they stand in. |
| **Advance** | Attacks every enemy province beside it, for as long as there is one. The line moves forward with the border as provinces fall. |
| **Advance to a line** | You draw the line to reach, across the enemy's provinces, the same way you drew the front. The front attacks only what brings it nearer to that line, and goes over to holding once it has all of it. If it can get no nearer, it holds where it stands and tells you. This order needs a war. |

**Redraw** moves a front line to other provinces of yours and keeps its units. **Dissolve** breaks it up and leaves the units where they stand.

### Battles

A battle is fought over one province, a day at a time, between the units attacking it and what defends it.

| Rule | How it works | Setting |
| --- | --- | --- |
| Attack | The power of every unit attacking the province that day. A unit attacks one province beside its own. | |
| Defence | The power of the holder's army units standing in the province, plus 3 for the province itself, raised by a quarter for each point of defence its fortifications give. | `provinceGarrison`, `defencePerPoint` |
| Ground | Each day the attack takes a share of the province: a quarter of it with nothing against it, nothing at all when the two sides are even, and less than nothing when the defence is the stronger. At a whole province, it falls. Ground that is not attacked for a day is won back at the same rate. | `advanceRate` |
| Wear | A day against an equal enemy costs every unit in the battle 2 points of readiness. The stronger side loses less and the weaker more. | `battleWear` |
| Too worn to attack | A unit under 30% readiness defends but does not attack. Readiness comes back month by month, as it always has. | `attackReadiness` |
| Men | Readiness lost in battle is men lost: 30% of a unit's men for the whole of its readiness. They come out of the country's manpower. | `casualtyShare` |
| A province falls | It goes to the country that brought the most power. That country's strongest unit there moves in, and the province joins its front line. | |
| Its defenders | Fall back to a province beside it that their country still holds. With nowhere to go, they are lost. | |
| A country with no land left | Is beaten: its units and front lines are gone, and its wars are over. If it was yours, you go back to watching. A country that holds nothing cannot be taken over. | |

Occupied land pays half and gives no manpower, as under The economy above.

### The other countries

A country you don't play, once it is at war, keeps one front line along the whole of its border with its enemies and puts every army unit it has on it. Once a week it decides: it attacks when its front is at least 1.25 times as strong as the army units standing just across its line, and holds when it isn't. So a border you leave empty is walked into, however large your army is elsewhere, and a line you hold with enough on it is left alone.

If you stop playing a country, the front lines you drew for it are broken up and it runs its war this way from then on.

### On the map

| What you see | What it is |
| --- | --- |
| A red border | The border between you and a country you are at war with. While you are only watching, every border at war |
| A pale band with a pale edge, and a name | One of your front lines. Pointing at it in the War window picks it out |
| A blue band | The provinces a front line has been told to advance to |
| A red wash on a province | A battle is being fought over it |
| White | The line you are drawing |

## In code

`GameSession` (on the `Game` object) owns the calendar and the economy, and knows which country the player has taken. `WorldEconomy`, `Research`, `Infrastructure`, `Forces`, `Diplomacy`, `Fronts` and `WarAi` are plain C# with no Unity dependencies beyond the map data, so the rules are covered by unit tests.

```csharp
GameSession session = ...;
WorldMapView map = ...;
WorldEconomy economy = session.Economy;
int france = session.PlayerCountry;

double money = economy.TreasuryOf(france);        // in millions of US dollars
long men = economy.ManpowerOf(france);

// Research and building, for the country the player has taken.
RuleSet rules = economy.Rules;
session.StartResearch(rules.IndexOfTechnology("rocketry"));

int province = map.Data.IndexOfProvince("FRA-5274");   // Bouches-du-Rhône
int navalBase = rules.IndexOfBuilding("navalbase");
BuildBlock inTheWay = economy.CheckBuild(france, province, navalBase);   // None, NeedsCoast, NotResearched, CannotAfford...
if (inTheWay == BuildBlock.None) session.Build(province, navalBase);

// Units, for the country the player has taken.
int infantry = rules.IndexOfUnit("infantry");
double toRaise = economy.RaiseCostOf(france, infantry);       // equipment and the pay of the men in training
double aMonth = economy.UpkeepOfType(france, infantry);
RaiseBlock stopped = economy.CheckRaise(france, province, infantry);   // None, Occupied, NeedsCoast, NoCapacity, NoManpower...
MilitaryUnit division = session.Raise(province, infantry);    // null if it could not be raised

if (division != null)
{
    session.SetLeave(division, true);     // cheaper, and weaker month by month
    session.SetLeave(division, false);
    session.Disband(division);            // the men go home
}

Forces forces = economy.Forces;
double power = forces.PowerOf(france);                         // every unit's power times its readiness
double room = forces.CapacityOf(france, Service.Navy);        // from naval bases and carrier docks
double left = economy.MonthlyBalanceOf(france);               // income less upkeep
double paid = economy.PaidShareOf(france);                    // 1 unless last month's upkeep was more than the treasury held

// War, for the country the player has taken.
int belgium = map.Data.IndexOf("BEL");
session.DeclareWar(belgium);

int[] line = { map.Data.IndexOfProvince("FRA-5263"), map.Data.IndexOfProvince("FRA-5268") };   // Aisne and Ardennes: provinces of yours
Front front = session.DrawFront(line);                         // spare army units go to it
session.SetFrontOrder(front, FrontOrder.Advance);
session.SetFrontOrder(front, FrontOrder.AdvanceToLine, new[] { map.Data.IndexOfProvince("BEL-3476") });   // Namur
session.RemoveUnitFrom(front);
session.AddIdleUnitsTo(front);
session.RedrawFront(front, line);
session.DissolveFront(front);
session.MakePeace(belgium);

Fronts fronts = economy.Fronts;
double ours = fronts.PowerOf(front), theirs = fronts.EnemyPowerFacing(front);
double holds = fronts.DefenceOf(province);                     // what an attack on the province has to beat
double taken = fronts.ProgressOf(province);                    // 0 to 1: how much of it an attack has taken
bool atWar = economy.Diplomacy.AtWar(france, belgium);

// Resources and trade.
Trade trade = economy.Trade;
int oil = rules.IndexOfResource("oil");
double made = trade.ProductionOf(france, oil), needed = trade.NeedOf(france, oil);
double has = trade.SupplyOf(france, oil);                       // 0 to 1: the share of what it needs that it has
double pace = trade.FactorOf(france, ShortageEffect.Readiness); // what a shortage leaves of readiness, 1 with none
double earns = trade.BalanceOf(france);                         // a month's sales less purchases
double price = trade.PriceBetween(map.Data.IndexOf("SAU"), france, oil);   // the world price plus shipping

session.SetAutomaticTrade(false);                               // the player buys for themselves
var sellers = new List<int>();
trade.GetSellers(france, oil, sellers);                         // countries with oil to spare, cheapest first
TradeRoute route = session.OpenTradeRoute(sellers[0], oil);
session.CloseTradeRoute(route);
session.SetAutomaticTrade(true);
```

`GameClock.DayPassed` and `MonthPassed` are the hooks for anything else that should happen on the calendar. `GameSession.Changed` is raised whenever a figure a display might show has changed, `ResearchCompleted`, `BuildingCompleted` and `UnitReady` when something is finished, and `UpkeepShort` in the month a country first fails to pay its units in full. From the fighting come `WarDeclared`, `PeaceMade`, `ProvinceTaken`, `UnitLost`, `LineReached`, `FrontStalled` and `CountryDefeated`.

## How it is put together

Everything for the game lives in `GrandStratUnity/Assets/GrandStrat/`.

| Folder | Contents |
| --- | --- |
| `Scripts/Runtime/Map/` | Map data, who holds which province, drawing, picking, the camera and input, and what the war and trade draw on the map |
| `Scripts/Runtime/Simulation/` | The calendar, the economy, research, infrastructure, resources and trade, military units, who is at war with whom, front lines and battles, the countries nobody plays, and the game in progress |
| `Scripts/Runtime/Simulation/Rules/` | What a technology, a building, a kind of unit and a resource are, and the ones the game comes with |
| `Scripts/Runtime/Geometry/` | Polygon triangulation |
| `Scripts/Editor/` | The importer that bakes the map, the scene builder, and the check on how dense the Game view's pixels are, which keeps the display the same size in the Editor as in a build |
| `UI/MapHud/` | The on-screen display, built with UI Toolkit |
| `Shaders/` | The three shaders the map is drawn with: fills, lines and city dots |
| `Data/` | The baked map: `WorldMap.asset` and `WorldMapGeometry.bytes` |
| `Settings/` | `MapStyle.asset`: the map's colours, line widths and the zoom levels at which things appear. `GameRules.asset`: the technologies, buildings, units and resources |
| `Tests/EditMode/` | Unit tests, including checks on the baked map |

The map is vector data, not a picture. Shapes are baked in the editor into triangles and boundary lines, and drawn as meshes at run time, so borders stay sharp at any zoom. A click is resolved by testing the point against the province shapes.

### Provinces are the unit of land

The province is the smallest piece of land on the map, and the only thing that has a shape of its own. Every boundary between two provinces is stored once and shared by both, so neighbours always fit together exactly.

A country has no shape of its own. It is whatever provinces it holds at the moment. `Territory` keeps the holder of each province, and a country's outline, area, neighbours and place on the map are all worked out from that. Changing a holder is one call:

```csharp
WorldMapView map = ...;
int alsace = map.Data.IndexOfProvince("FRA-5273");   // Bas-Rhin
int germany = map.Data.IndexOf("DEU");
map.Territory.SetOwner(alsace, germany);
```

The map recolours the province and moves the border, and the province's panel shows who holds it and whom it belonged to at the start. `Territory.OwnerChanged` and `WorldMapView.OwnerChanged` report each change, and `Territory.Reset()` puts everything back.

### What the data holds

`WorldMap.asset` holds three lists. Entries refer to each other by position in these lists, and each can also be looked up by its id.

- **Countries** (`CountryDefinition`): names, codes, capital, population, GDP and region. The id is the three-letter code, such as `FRA`.
- **Provinces** (`ProvinceDefinition`): name, kind (state, region, department...), the country it starts in, area, an estimate of its population and yearly output, whether it has a coast, the provinces it borders and the cities in it. The id is Natural Earth's code for the unit, such as `USA-3536` for Texas.
- **Cities** (`CityDefinition`): name, province, position, population, how prominent it is, and whether it is the capital of a country or the seat of its province. A province lists its seat first, then its other cities by population.

### Editor menu

- **GrandStrat > World Map > Rebuild Map Data** bakes the map again from the files in `GrandStratUnity/SourceData/`.
- **GrandStrat > World Map > Create Map Scene** builds `WorldMap.unity` again from scratch.
- **GrandStrat > World Map > Add Front Lines To Open Scene** adds what draws front lines to a map scene made before there were any.
- **GrandStrat > World Map > Add Trade Routes To Open Scene** does the same for what draws resources and trade routes.
- **GrandStrat > Rules > Create Game Rules Asset** makes `GameRules.asset` if it is missing. An asset that is already there is left alone, except that one made before there were units, or before there were resources, is given the game's own.

### Tests

Open **Window > General > Test Runner** in Unity and run the EditMode tests.

## Data and credits

- Provinces, cities and country facts are from [Natural Earth](https://www.naturalearthdata.com/), which is in the public domain. See `GrandStratUnity/SourceData/README.md` for how the map is made from it and where its limits are.
- Where each resource is found, and how much of the world's supply each country has, are rough shares from general knowledge of who produces what. They are not taken from any dataset, and are not tonnes or barrels.
- Triangulation is a C# port of [earcut](https://github.com/mapbox/earcut) by Mapbox, used under the ISC licence. The licence text is at the top of `Earcut.cs`.
