# Lag from memory and garbage collection

**In short:** when the game stops for a moment and no list explains it, check whether memory cleaning is the cause, and find the code that makes the garbage.

The game makes many small objects in memory and throws them away. .NET, the system the game runs on, has a cleaner for this. It is called the **garbage collector**, or **GC**. When it cleans, it can stop the game for a moment.

The code that runs during the stop is usually not to blame. The code that made the garbage, earlier, is. So the normal lists often show nothing.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [Check whether it is memory](#check-whether-it-is-memory)
- [Find who makes the garbage](#find-who-makes-the-garbage)
- [What the numbers mean](#what-the-numbers-mean)
- [If it is not memory](#if-it-is-not-memory)
- [What to do about it](#what-to-do-about-it)

## Is it this kind of lag?

It may be when you see one or more of these:

- Short freezes, while sim speed is fine on average.
- **Frame worst** in a run is far above **Frame average**.
- The lists show nothing big, or something different each time.

> **Tip:** Was the freeze just after a player joined? That is most likely a [join hitch](Join-hitch). Was it at the moment of a save? Look for the **Save** line on the charts. It shows when **Range** is 6 hours or less.

## Check whether it is memory

**On the page:**

1. Click **Full charts** at the top of the page. A new window opens.
2. Find the chart **Garbage collections each second**. It has three lines. **Gen 2** is the full, slow kind of cleaning.
3. Compare it with the chart **Frame time**. If a slow frame comes at the same time as **Gen 2**, the cause is memory.
4. Did Monitor notice the lag? Open the **Incidents** tab and click **View**. In the table **Worst frames just before**, the column **GC** says `Gen 0`, `Gen 1` or `Gen 2` when there was cleaning in that frame. A dash means there was none.

**In chat,** type `!monitor status` and find **Memory**:

![Quasar's Chat page with the end of the reply to monitor status. Under Memory it says GC mode Workstation, Interactive, Gen 0/1/2 0 / 0 / 0 and Allocated 4382 KB/s.](images/chat-status.png)

*The end of a `!monitor status` reply on a test server. There was no cleaning in that second.*

| Line | Meaning |
|---|---|
| **GC mode** | How the server's .NET is set to clean |
| **Gen 0/1/2** | How many cleanings of each kind ran in the last second |
| **Allocated** | How much memory the game thread used up for new objects in that second |

The reply is about one second only. Type it a few times, or use the chart.

## Find who makes the garbage

This needs an extra measurement called **Who allocates**. It is off until you turn it on.

**On the page:**

1. Open the **Incidents** tab. The settings need permission to edit configs.
2. Open **Advanced**.
3. Turn on **Who allocates**.
4. Click **Save**.

![The Advanced settings with two switches, Not running and Who allocates, both on, and the button Save.](images/settings-advanced.png)

*The **Advanced** settings on a test server. Both extra measurements are on.*

5. Wait a minute. Then open the **Costs** tab. The table has a new column, **Alloc KB/f**.
6. Click the heading **Alloc KB/f** to put the biggest first.
7. Look at each list under **List**: **Scripts**, **Mods and plugins**, **Grids** and the others.

![The Costs tab with the list Mods and plugins. The column Alloc KB/f shows 1.5 for Mod: unnamed and 0.3 for Mod: WeaponCore.](images/costs-mods.png)

*The Mods and plugins list on a test server, with the column **Alloc KB/f**. The biggest is 1.5 KB per frame, which is very little.*

**In chat:**

1. Type `!monitor advanced allocs on`.
2. Wait a minute, then type `!monitor top allocs`. You see up to 5 rows for each kind of code.
3. For exact numbers, add `--alloc` to a list command, such as `!monitor scripts --alloc`. The list is then in order of memory.

`--alloc` works with `grids`, `blocktypes`, `blocks`, `players`, `factions`, `scripts`, `session`, `entities`, `logic`, `callbacks` and `mods`.

## What the numbers mean

**Alloc KB/f** is how many kilobytes of new memory the row uses in every frame. At 60 frames a second, 100 KB/f is about 6 MB each second.

- **Small Main, large Alloc KB/f:** this is what you are looking for. The code is quick itself, so the time lists don't show it, but it makes work for the cleaner.
- **All rows are small:** the garbage is not coming from code Monitor times.
- **n/a:** it couldn't be measured there. See [Not available](Advanced#not-available).

## If it is not memory

The game thread can also be stopped by something else: a lock, the disk, its own helper threads, or another program on the same machine. A second extra measurement, **Not running**, shows for how long.

1. Turn on **Not running** in the same place, or type `!monitor advanced notrunning on`.
2. Start a run on the **Runs** tab while it lags.
3. Read the tile **Not running**.

Near 0 means that the game thread was working the whole time, so the cause is in the lists. Several ms means that something held it up. [Advanced](Advanced#not-running) has a table of what each pattern means.

## What to do about it

1. **A script is at the top:** tell its owner. See [Lag from a slow script](Lag-slow-script).
2. **A mod or plugin is at the top:** check for an update, and send its author the numbers. See [Lag from a mod or a plugin](Lag-mod-or-plugin).
3. **Measure again** after the change.
4. **Turn both measurements off** when you are done. They cost a little while they are on. In chat: `!monitor advanced allocs off` and `!monitor advanced notrunning off`.

---

**Next:** [Advanced](Advanced) · **See also:** [Find lag](Find-lag), [The full charts](Lag-full-charts), [Glossary](Glossary)
