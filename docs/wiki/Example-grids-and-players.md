# Example: find laggy grids and players

**In short:** this page shows how to find the grid, player or faction that costs your server the most. You see the command to type, a real reply, and how to read it.

The replies come from a small test server with 39 grids and no players. Its grids are cheap, so the numbers are small. On your server, look for the same things with bigger numbers.

New to Monitor? Start with [Find lag](Find-lag).

## On this page

- [The plan, in five steps](#the-plan-in-five-steps)
- [Step 1: find the costly grid](#step-1-find-the-costly-grid)
- [Step 2: find its owner](#step-2-find-its-owner)
- [Step 3: look into the grid](#step-3-look-into-the-grid)
- [Step 4: look at one player](#step-4-look-at-one-player)
- [Step 5: look at factions](#step-5-look-at-factions)
- [Look without a run](#look-without-a-run)
- [See it in Quasar](#in-quasar-the-same-lists-over-time)
- [Every option, with an example](#every-option-with-an-example)

## The plan, in five steps

1. Type `!monitor diagnose`. The biggest part of the frame tells you which list to open. See [Find lag](Find-lag).
2. If it is grids, type `!monitor grids --details`. You get the costliest grids and their owners.
3. Take the id of the top grid. Type `!monitor blocktypes --grid=ID` and `!monitor scripts --grid=ID` to see what in it costs.
4. Talk to the owner. If one owner has many grids at the top, `!monitor grids --player=NAME` shows them together.
5. If all grids are cheap but the frame is not, look at [`!monitor scripts`](Lag-slow-script) and [`!monitor mods`](Example-mods-and-plugins).

These commands start a **run**: Monitor times every call for 10 seconds, then answers. The server is a little slower meanwhile.

## Step 1: find the costly grid

You type:

```text
!monitor grids --secs=10
```

After 10 seconds you get facts about the run, and then this table:

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.04   0.3%  0.00  0.59    M` rotor-parent-2
> `0.01   0.0%  0.01  0.12  M+W` pb-single
> `0.01   0.1%  0.00  1.12    M` planet-rotor-parent
> `0.01   0.1%  0.00  0.20    M` rotor-parent
> `0.00   0.0%  0.01  0.09  M+W` pb-light
```

How to read it:

- **Main** is what counts. It is the time a grid takes on the game thread, in ms per [frame](Glossary#frame). A frame has 16.67 ms.
- **Frame** says the same as a share of a frame. The top grid takes 0.3% here. That is nothing to worry about.
- **Peak** is the slowest single call. A large Peak with a small Main means a stutter now and then.
- **Work** is time on worker threads. It rarely slows the game.

On a server that lags because of a grid, the top row takes several ms and the next rows much less.

## Step 2: find its owner

```text
!monitor grids --secs=10 --details
```

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.04   0.3%  0.00  0.44    M` rotor-parent-2 #510000000000000024 (LivePlayer [<no faction>])
> `0.01   0.0%  0.01  0.09  M+W` pb-single #510000000000000059 (Probe Pilot 1 [<no faction>])
> `0.01   0.1%  0.00  0.35    M` rotor-parent #510000000000000019 (LivePlayer [<no faction>])
> `0.01   0.1%  0.00  0.23    M` planet-rotor-parent #510000000000000047 (LivePlayer [<no faction>])
```

The number after `#` is the grid's id. The name in the brackets is the owner, with the owner's faction. `<no faction>` means the owner is in none. Copy the id for the next step.

## Step 3: look into the grid

What kinds of block in it cost time:

```text
!monitor blocktypes --secs=5 --grid=510000000000000059
```

```text
> `Main  Frame  Work  Peak  On` Block type
> `0.00   0.0%  0.00  0.03   M` MyBatteryBlock
```

Which scripts in it cost time:

```text
!monitor scripts --secs=5 --grid=510000000000000059
```

```text
> `Main  Frame  Work  Peak  On` Script
> `0.19   0.9%  0.00  5.30   M` 'pb-single' in 'pb-single'
```

So this grid has one kind of block with a cost, a battery, and it costs almost nothing. Its script is what costs. Scripts have a list of their own, because a script that runs on its own schedule is not counted in its grid.

## Step 4: look at one player

First see which players cost the most:

```text
!monitor players --secs=10
```

```text
> `Main  Frame  Work  Peak   On` Player
> `0.09   0.7%  0.02  0.89  M+W` LivePlayer
> `0.01   0.1%  0.02  0.10  M+W` Probe Pilot 1
> `0.01   0.1%  0.01  0.27  M+W` LiveRecent
> `0.01   0.0%  0.00  0.13  M+W` Nobody
> `0.00   0.0%  0.00  0.10  M+W` Space Pirates
> `0.00   0.0%  0.00  0.04  M+W` LiveCombined
```

A player's cost is all the blocks they own, over all grids. `Nobody` is all blocks with no owner.

Then see that player's grids:

```text
!monitor grids --secs=5 --player=LivePlayer --top=5
```

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.07   0.4%  0.00  1.18    M` rotor-parent-2
> `0.02   0.1%  0.00  0.74    M` rotor-parent
> `0.02   0.1%  0.00  0.24    M` planet-rotor-parent
> `0.00   0.0%  0.00  0.11  M+W` pb-zone-open
> `0.00   0.0%  0.00  0.07  M+W` pb-instant
```

And that player's scripts. This is the quickest way to tell a player which script to fix:

```text
!monitor scripts --secs=5 --player=LivePlayer --top=5
```

```text
> `Main  Frame  Work   Peak  On` Script
> `1.31   6.4%  0.00  33.32   M` 'pb-zone-instant' in 'pb-zone-safe'
> `1.29   6.3%  0.00  20.13   M` 'pb-instant' in 'pb-instant'
> `0.23   1.1%  0.00  12.02   M` 'pb-zone-slow' in 'pb-zone-safe'
> `0.20   1.0%  0.00  10.70   M` 'pb-zone-open' in 'pb-zone-open'
> `0.00   0.0%  0.00   0.18   M` 'pb-memory' in 'pb-memory'
```

## Step 5: look at factions

```text
!monitor factions --secs=5
```

```text
> `Main  Frame  Work  Peak   On` Faction
> `0.19   0.8%  0.07  3.04  M+W` <no faction>
> `0.01   0.1%  0.00  2.01  M+W` SPRT
```

Then the grids of one faction:

```text
!monitor grids --secs=5 --faction=SPRT --top=5
```

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.00   0.0%  0.00  0.14  M+W` pb-npc
> `0.00   0.0%  0.00  0.05    M` npc-small
> `0.00   0.0%  0.00  0.01    M` npc-large
```

## Look without a run

On a server that already struggles, start with `!monitor top`. It reads the latest background total, so it costs nothing and answers at once.

```text
!monitor top players
```

```text
> `Main  Work  Peak   On` Name
> `0.11  0.03  1.03  M+W` LivePlayer
> `0.02  0.02  0.35  M+W` Probe Pilot 1
> `0.01  0.01  0.12  M+W` LiveRecent
> `0.01  0.00  0.14  M+W` Nobody
> `0.00  0.00  0.22  M+W` Space Pirates
> `0.00  0.00  0.29  M+W` LiveCombined
```

The reply also says how old the total is. Totals come every 30 seconds, and stop while a run is going. These numbers are estimates. Use a run to be sure.

`!monitor top` takes `grids`, `blocktypes`, `blocks`, `players`, `factions`, `scripts` and more. See [Commands](Commands#monitor-top-list).

## In Quasar: the same lists, over time

The commands show one moment. The **Costs** tab shows the same lists for as far back as you keep history.

1. Open **Monitor** in Quasar's menu.
2. Click the **Costs** tab.
3. In **List**, pick **Grids**.
4. Look at the table. The top row costs the most.
5. Look at **The costliest grids over time**. A line that goes up shows when a grid became expensive.

![The lower part of the Costs tab with List set to Grids. A table lists grids with Main, Work, Peak, Calls, Alloc and Thread. The top grid, rotor-parent-2, takes 0.04 ms per frame. The two charts say everything is too small to draw.](images/costs-grids.png)

*A test server, List set to Grids. No grid here reaches 0.1 ms per frame, so the charts stay empty. The table still has every number.*

![The Costs tab with List set to Players. A donut and a line chart show LivePlayer at about 0.1 ms per frame, and a table lists six owners.](images/costs-players.png)

*The same tab with List set to Players. LivePlayer costs the most, about 0.1 ms per frame, and has done so for the whole time.*

| Pick in **List** | To find |
|---|---|
| **Grids** | A grid that became expensive |
| **Block types** | A kind of block that adds up, such as rotors |
| **Block definitions** | The exact block, such as one refinery model |
| **Players** | A player whose grids cost the most |
| **Factions** | A faction whose grids cost the most |
| **Scripts** | A slow programmable block |
| **Entity types** | A kind of entity, such as grids or characters |
| **Session components**, **Game logic**, **Callbacks** | A part of the game or of a mod |
| **RPCs** | A costly network message from players |
| **Mods and plugins** | A slow mod or plugin |

These are background numbers. They are good to see a change. For exact numbers, start a run.

## In Quasar: the Entities page

Quasar's own **Entities** page lists everything in the world. Monitor adds two things to it:

- **ms/f**: what each grid costs per frame, main and worker time together, from the latest background total. A dash means the grid was not among the top 20.
- **Profile**: a button that times this one grid. Only users with the CanControlServers permission see it.

![Quasar's Entities page. The table has a column ms/f, and each grid has a Profile button at the end of its row.](images/entities.png)

*Quasar's Entities page on a test server. Monitor adds the ms/f column and the Profile buttons.*

To time one grid:

1. Find the grid. You can type its name in **Search name / id / owner**.
2. Click **Profile** in its row. You should see "Measuring this grid for 10 seconds."
3. Click **Open the Runs tab**. The result is there when the 10 seconds are over.

![The Entities page after a click on Profile. Next to the button it says Measuring this grid for 10 seconds, with a button Open the Runs tab.](images/entities-profile.png)

*After a click on Profile for the grid pb-combined.*

## Every option, with an example

You can put several options in one command. The full list, and which command takes which option, is in [Commands](Commands#options).

### `--secs=N`: how long to measure

```text
!monitor grids --secs=30
```

A run lasts 10 seconds unless you say so. You can ask for 1 to 600 seconds. A longer run also catches things that happen only now and then.

### `--top=N`: how many rows

```text
!monitor grids --secs=5 --top=3
```

```text
> `Main  Frame  Work  Peak  On` Grid
> `0.08   0.4%  0.00  5.62   M` rotor-parent-2
> `0.02   0.1%  0.00  0.43   M` planet-rotor-parent
> `0.02   0.1%  0.00  0.33   M` rotor-parent
```

You get 10 rows unless you say so, and 50 at most.

### `--details`: ids and owners

See [step 2](#step-2-find-its-owner). It works with `grids` and `diagnose`.

### `--grid=ID`: one grid

```text
!monitor grids --secs=5 --grid=510000000000000059
```

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.01   0.0%  0.01  0.25  M+W` pb-single
```

With another list, it shows what is inside that grid. See [step 3](#step-3-look-into-the-grid).

### `--this`: the grid you sit in

```text
!monitor grids --this
```

The same as `--grid`, for the grid you control in the game. If you are not at the controls of a grid, the reply is "--this needs you to be controlling a grid."

### `--player=NAME`: one player

NAME is a player's name, an identity id, or `sid/STEAMID`. A name with spaces works as it is: `--player=Player One`. See [step 4](#step-4-look-at-one-player).

### `--faction=TAG`: one faction

TAG is the faction's tag, its name or its id. Only blocks owned by members of that faction are counted. With `--player` too, both must match. See [step 5](#step-5-look-at-factions).

### `--block=TEXT`: one kind of block

Which grids cost the most because of their rotors? `Stator` is part of the rotor's class name:

```text
!monitor grids --secs=5 --block=Stator --top=5
```

```text
> `Main  Frame  Work  Peak  On` Grid
> `0.05   0.4%  0.00  0.60   M` rotor-parent-2
> `0.02   0.1%  0.00  0.40   M` planet-rotor-parent
> `0.01   0.1%  0.00  0.23   M` rotor-parent
```

It also works on a list of blocks:

```text
!monitor blocks --secs=5 --block=Battery --top=5
```

```text
> `Main  Frame  Work  Peak  On` Block
> `0.01   0.0%  0.00  0.09   M` LargeBlockBatteryBlock
```

### `--noblocks`: the grid without its blocks

```text
!monitor grids --secs=5 --noblocks --top=5
```

```text
> `Main  Frame  Work  Peak   On` Grid
> `0.01   0.0%  0.01  0.26  M+W` pb-single
> `0.00   0.0%  0.01  0.04  M+W` pb-light
> `0.00   0.0%  0.01  0.46  M+W` pb-caller
> `0.00   0.0%  0.01  0.47  M+W` pb-hostile
> `0.00   0.0%  0.00  0.26  M+W` pb-unowned
```

This counts what a grid costs as a grid, and leaves out its blocks. `rotor-parent-2` was at the top of the other lists because of its rotors. It is not among the top 5 here.

If a grid is at the top with `--noblocks` too, its blocks are not the cause. The cost is in the grid itself. It works with `grids`, `players` and `factions`.

### `--alloc`: order by memory

```text
!monitor grids --alloc
```

Orders the list by new memory, and not by time. Turn on [Who allocates](Advanced#who-allocates) first. See [Lag from memory and garbage collection](Lag-memory-and-gc).

### `--gps`: markers on your map

```text
!monitor grids --gps
```

Type it as a player in the game. Monitor puts a GPS marker on your map for each grid in the list. `!monitor cleangps` removes them.

### When an option is wrong

Monitor refuses it, and says what is allowed:

```text
!monitor grids --nosuch
Unknown option '--nosuch'. This command takes --secs=N --top=N --grid=ID --this --player=NAME --faction=TAG --noblocks --block=TYPE --alloc --details --gps.

!monitor grids --details=on
--details doesn't take a value. Leave it out to keep it off, or write just --details.

!monitor grids --secs=abc
--secs must be from 1 to 600.
```

---

**Next:** [Example: track a mod or a plugin](Example-mods-and-plugins) · **See also:** [Lag from a grid or a player](Lag-slow-grid), [Commands](Commands), [Find lag](Find-lag)
