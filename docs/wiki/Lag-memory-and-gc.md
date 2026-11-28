# Lag from memory and garbage collection

Some lag is not slow code. It is a pause. The game makes small temporary objects all the time, and when there are too many, the .NET garbage collector (GC) stops the game for a moment to clean them up. Players feel a freeze, then it carries on. The frame lists often look fine, because the code that was running during the pause is usually not the cause. The code that made the garbage, earlier, is.

Signs of this kind of lag:

- Sim speed is fine on average, but there are short freezes, with long frames in between.
- The worst frame, **Frame max** or **Frame worst**, is far above the average frame.
- The lists show nothing large, or they show something different each time.

## The first look

`!monitor status` has a **Memory** part:

```text
**Memory**
`GC mode ` **Workstation, Interactive**
`Gen 0/1/2` **0 / 0 / 0**
`Allocated` **4337 KB/s**
```

- **GC mode** is the server's .NET garbage collection setting. See the [Glossary](Glossary).
- **Gen 0/1/2** is how many garbage collections of each kind ran in the last second. Gen 2 is the full, slow one. A server that shows Gen 2 collections often is pausing often.
- **Allocated** is the memory the server allocated in that second.

On the example server there were no collections in that second, so it reads `0 / 0 / 0`.

The full board in Quasar (the **Full charts** button) has a chart called **Garbage collections each second**. If its Gen 2 collections line up with the freezes, the cause is memory.

## Who makes the garbage

To find out which code allocates, turn on the Advanced measurement **Who allocates**. It is off by default, and while it is off it costs nothing.

```text
!monitor advanced allocs on
```

```text
Who allocates is on until the server restarts, or until Quasar sends its settings again. See it with !monitor top allocs, or add --alloc to a run.
```

In Quasar, open the **Incidents** tab, open **Advanced**, tick it and click **Save**, and the setting stays after a restart. See [Advanced](Advanced).

### In a run

Add `--alloc` to a list command. The list is ordered by memory allocated, in KB per frame:

```text
!monitor scripts --alloc
```

```text
### Scripts
`Not running` **0.70 ms/f**
*Every call was timed.*
> `Alloc KB/f Main Work` Script
> ` 0.2 0.15 0.00` 'pb-outlier' in 'pb-average'
> ` 0.2 0.61 0.00` 'pb-average' in 'pb-average'
> ` 0.2 0.00 0.00` 'pb-update1' in 'pb-timed'
> ` 0.0 0.00 0.00` 'pb-fault' in 'pb-fault'
> ` 0.0 0.15 0.00` 'pb-single' in 'pb-single'
> ` 0.0 1.20 0.00` 'pb-instant' in 'pb-instant'
*Alloc KB/f is KB allocated per frame. Main and Work are ms/f.*
```

**Alloc KB/f** is kilobytes allocated in every frame. At 60 frames a second, 100 KB/f is about 6 MB of garbage every second. On the example server the largest is 0.2 KB/f, which is nothing, so no script here makes garbage.

What to look for on a real server: a row with a **small Main but a large Alloc KB/f**. It runs quickly, so it never shows in the time lists, but it makes work for the garbage collector. That row is the likely cause of the pauses.

The same option works on `grids`, `blocktypes`, `blocks`, `players`, `factions`, `session`, `entities`, `logic`, `callbacks` and `mods`.

### In the background

```text
!monitor top allocs
```

This shows the code that allocated the most in the latest background total, up to 5 rows each for grids, block types, scripts, session components, game logic, callbacks and mods. Right after you turn the measurement on, it says so:

```text
Who allocates is on. The first total that measures it arrives within a minute.
```

Wait a minute and type it again.

On the **Costs** tab in Quasar, the **Alloc KB/f** column shows the same over time. Choose **Order: Allocations** to put the biggest first.

![The Costs tab ordered by allocations](images/advanced-costs-allocations.png)

*The Costs tab with the order set to allocations. This picture uses made-up data.*

## Was the game thread held up?

If the frame is slow and no list explains it, the game thread may have been stopped by something else. The second Advanced measurement, **Not running**, shows how long it was off its CPU core in the middle of a frame, for any reason: waiting for its own worker threads, a lock, the disk, a garbage collection, or the machine being busy.

```text
!monitor advanced notrunning on
```

Runs then show a **Not running** figure. In the reply above it reads `0.70 ms/f`. That is the time per frame the game thread was not on its core. A value near 0 means the game thread kept working all the time, so look in the lists for the cause. A value of several ms, mostly during lag, means something held it up. [Advanced](Advanced#not-running) has a table of what each pattern means.

## Turn them off again

Both measurements cost something while they run, so turn them off when you have your answer:

```text
!monitor advanced allocs off
!monitor advanced notrunning off
```

```text
Who allocates is off.
```

## A short checklist

1. `!monitor status`: is **Frame max** far above the average, and are there Gen 2 collections?
2. `!monitor advanced allocs on`, wait a minute, then `!monitor top allocs`.
3. Find the row with the large **Alloc KB/f**. Use `--alloc` on the list it belongs to for exact numbers.
4. If the cause is a script or a mod, see [Lag from a slow script](Lag-slow-script) or [Lag from a mod or a plugin](Lag-mod-or-plugin).
5. `!monitor advanced allocs off`.
