# Thread tracking

**In short:** this page explains the **Thread** column. It tells you whether something slows the server directly, or works beside it.

A **thread** is a line of work that a computer does step by step. The server has many of them at the same time:

- The **game thread** (also called the main thread) runs each [frame](Glossary#frame), one after the other. There is only one.
- **Worker threads** are helpers. They do parts of the work at the same time, on other cores of the processor.

## On this page

- [Why it matters](#why-it-matters)
- [Main, Worker or Mixed](#main-worker-or-mixed)
- [Where you see it](#where-you-see-it)
- [Are the workers holding up the server?](#are-the-workers-holding-up-the-server)
- [Thread changes](#thread-changes)
- [Good to know](#good-to-know)

## Why it matters

- **Game thread time slows the server directly.** A grid that takes 3 ms on the game thread makes every frame 3 ms longer.
- **Worker time runs beside it.** It slows a frame only when the game thread has to wait for the workers.

So when you look for lag, read **Main** first, and **Work** second.

## Main, Worker or Mixed

Each row in a list has a label:

| On the page | In chat | Meaning |
|---|---|---|
| **Main** | `M` | Its time is on the game thread |
| **Worker** | `W` | Its time is on worker threads |
| **Mixed** | `M+W` | It uses both. Each side has at least 5% of its time. |
| (empty) | `-` | No time was recorded |

A side with less than 5% doesn't count.

![A list of grids. Some rows have the label Main with a full blue bar. Others have the label Mixed with a bar that is part blue and part grey.](images/costs-grids.png)

*The Grids list on a test server. The blue part of the bar is game thread time. The grey part is worker time. `pb-light` is Mixed, and `rotor-parent-2` is Main.*

<details><summary>Examples with numbers</summary>

| Main ms/f | Work ms/f | Label | Why |
|---|---|---|---|
| 1.20 | 0.03 | Main | Work is 2.4% of the total |
| 0.01 | 0.71 | Worker | Main is 1.4% of the total |
| 0.05 | 0.91 | Mixed | Main is 5.2% of the total |
| 0.00 | 0.00 | (empty) | There is nothing to go by |

</details>

## Where you see it

- **On the page:** the column **Thread** in the lists on **Costs**, **Mods**, **Network**, **Runs**, **Incidents** and **Inside**. Hold the mouse over the bar to see both times.
- **In chat:** the column `On`.
- **In a copied run:** **Copy as text** puts `M`, `W` or `M+W` at the start of each row.
- **On the Tree tab:** everything there is game thread time. **Thread** says where the game thread is waiting for others:

| Thread column on the Tree tab | On which rows |
|---|---|
| **Main, waits on workers** | **Task wait**, and the two rows **Parallel** |
| **Main, waits on physics threads** | **Step**, under **Physics** |

![The Tree tab. The row Step says Main, waits on physics threads. The two rows Parallel say Main, waits on workers.](images/tree.png)

*The Tree tab on a test server, with the **Thread** column on the right.*

These have no label: physics clusters, because each one is timed alone with all physics threads, the list of messages sent (RPCs sent), and chat lists in order of memory.

## Are the workers holding up the server?

Every run answers this. Look at two tiles on the **Runs** tab:

| Tile | Meaning |
|---|---|
| **Main waiting** | How long the game thread waited for workers in each frame. It can read a little high. |
| **Parallel work** | The time of all workers in the game's parallel updates, added up. This is not frame time. |

- **Main waiting is large:** the workers hold up the server. Look for rows with the label **Worker** or **Mixed** and a high **Work ms/f**.
- **Main waiting is small:** the workers are not the problem, however big **Parallel work** is.

In the chat reply the same two numbers are called `Main waiting` and `Parallel work`.

## Thread changes

Sometimes work moves. For example, a grid's work can move from the worker threads to the game thread. Then the server gets slower, and the grid doesn't do more than before.

Monitor watches for this:

1. When something moves and stays moved, you see it on the **Overview** tab under **Thread changes**. An example: "Grid Miner moved from worker threads to the game thread".
2. The charts have a dashed line at that time. The legend calls it **Thread jump**.

A thread change never starts an alert or a run. Only game thread time can do that.

<details><summary>The exact rules</summary>

- Monitor checks grids, block types, blocks, entity types, session components, game logic, callbacks, scripts, RPCs, mods and the parts of mods.
- A change counts when the new label holds for two background totals in a row. That is about one minute.
- Rows with less than 1 microsecond (a thousandth of a ms) per frame are left out.
- One background total lists up to 40 changes, the costliest first. If there are more, you see, for example, "3 more thread changes not listed".
- A new name can show as `#` and a number, for example "Grid #81234". The name appears when that grid shows up in a normal list.

</details>

## Good to know

- The label comes from what was measured. The game may run the same kind of block on another thread the next time.
- **Work** can be more than a whole frame, because it adds up the time of all workers.
- The API has the label too, as `MonitorThread`. See [API](API).

---

**Next:** [Find lag](Find-lag) · **See also:** [Reading the pages](Reading-the-pages), [Advanced](Advanced), [Glossary](Glossary)
