# All features

**In short:** everything Monitor can do, with the place to find it. Look for what you want to do on the left, then follow the link.

"Tab" means a tab of the **Monitor** page in Quasar. The commands work in the game's chat and on Quasar's **Chat** page. Words you don't know are in the [Glossary](Glossary).

## On this page

- [See how the server is doing](#see-how-the-server-is-doing)
- [Find what costs time](#find-what-costs-time)
- [Measure exactly](#measure-exactly)
- [Catch lag when nobody is watching](#catch-lag-when-nobody-is-watching)
- [Watch many servers](#watch-many-servers)
- [For players](#for-players)
- [Settings and rights](#settings-and-rights)
- [For developers](#for-developers)

## See how the server is doing

| What you can do | On the page | In chat | Read more |
|---|---|---|---|
| See sim speed, frame times, players, memory and network on one screen | **Overview** tab | `!monitor status` | [Overview](Reading-the-pages#overview) |
| See the best, worst and average sim speed for a while | **Overview** tab | `!monitor sim` | [Commands](Commands) |
| See what used the frame over time | **Overview** tab, the first chart | `!monitor frames` | [Charts](Reading-the-pages#charts) |
| See what is unusual for this hour, and what is new or jumped | **Overview** tab | | [Baselines](Lag-alerts-and-incidents#baselines) |
| See when the server restarted, saved, or got another mod | Dashed lines on the charts. Saves show up to a range of 6 hours. | | [The dashed lines](Reading-the-pages#the-dashed-lines) |
| Count grids, blocks, PCU, stations, ships and characters | **World** tab | `!monitor census` | [World](Reading-the-pages#world) |
| See who is online, and the factions | **World** tab | | [World](Reading-the-pages#world) |
| See how frame time grows with more players | **World** tab, **Work it out** | | [Capacity](Reading-the-pages#capacity) |
| Hold the page still while you read | **Live** switch | | [The controls](Reading-the-pages#the-controls-at-the-top) |
| See every chart at once, with heatmaps and treemaps | **Full charts** button | | [The full charts](Lag-full-charts) |

## Find what costs time

| What you can do | On the page | In chat | Read more |
|---|---|---|---|
| Follow the time from the whole frame down to one part | **Tree** tab | `!monitor status` | [Tree](Reading-the-pages#tree) |
| List grids, block types, scripts, players and factions by cost | **Costs** tab | `!monitor top` | [Costs](Reading-the-pages#costs) |
| Follow a mod or a plugin over time, and open its parts | **Mods** tab | `!monitor top mods` | [Mods](Reading-the-pages#mods) |
| See what is sent, to whom, and which players fall behind | **Network** tab | `!monitor net` | [Network](Reading-the-pages#network) |
| Find what costs time while its owner is offline | **World** tab | | [Costing time while offline](Reading-the-pages#costing-time-while-offline) |
| See the cost beside each grid in Quasar's own list | Quasar's **Entities** page | | [The Entities page](Reading-the-pages#the-entities-page) |
| See what moved between the game thread and helper threads | **Overview** tab, **Thread changes** | | [Thread tracking](Thread-tracking#thread-changes) |
| Get GPS markers for the costliest grids, and remove them | **GPS** button in a run's lists | `!monitor grids --gps`, `!monitor cleangps` | [Commands](Commands) |
| Compare two times, such as before and after an update | **Compare** tab | | [Compare](Reading-the-pages#compare) |
| See if work is on the game thread or on helper threads | The **Thread** column | The `On` column | [Thread tracking](Thread-tracking) |

## Measure exactly

The lists above come from background numbers, which time part of the calls. These time everything, for a short while.

| What you can do | On the page | In chat | Read more |
|---|---|---|---|
| Time every call for some seconds, and keep the result | **Runs** tab, **Start run** | `!monitor diagnose` | [Runs](Reading-the-pages#runs) |
| Get one list with more rows | **Runs** tab | `!monitor grids`, `scripts`, `mods`, `blocks`, `blocktypes`, `players`, `factions` and more | [Commands](Commands) |
| Time groups of grids that touch or stand close, in physics | **Runs** tab, **Also time physics clusters** | `!monitor physics` | [Lag from physics](Lag-physics) |
| Measure only one player, faction or block type | **Runs** tab, **Player**, **Faction** and **Block type** | `--player=NAME`, `--faction=TAG`, `--block=TYPE` | [Runs](Reading-the-pages#runs) |
| List session components, entity types, game logic, callbacks or messages from players | **Runs** tab | `!monitor session`, `entities`, `logic`, `callbacks`, `rpcs` | [Commands](Commands) |
| List the grids of a physics group, or go there | | `!monitor physics --inspect=N`, `--takeme=N` | [Go and look](Lag-physics#go-and-look) |
| Send a result to someone | **Copy as text** | | [Read the result](Reading-the-pages#read-the-result) |
| Delete a saved run | **Runs** tab, **Delete** | | [Saved runs](Reading-the-pages#saved-runs) |
| End a run early | | `!monitor stop` | [Commands](Commands) |
| Time every call all the time | | `!monitor everything on` | [Commands](Commands) |
| Compare two runs | **Runs** tab, **Compare** | | [Saved runs](Reading-the-pages#saved-runs) |
| Time one grid from Quasar's list | Quasar's **Entities** page, **Profile** | `!monitor blocktypes --grid=ID`. `!monitor grids --details` shows the id. | [The Entities page](Reading-the-pages#the-entities-page) |
| See what one method spends its time on | **Inside** tab | `!monitor drill` | [Look inside a method](Lag-look-inside) |
| See which plugins change the game, and what that costs | **Patches** tab | `!monitor patches` | [Patches](Reading-the-pages#patches) |
| See how long the game thread wasn't running, and which code uses memory | **Overview**, **Costs** and **Mods** tabs, once turned on | `!monitor advanced` | [Advanced](Advanced) |

## Catch lag when nobody is watching

| What you can do | Where | Read more |
|---|---|---|
| Let Monitor notice lag and measure it by itself | On from the start. Change it under **Incidents** | [Lag alerts and incidents](Lag-alerts-and-incidents) |
| Open the evidence later: the slowest frames, the slowest calls and a run | **Incidents** tab | [Incidents](Reading-the-pages#incidents) |
| Get a post in Discord when lag starts, what is behind it, and when it ends | **Incidents** tab, **Discord alerts** | [Discord alerts](Discord-alerts) |
| Get a message in the game's chat, for admins | **Incidents** tab | [Settings](Settings) |
| Not get an alert each time a player joins | On from the start | [Join hitch](Join-hitch) |

## Watch many servers

| What you can do | Where | Read more |
|---|---|---|
| See all servers side by side | Pick **All servers** in the **Server** list. It is there when more than one server is connected. | [All servers view](All-servers-view) |
| See one world that several servers run together | Pick it under **Universes** in the **Server** list | [Universe view](Universe-view) |

## For players

| What you can do | In chat | Read more |
|---|---|---|
| See what your own grids cost | `!monitor mine` | [Check your own grids](Lag-your-own-grids) |
| Time one of your grids | `!monitor test` | [Check your own grids](Lag-your-own-grids) |
| Get a short explanation of the numbers | `!monitor howto` | [Commands](Commands) |

Players only see their own grids. An admin can limit the tests.

## Settings and rights

| What you can do | Where | Read more |
|---|---|---|
| Choose what counts as lag, how long history is kept, and what players may do | **Incidents** tab, above the list. You only see the settings you may change. | [Settings](Settings) |
| Choose who may look, who may measure, and who may change settings | Quasar's own permissions | [Permissions](Permissions) |
| Change some settings on one server from chat | `!monitor watch`, `debug`, `detail`, `advanced` | [Commands](Commands) |
| Write more to the server's log | **Incidents** tab, **Debug logs**, or `!monitor debug on` | [Settings](Settings) |
| See each place where Monitor measures, for experts | `!monitor sites` | [Commands](Commands) |
| Check that Monitor itself is well | `!monitor health` | [Troubleshooting](Troubleshooting) |

## For developers

| What you can do | Read more |
|---|---|
| Read Monitor's numbers from your own Quasar or Magnetar plugin, start runs, and listen for lag | [API](API) |
| Build Monitor yourself | [Build from source](Build-from-source) |

---

**Next:** [Find lag](Find-lag) · **See also:** [Reading the pages](Reading-the-pages), [Commands](Commands), [Comparison](Comparison)
