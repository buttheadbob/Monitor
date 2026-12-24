# Lag from a slow script

**In short:** find the programmable block that costs the most, see whether it is slow all the time or only now and then, and find out who to ask.

A programmable block runs a script that a player wrote or copied. The game runs scripts on the [game thread](Glossary), so a slow one makes every player wait. Monitor times each programmable block on its own.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [Find the script](#find-the-script)
- [What the numbers mean](#what-the-numbers-mean)
- [Find who owns it](#find-who-owns-it)
- [What to do about it](#what-to-do-about-it)
- [A script is not counted in its grid](#a-script-is-not-counted-in-its-grid)

## Is it this kind of lag?

It probably is when you see one or more of these:

- On the **Overview** tab, the **Session components** band is the biggest.
- The server stutters on a regular beat, for example every few seconds.
- The **Grids** list is almost empty, but the server is slow.
- The **Mods** tab has a large row **Mod: unnamed**, and its part is `MyIngameScriptComponent`. That is the part of the game that runs scripts.

## Find the script

**On the page:**

1. Open the **Costs** tab.
2. Under **List**, pick **Scripts**. You see the costliest scripts now, a chart of them over time, and a table.
3. Read the top rows. Each one is written `'block name' in 'grid name'`.
4. To be sure, open the **Runs** tab and click **Start run**. After 10 seconds, read the **Scripts** list in the result.

![The Costs tab with the list Scripts. A ring chart and a line chart show the costliest scripts, and the table below has pb-instant at 1.22 main ms per frame with a peak of 19.70.](images/costs-scripts.png)

*The Scripts list on a test server. Two scripts cost about 1.2 ms per frame each. Their **Peak ms** is over 18, and they run only about once in ten frames (**Calls/f** 0.1).*

**In chat:**

```text
!monitor scripts
```

This times every call for 10 seconds and lists the 10 costliest scripts. For more rows, add `--top=30`. The most is 50. To list the scripts of one grid or one player:

```text
!monitor scripts --grid=ID
!monitor scripts --player=NAME
```

## What the numbers mean

- **Main ms/f** is what the script costs in every frame, on average.
- **Peak ms** is its slowest single run.
- **Calls/f** is how often it runs. 1 is every frame. 0.1 is about once in ten frames.

Read Main and Peak together. They tell you what kind of slow script you have. These examples are from the picture above.

| Kind | Main | Peak | What players feel |
|---|---|---|---|
| **Steady**, like `pb-average` | 0.65 | 2.52 | It takes a little from every frame. It runs in every frame, so the cost never stops. |
| **Spiky**, like `pb-instant` | 1.22 | 19.70 | Most frames are fine. When it runs, it can take longer than a whole frame (16.7 ms), so the game stutters. |
| **Small** | 0.07 | 1.77 | Nothing. But six of them on one grid add up. |

> **Tip:** The script with the biggest Main and the one with the biggest Peak are often two different scripts. Click the **Peak ms** heading to put the biggest Peak first.

Does one grid have many programmable blocks? Add up its rows. In the picture, the grid `pb-combined` has several small scripts of about 0.07 ms each.

## Find who owns it

You know the grid's name from the row. Now find its owner:

- **On the page:** in Quasar, open **Entities** and type the grid's name in the search field. The table has an **Owner** column.
- **In chat:** type `!monitor grids --details --top=50`. Each grid shows its id after `#`, then its owner and faction. A grid nobody owns shows `(no owners)`. If the grid isn't in the list, use the **Entities** page.

An admin in the game can type `!monitor grids --gps --top=50` to get GPS markers for the grids in the list. `!monitor cleangps` removes them.

## What to do about it

1. **Tell the owner.** Name the block and the grid, and give them the row with its numbers. They may not know the script is slow.
2. **Ask them to run it less often.** A script that runs in every frame can often run every 10 or 100 frames instead.
3. **Ask them to split the work.** A script with a big Peak does too much in one go. It can do a part of the work in each run.
4. **Turn the block off for a moment** and measure again. If the lag stops, you have your proof.
5. **Compare.** On the **Runs** tab, open the new run and click **Compare** next to the old one.

Players can check their own scripts with `!monitor test`. Send them to [Check your own grids](Lag-your-own-grids).

A script can also make a lot of memory garbage, which makes the game pause later. See [Lag from memory and garbage collection](Lag-memory-and-gc).

## A script is not counted in its grid

A script that runs by itself on a schedule (every 1, 10 or 100 frames) does **not** show in its grid's cost. The game runs these scripts from its own script component, and not from the grid.

An example from the test server: the script `pb-instant` costs 1.22 ms per frame in the **Scripts** list. The grid it sits on costs 0.01 ms in the **Grids** list.

So:

- When the server is slow and the **Grids** list looks empty, look at **Scripts**.
- Don't add the two lists together.

<details><summary>Where the same time shows in other lists</summary>

| List | What you see |
|---|---|
| **Scripts** (`!monitor scripts`) | The scripts by name. Use this one. |
| **Session components** (`!monitor session`) | `MySector` is large. Script time is inside it. |
| **Mods and plugins** (`!monitor mods`) | **Mod: unnamed**, with the part `MyIngameScriptComponent` |
| `!monitor status` | **Session** and **Components** are large, while Physics and Entities are small |

</details>

---

**Next:** [Lag from a grid or a player](Lag-slow-grid) · **See also:** [Find lag](Find-lag), [Check your own grids](Lag-your-own-grids), [Commands](Commands)
