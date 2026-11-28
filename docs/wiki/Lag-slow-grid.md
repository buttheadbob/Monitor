# Lag from a grid or a player

A grid costs time in every frame: its blocks update, its physics run, its conveyors move items. Most grids cost almost nothing. A few cost a lot. Monitor ranks them, and it can rank the same time by block type, by player and by faction.

## A quick look, with no run

You do not have to run a measurement to get a first idea. Monitor keeps background totals all the time, and `top` shows the latest:

```text
!monitor top grids
```

```text
### Background grids
*Taken 28 s ago. A run gives accurate numbers.*
> `Main Work Peak On` Name
> `0.01 0.00 0.04 M` rotor-parent-2
> `0.00 0.00 0.02 M+W` pb-single
> `0.00 0.00 0.03 M` planet-rotor-parent
> `0.00 0.00 0.03 M+W` pb-light
> `0.00 0.00 0.03 M` rotor-parent
```

The note says how old the total is. These numbers are good for noticing a big grid. For exact numbers, run a measurement.

## The exact numbers

```text
!monitor grids
```

This times every call for 10 seconds and lists the costliest grids. Add `--details` to see whose they are:

```text
!monitor grids --details
```

```text
### Grids
`Measured ` **10.0 s**
`Frames ` **601**
`Sim speed ` **1.00**
`Frame avg ` **6.69 ms**
> `Main Frame Work Peak On` Grid
> `0.01 0.1% 0.00 0.05 M` rotor-parent-2 #510000000000000024 (LivePlayer [<no faction>])
> `0.00 0.0% 0.00 0.02 M+W` pb-single #510000000000000059 (LivePlayer [<no faction>])
> `0.00 0.0% 0.00 0.02 M` planet-rotor-parent #510000000000000047 (LivePlayer [<no faction>])
> `0.00 0.0% 0.00 0.03 M` rotor-parent #510000000000000019 (LivePlayer [<no faction>])
> `0.00 0.0% 0.00 0.01 M+W` pb-caller #510000000000000056 (LiveCaller [<no faction>])
```

Each row has the grid's name, its id after `#`, the owner, and the faction in brackets. A grid with no owner reads `(no owners)`.

How to read the columns:

- **Main** is the cost in every frame. A grid at the top with a Main of 1 ms or more is worth a look.
- **Peak** is the slowest single call for that grid. A grid with a small Main and a big Peak causes hitches.
- **On** says where the time was spent. `M` is the game thread only. `M+W` is the game thread and worker threads. See [Thread tracking](Thread-tracking).

On a busy server, one grid can be a large share of the frame. The example reply under "Diagnosis" on the [Commands](Commands#monitor-diagnose) page has a grid at 22.5% of the frame.

## What is it about that grid?

Once you have one grid, ask what inside it costs. Use its id:

```text
!monitor blocktypes --grid=510000000000000024
!monitor blocks --grid=510000000000000024
```

`blocktypes` groups the cost by the game's kind of block. The same run, without a filter, gives:

```text
### Block types
> `Main Frame Work Peak On` Block type
> `0.02 0.2% 0.00 0.06 M` MyMotorStator
> `0.00 0.0% 0.00 0.03 M` MyBatteryBlock
> `0.00 0.0% 0.00 0.04 M` MyLandingGear
> `0.00 0.0% 0.00 0.01 M` MyShipConnector
> `0.00 0.0% 0.00 0.00 M` MyMotorSuspension
```

`blocks` is the same, by the exact block definition, so a large stator and a small stator are separate rows:

```text
### Block definitions
> `Main Frame Work Peak On` Block
> `0.02 0.3% 0.00 0.06 M` LargeStator
> `0.00 0.0% 0.00 0.03 M` LargeBlockLandingGear
> `0.00 0.0% 0.00 0.02 M` LargeBlockBatteryBlock
```

A long list of one block type at the top, such as refineries, assemblers or rotors, tells you that many of them add up. The fix is usually fewer of them, or turning off ones that do nothing.

## By player

```text
!monitor players
```

```text
**Top players**
> `Main Frame Work Peak On` Player
> `0.02 0.4% 0.01 0.13 M+W` LivePlayer (22 grids)
> `0.00 0.0% 0.00 0.15 M+W` LiveRecent (4 grids)
> `0.00 0.0% 0.00 0.04 M+W` Nobody (8 grids)
> `0.00 0.0% 0.00 0.02 M+W` Space Pirates (3 grids)
```

A player's cost is the cost of the blocks they own, over all their grids. A player with many grids can be at the top even when no single grid is. `Nobody` holds the grids no player owns. To see one player's grids, use `!monitor grids --player=NAME`.

`!monitor factions` does the same for factions:

```text
**Top factions**
> `Main Frame Work Peak On` Faction
> `0.03 0.5% 0.01 0.15 M+W` <no faction> (36 grids)
> `0.00 0.0% 0.00 0.02 M+W` SPRT (3 grids)
```

## Scripts are not in the grid's number

A programmable block that runs on its own schedule is not counted in its grid. In the lists above, the grid `pb-single` reads 0.00 while its script costs 0.15 ms. If a server is slow and the grid list looks innocent, check [`!monitor scripts`](Lag-slow-script#a-script-is-not-counted-in-its-grid).

## Grids that cost while nobody is online

The **World** tab in Quasar has **Costing time while offline**: owners who are not online but whose grids still cost time. A grid that is never in use can still cost, and it is often the easiest to remove or to turn off.

## Physics

Part of a grid's cost is physics, and that is counted separately, by cluster. See [Lag from physics](Lag-physics).

## Over time

The **Costs** tab keeps these lists for as long as you keep history. Pick **Grids** in its list, and a line chart shows the top 6 over the range. That is how you see a grid that became expensive on Tuesday.
