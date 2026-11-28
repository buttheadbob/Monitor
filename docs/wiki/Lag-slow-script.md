# Lag from a slow script

Programmable block scripts are one of the most common causes of lag, because a player can write a script that does a lot of work and then forget about it. Monitor times every programmable block on its own, so a slow script has a name.

## Find the scripts

```text
!monitor scripts
```

This times every call for 10 seconds, then lists the costliest programmable blocks. Each row is written `'block name' in 'grid name'`. From the example server:

```text
### Scripts
`Measured ` **10.0 s**
`Frames ` **601**
`Sim speed ` **1.00**
`Frame avg ` **6.75 ms**
`Frame worst ` **17.18 ms**
> `Main Frame Work Peak On` Script
> `1.20 17.8% 0.00 13.75 M` 'pb-zone-instant' in 'pb-zone-safe'
> `1.20 17.8% 0.00 12.70 M` 'pb-instant' in 'pb-instant'
> `0.61 9.1% 0.00 0.95 M` 'pb-average' in 'pb-average'
> `0.15 2.2% 0.00 1.93 M` 'pb-zone-open' in 'pb-zone-open'
> `0.15 2.2% 0.00 1.72 M` 'pb-caller-slow' in 'pb-caller'
> `0.15 2.2% 0.00 1.90 M` 'pb-zone-slow' in 'pb-zone-safe'
> `0.15 2.2% 0.00 1.75 M` 'pb-single' in 'pb-single'
> `0.15 2.2% 0.00 2.09 M` 'pb-outlier' in 'pb-average'
> `0.06 0.9% 0.00 0.68 M` 'pb-combined-3' in 'pb-combined'
> `0.06 0.9% 0.00 0.81 M` 'pb-combined-1' in 'pb-combined'
```

**Main** is how much each script costs in every frame, on average. **Frame** is that as a share of the frame. **Peak** is the slowest single run of that script, in ms.

## Read Main and Peak together

The two numbers together tell you what kind of slow script you have.

**A steady script.** `pb-average` has Main 0.61 and Peak 0.95. Its slowest run is only a little more than its average, so it costs about 0.6 ms in every frame. It never hurts one frame badly, but it takes 9% of the frame all the time. Fix it by making it do less, or run less often.

**A spiky script.** `pb-instant` has Main 1.20 and Peak 12.70. Its slowest run is ten times its average, so it cannot be running every frame. It runs now and then, and one run takes 12.7 ms, which is most of a whole frame (16.7 ms). Players can see a stutter each time it runs. Its average looks harmless, and the Peak is what shows the problem.

**A script that is slow only now and then.** `pb-outlier` has Main 0.15 and Peak 2.09. Its slowest run is about 14 times its average, so most runs are far faster than the worst one. If sim speed dips on a regular beat, look at the Peak column for the script with the biggest Peak compared with its Main.

A good habit: after you find the script with the biggest Main, also look down the list for the biggest Peak. They are often two different scripts.

## Many small scripts

`pb-combined-1` and `pb-combined-3` each cost 0.06 ms, which is nothing alone. The grid `pb-combined` holds six scripts like them. Six scripts at 0.06 ms is 0.36 ms for one grid. When a grid has many programmable blocks, add up its rows.

To list only the scripts of one grid or one player:

```text
!monitor scripts --grid=ID
!monitor scripts --player=NAME
```

You get a grid's id from `!monitor grids --details`, shown as `#510000000000000059` after the grid's name.

## Who owns it

Once you know the script, find out who to ask.

```text
!monitor grids --details
```

```text
> `0.00 0.0% 0.00 0.02 M+W` pb-single #510000000000000059 (LivePlayer [<no faction>])
> `0.00 0.0% 0.00 0.01 M+W` pb-caller #510000000000000056 (LiveCaller [<no faction>])
> `0.00 0.0% 0.00 0.01 M+W` pb-unowned #510000000000000087 (no owners)
```

Each grid shows its id, its owner and its faction. A grid with no owner reads `(no owners)`. An admin in the game can add `--gps` to `!monitor grids`, and Monitor sends GPS markers for the grids in the list. Remove them again with `!monitor cleangps`. A list shows 10 rows. Add `--top=30` to see more, up to 50.

## A script is not counted in its grid

This surprises people, so look at it once. The grid list does not show the cost of a script that runs on its own schedule (a script set to run every 1, 10 or 100 ticks). From the same run as the list above:

```text
!monitor grids
> `Main Frame Work Peak On` Grid
> `0.01 0.1% 0.00 0.05 M` rotor-parent-2
> `0.00 0.0% 0.00 0.02 M+W` pb-single
```

The grid `pb-single` reads 0.00, while its script `pb-single` costs 0.15 ms in the Scripts list. The game runs those scripts from its own script component, not from the grid's update, so the time lands in the Scripts list. In `!monitor mods` it is under **Mod: unnamed**, as the part `MyIngameScriptComponent`.

So when the frame is slow and the grid list looks empty, check `!monitor scripts`. Do not add the script list to the grid list.

## Where else a script shows

Look at where the same cost appears in other lists, so you can recognise it when you meet it first in one of them:

| List | What you see |
|---|---|
| `!monitor session` | `MySector` takes most of the frame here, and its time is almost the same as the scripts' time. |
| `!monitor mods` | **Mod: unnamed**, with `MyIngameScriptComponent` under it. |
| `!monitor scripts` | The scripts by name. This is the list to use. |
| `!monitor status` | **Session** and **Components** are large, and Physics and Entities are small. |

## What it allocates

A script can also make memory garbage, which later causes a pause. That needs the Advanced measurement **Who allocates**, which is off until you turn it on. See [Lag from memory and garbage collection](Lag-memory-and-gc).

## What to do next

- Tell the owner which script it is, and show them its row. A script that must run every tick can often run every 10 or 100 ticks. A script that does a large task in one run can split it over several runs.
- In Quasar, the **Entities** page has a **Profile** button next to each grid. It times that one grid for 10 seconds.
- To see what a script spends its time on, see [Look inside a method](Lag-look-inside).
- To see whether the script was always like this, use the **Compare** tab, or see [Lag that comes and goes](Lag-comes-and-goes).
