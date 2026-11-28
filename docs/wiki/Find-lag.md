# Find lag: start here

Lag means the server cannot finish its work in time. The game wants 60 frames every second. Each frame has about 16.7 ms. When the work in a frame takes longer, frames come late, sim speed drops below 1.00, and players see rubberbanding, slow blocks and late hits.

Monitor tells you which part of the work is too big. This page shows the method. The pages it links to show the same method for each kind of lag, with replies you can compare with your own.

The numbers in the examples come from a small example server with 39 grids and 28 programmable blocks. Its sim speed is 1.00, so it does not lag. It is good for learning, because every list has something in it. Where an example uses made-up numbers, the page says so.

## The one rule

**Read the Main column first.** Main is time on the game thread, in milliseconds per frame (ms/f). Only game thread time can slow a frame. Work is time on other threads. It helps to know about, but it does not slow the frame by itself. See [Thread tracking](Thread-tracking).

A frame has about 16.7 ms. A row with **Main 1.20** takes 1.20 ms of every frame, which is 7% of that budget. The **Frame** column shows Main as a share of the average frame the server really took.

## The method

1. **Look at the whole frame.** Type `!monitor status`. It shows where the frame time goes, by large part.
2. **Run a measurement.** Type `!monitor diagnose`. It times every call for 10 seconds and shows the top of every list.
3. **Follow the biggest number down.** Each list answers a different question. Pick the list that holds the biggest part, then open that list with its own command, and then look inside the method.

You do not have to know where to look. Start at step 1, and let the biggest number lead you.

## An example, from the frame to the cause

### Step 1: the frame

```text
!monitor status
```

```text
### Status
`Sim speed` **1.00**
`Frame p50` **4.71 ms**
`Frame p95` **15.56 ms**
`Frame max` **16.22 ms**
**Where the frame went**
> `ms/f` Part
> `0.02` Plugins
> `5.69` Session
> `5.67`  Components
> `1.28`   Physics
> `0.08`   Entities before
> `0.05`   Entities after
```

Indented parts are inside the part above them. **Session** is 5.69 ms, and almost all of it is **Components** (5.67 ms). Physics is only 1.28 ms. So the large part is something inside Components, and it is not physics.

### Step 2: the measurement

```text
!monitor diagnose
```

The reply has a list for each kind of cause. Three of them matter here:

```text
**Top session components**
> `Main Frame Work Peak On` Component
> `4.30 62.1% 0.00 13.85 M` Sandbox.Game.World.MySector
> `1.35 19.6% 0.00 3.00 M` Sandbox.Engine.Physics.MyPhysics
> `0.07 1.0% 0.00 1.93 M` VRage.Game.Components.Session.MyEntityComponentUpdater
**Top mods and plugins**
> `Main Frame Work Peak On` Mod or plugin
> `5.76 83.3% 0.01 13.85 M` Game
> `4.15 60.1% 0.00 12.63 M` Mod: unnamed
**Top scripts**
> `Main Frame Work Peak On` Script
> `1.20 17.4% 0.00 12.54 M` 'pb-instant' in 'pb-instant'
> `1.20 17.3% 0.00 12.63 M` 'pb-zone-instant' in 'pb-zone-safe'
> `0.61 8.8% 0.00 0.96 M` 'pb-average' in 'pb-average'
> `0.15 2.2% 0.00 1.81 M` 'pb-single' in 'pb-single'
```

How to read it:

- **MySector** uses 4.30 ms, 62% of the frame. It is the large part from step 1.
- **Mod: unnamed** uses 4.15 ms, almost the same as MySector, so nearly all of MySector's time is in this one group. `!monitor mods` lists what is inside a group. Here it holds a single part, `MyIngameScriptComponent`, which is what runs programmable blocks.
- **Top scripts** names the scripts. Two of them use 1.20 ms each. Their **Peak** is 12.5 ms: when one of them runs, it takes 12.5 ms in one go, which is most of a whole frame.

That is the answer: two scripts, `pb-instant` and `pb-zone-instant`. Look at them more closely on [Lag from a slow script](Lag-slow-script).

### Step 3: the owner

```text
!monitor grids --details
```

Each grid row gets its id, its owner and its faction, for example `pb-single #510000000000000059 (LivePlayer [<no faction>])`. Now you know who to ask.

## Which page to read

| What you see | Read |
|---|---|
| Scripts at the top, or a spike every few seconds | [Lag from a slow script](Lag-slow-script) |
| One grid, or a player's grids, at the top | [Lag from a grid or a player](Lag-slow-grid) |
| A mod or a plugin at the top | [Lag from a mod or a plugin](Lag-mod-or-plugin) |
| Physics is the biggest part of the frame | [Lag from physics](Lag-physics) |
| Sim speed is 1.00 but players rubberband | [Lag from the network](Lag-network) |
| Frames that stop for a moment, then carry on | [Lag from memory and garbage collection](Lag-memory-and-gc) |
| It only lags sometimes, or at night | [Lag that comes and goes](Lag-comes-and-goes) |
| You want to see into one method | [Look inside a method](Lag-look-inside) |
| You want to see everything at once, over time | [The full charts](Lag-full-charts) |
| You are a player and want to check your own grids | [Check your own grids](Lag-your-own-grids) |

## Background numbers and runs

Monitor gives two kinds of numbers. Know which one you are reading.

| | Background numbers | A run |
|---|---|---|
| Where | `!monitor top ...`, the charts, the Costs tab | `!monitor diagnose`, `grids`, `scripts` and the other lists, the Runs tab |
| How | Monitor times a few calls at a time, all the time, at almost no cost | Monitor times every call for 10 seconds or more |
| Good for | Trends, and finding out what changed | Settling what the cause is, with exact numbers |
| Cost | Almost nothing | A little. Frames are slower while it runs. |

Use background numbers to look around and to look back in time. Use a run to be sure.

## When the server is already lagging

If the server lags right now, run `!monitor diagnose` straight away. Do not wait for it to get better. Monitor keeps measuring through the worst lag, and its own cost is small.

If you were not there when it lagged, open the **Incidents** tab. Monitor noticed the lag, gathered evidence at that moment, and kept it. See [Lag that comes and goes](Lag-comes-and-goes).
