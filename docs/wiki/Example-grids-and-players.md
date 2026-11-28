# Example: find laggy grids and players

This page goes through every way to look at grids, players and factions, in chat and in Quasar, with a reply for each. The names and numbers come from a small example server with 39 grids. Use it as a menu: find the question you have, and try the command.

New to Monitor? Start with [Find lag](Find-lag).

## The commands and their options

These commands time every call for 10 seconds, then list the costliest rows:

| Command | Lists |
|---|---|
| `!monitor grids` | Grids |
| `!monitor blocktypes` | Block types, such as `MyMotorStator` |
| `!monitor blocks` | Block definitions, such as `LargeStator` |
| `!monitor players` | Players, by the blocks they own |
| `!monitor factions` | Factions |
| `!monitor scripts` | Programmable blocks |

The options below work on all of them unless it says otherwise. You can put several in one command.

### `--secs=N`: how long to measure

```text
!monitor grids --secs=5
```

A run lasts 10 seconds unless you say so. From 1 to 600 seconds. A longer run catches things that happen now and then. A shorter run is over sooner. If you give something else, the reply says what is allowed:

```text
!monitor grids --secs=abc
--secs must be from 1 to 600.
```

### `--top=N`: how many rows

```text
!monitor grids --secs=5 --top=3
```

```text
> `Main Frame Work Peak On` Grid
> `0.01 0.1% 0.00 0.03 M` rotor-parent-2
> `0.00 0.0% 0.00 0.02 M+W` pb-single
> `0.00 0.0% 0.00 0.03 M` rotor-parent
```

The default is 10 rows, and you can ask for up to 50.

### `--details`: who owns each grid

```text
!monitor diagnose --secs=5 --top=3 --details
!monitor grids --details
```

Each grid gets its id, its owners and their factions, as in `pb-single #510000000000000059 (LivePlayer [<no faction>])`. The id is what you give to `--grid`. Works with `grids` and `diagnose` only.

### `--grid=ID`: one grid

```text
!monitor grids --secs=5 --grid=510000000000000059
```

```text
> `Main Frame Work Peak On` Grid
> `0.00 0.0% 0.00 0.01 M+W` pb-single
```

Combine it with another list to see what is inside that grid:

```text
!monitor blocktypes --secs=5 --grid=510000000000000059
```

```text
> `Main Frame Work Peak On` Block type
> `0.00 0.0% 0.00 0.01 M` MyBatteryBlock
```

The grid `pb-single` has one block type with a cost, a battery. Its script is a different list, `!monitor scripts --grid=ID`:

```text
> `Main Frame Work Peak On` Script
> `0.15 1.7% 0.00 1.64 M` 'pb-single' in 'pb-single'
```

### `--this`: the grid you are sitting in

```text
!monitor grids --this
```

Use it in the game, from a seat. It is the same as `--grid` with your own grid's id. If you are not at the controls of a grid, the reply says "--this needs you to be controlling a grid."

### `--player=NAME`: one player's grids

NAME is a player's name, an identity id, or `sid/STEAMID`. A name with spaces works as it is: `--player=Player One`. Only the blocks that player owns are counted.

```text
!monitor grids --secs=5 --player=LivePlayer --top=5
```

```text
> `Main Frame Work Peak On` Grid
> `0.01 0.1% 0.00 0.04 M` rotor-parent-2
> `0.00 0.0% 0.00 0.06 M+W` pb-single
> `0.00 0.0% 0.00 0.01 M` rotor-parent
> `0.00 0.0% 0.00 0.01 M+W` pb-light
> `0.00 0.0% 0.00 0.01 M` planet-rotor-parent
```

It also works on scripts, which is the quickest way to ask a player which of their scripts is the slow one:

```text
!monitor scripts --secs=5 --player=LivePlayer --top=5
```

```text
> `Main Frame Work Peak On` Script
> `1.20 13.9% 0.00 12.44 M` 'pb-instant' in 'pb-instant'
> `1.19 13.8% 0.00 12.59 M` 'pb-zone-instant' in 'pb-zone-safe'
> `0.15 1.7% 0.00 1.84 M` 'pb-zone-open' in 'pb-zone-open'
> `0.15 1.7% 0.00 1.75 M` 'pb-zone-slow' in 'pb-zone-safe'
```

### `--faction=TAG`: one faction's grids

```text
!monitor grids --secs=5 --faction=SPRT --top=5
```

```text
> `Main Frame Work Peak On` Grid
> `0.00 0.0% 0.00 0.01 M+W` pb-npc
> `0.00 0.0% 0.00 0.00 M` npc-large
> `0.00 0.0% 0.00 0.00 M` npc-small
```

TAG is the faction's tag, its name or its id. Only blocks owned by members of that faction are counted. With `--player`, both must match.

### `--block=TEXT`: only blocks of one kind

```text
!monitor grids --secs=5 --block=Stator --top=5
```

```text
> `Main Frame Work Peak On` Grid
> `0.01 0.1% 0.00 0.02 M` rotor-parent-2
> `0.00 0.0% 0.00 0.01 M` rotor-parent
> `0.00 0.0% 0.00 0.00 M` planet-rotor-parent
```

It keeps only the blocks whose class name contains the text, so only their cost is counted. Use it to answer "which grids are slow because of their rotors?". In `blocks`, it filters the block definitions:

```text
!monitor blocks --secs=5 --block=Battery --top=5
```

```text
> `Main Frame Work Peak On` Block
> `0.00 0.0% 0.00 0.01 M` LargeBlockBatteryBlock
```

### `--noblocks`: leave the blocks out

```text
!monitor grids --secs=5 --noblocks --top=5
```

```text
> `Main Frame Work Peak On` Grid
> `0.00 0.0% 0.00 0.01 M+W` pb-single
> `0.00 0.0% 0.00 0.01 M+W` pb-light
> `0.00 0.0% 0.00 0.01 M+W` pb-caller
> `0.00 0.0% 0.00 0.01 M+W` pb-off
> `0.00 0.0% 0.00 0.01 M+W` pb-storage
```

This counts only what the grid costs as a grid, and not what its blocks cost. Compare with the list without it: `rotor-parent-2` was at the top because of its rotors, and it is gone here. If a grid is at the top with `--noblocks` too, the cost is in the grid itself, in its physics or its conveyors, and not in one block. Works with `grids`, `players` and `factions`. The lists that are all blocks, such as `blocktypes`, refuse it.

### `--alloc`: order by memory

```text
!monitor grids --alloc
```

Orders the list by memory allocated and not by time. It needs the Advanced measurement **Who allocates**. See [Lag from memory and garbage collection](Lag-memory-and-gc).

### `--gps`: markers on your map

```text
!monitor grids --gps
```

From a player in the game. Monitor sends a GPS marker for each grid in the list, and a second reply says how many. `!monitor cleangps` removes them.

### When an option is wrong

```text
!monitor grids --nosuch
Unknown option '--nosuch'. This command takes --secs=N --top=N --grid=ID --this --player=NAME --faction=TAG --noblocks --block=TYPE --alloc --details --gps.

!monitor grids --details=on
--details doesn't take a value. Leave it out to keep it off, or write just --details.
```

A switch such as `--details` is on when it is there, so it never takes a value.

## Players and factions

```text
!monitor players --secs=5 --top=3
```

```text
> `Main Frame Work Peak On` Player
> `0.02 0.3% 0.01 0.03 M+W` LivePlayer
> `0.00 0.0% 0.00 0.01 M+W` LiveRecent
> `0.00 0.0% 0.00 0.03 M+W` Nobody
```

```text
!monitor factions --secs=5
```

```text
> `Main Frame Work Peak On` Faction
> `0.03 0.4% 0.01 0.04 M+W` <no faction>
> `0.00 0.0% 0.00 0.01 M+W` SPRT
```

A player's cost is all the blocks they own, over all their grids. `Nobody` is where blocks with no owner go.

## Without a run: `!monitor top`

`top` shows the latest background total, so it costs nothing and answers at once. The total is up to 30 seconds old. The reply says how old.

```text
!monitor top players
```

```text
> `Main Work Peak On` Name
> `0.03 0.01 0.34 M+W` LivePlayer
> `0.00 0.00 0.01 M+W` LiveRecent
> `0.00 0.00 0.03 M+W` Nobody
> `0.00 0.00 0.01 M+W` LiveCaller
> `0.00 0.00 0.01 M+W` Space Pirates
> `0.00 0.00 0.03 M+W` LiveCombined
```

The lists you can give `top`: `grids`, `blocktypes`, `blocks`, `players`, `factions`, `entities`, `session`, `logic`, `callbacks`, `rpcs`, `rpcssent`, `scripts`, `mods` and `allocs`. Anything else tells you the list:

```text
!monitor top nosuch
No list is called 'nosuch'. Use grids, blocktypes, blocks, players, factions, entities, session, logic, callbacks, rpcs, rpcssent, scripts, mods or allocs.
```

## In Quasar: the same lists, over time

The **Costs** tab has the same lists as the commands, as charts and a table, for as far back as you keep history. Pick one in **List**:

| List | Use it to find |
|---|---|
| Grids | A grid that got expensive |
| Block types | A kind of block that adds up, such as rotors |
| Block definitions | The exact block, such as one refinery model |
| Players | A player whose grids cost the most |
| Factions | A faction whose grids cost the most |
| Scripts | A slow programmable block |
| Session components | A part of the game that is large |

![The Costs tab, with the Grids list](images/example/costs-grids.png)

*The Costs tab with List set to Grids. At the top, the time of every block type over the range. Below, a donut with the shares now, a line chart with the top 6 over time, and a table.*

![The Costs tab, with the Players list](images/example/costs-players.png)

*The same tab with Players picked. The table has the same columns as the commands: Main, Work, Peak, Calls per frame and Thread.*

To see when a row got expensive, read its line in the chart. To see the exact numbers at one moment, open **Numbers** under the chart.

These are background numbers. They are good for trends. For exact numbers, run the command.

## In Quasar: the Entities page

Quasar's own **Entities** page lists everything in the world. Monitor adds an **ms/f** column to its grids, from the latest background total, and a **Profile** button for each grid.

![The Entities page, with Monitor's ms/f column](images/example/entities.png)

*The Entities page. Each grid has its cost in the ms/f column, so you can sort by it.*

**Profile** times that one grid for 10 seconds, and shows the result next to the button, with a link to the **Runs** tab. Only users with the CanControlServers permission see the button.

## A plan for a laggy server

1. `!monitor diagnose`. The big part of the frame points to a list. See [Find lag](Find-lag).
2. If it is grids: `!monitor grids --details`. You now have the top grids and their owners.
3. Take the top grid's id, and run `!monitor blocktypes --grid=ID` to see what in it costs.
4. Ask the owner. If many of one owner's grids are at the top, `!monitor grids --player=NAME` shows them together.
5. If the grid list looks calm but the frame is not, check [`!monitor scripts`](Lag-slow-script) and [`!monitor mods`](Example-mods-and-plugins).
