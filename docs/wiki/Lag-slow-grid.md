# Lag from a grid or a player

**In short:** find the grid that costs the most, see which of its blocks are slow, and find out whose it is.

A grid is any ship or station. It costs time in every frame, because its blocks have work to do. Most grids cost almost nothing. A few can cost a lot. Monitor ranks grids, and it can rank the same time by block type, by player and by faction.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [Find the grid](#find-the-grid)
- [What the numbers mean](#what-the-numbers-mean)
- [Find what is slow on that grid](#find-what-is-slow-on-that-grid)
- [Look by player or faction](#look-by-player-or-faction)
- [Grids that cost while their owner is offline](#grids-that-cost-while-their-owner-is-offline)
- [What to do about it](#what-to-do-about-it)

## Is it this kind of lag?

It probably is when you see one or more of these:

- On the **Overview** tab, the **Entities** band is the biggest.
- One grid stands far above the others in the **Grids** list.
- One player is far above the others in the **Players** list.
- The lag comes when a certain ship is near or in use.

> **Careful:** Two costs of a grid are in other lists. Scripts that run on a schedule are in the **Scripts** list. See [A script is not counted in its grid](Lag-slow-script#a-script-is-not-counted-in-its-grid). Physics is counted by cluster. See [Lag from physics](Lag-physics).

## Find the grid

**On the page:**

1. Open the **Costs** tab. **List** already shows **Grids**.
2. Read the top rows of the table. The costliest grid is first.
3. Look at the chart **The costliest grids over time**. It shows whether a grid became expensive at some moment. Pick a longer **Range** at the top of the page to look further back.
4. To be sure, open the **Runs** tab and click **Start run**. After 10 seconds, read the **Grids** list. It also shows each grid's owner and faction.

![The Costs tab with the list Grids. Both charts say there is nothing big enough to draw. The table starts with rotor-parent-2 at 0.04 main ms per frame.](images/costs-grids.png)

*A healthy Grids list on a test server. The costliest grid takes 0.04 ms per frame, so the charts say there is nothing to draw. On this server, no grid is a problem.*

**In chat:**

| Type | What you get |
|---|---|
| `!monitor top grids` | The latest background total, at once, with no run |
| `!monitor grids` | A 10-second run, then the 10 costliest grids |
| `!monitor grids --details` | The same, with each grid's id, owner and faction |
| `!monitor grids --gps` | The same, and GPS markers for you if you are in the game. `!monitor cleangps` removes them. |

## What the numbers mean

- **Main ms/f** is what the grid costs in every frame. A frame has 16.7 ms for everything. A grid with 1 ms or more is worth a look.
- **Work ms/f** is time on helper threads. It doesn't slow the frame by itself.
- **Peak ms** is the slowest single call. A small Main with a big Peak causes stutters.
- **Thread** says where the time was. See [Thread tracking](Thread-tracking).

## Find what is slow on that grid

**On the page, for one grid:**

1. In Quasar's menu, open **Entities**. The column **ms/f** shows the cost of the 20 costliest grids. A dash means the grid isn't one of them.
2. Find your grid. You can type its name in the search field.
3. Click **Profile** in its row. You see "Measuring this grid for 10 seconds."
4. Click **Open the Runs tab**. The page may show an older run at first. When the 10 seconds are over, a new row is at the top of the list. Click **View** in that row.
5. Read **Block types** and **Block definitions** in the result.

![Quasar's Entities page after a click on Profile. The row of the grid pb-combined says Measuring this grid for 10 seconds, with the link Open the Runs tab.](images/entities-profile.png)

*The Entities page on a test server, just after a click on **Profile** for the grid `pb-combined`.*

**In chat,** with the id from `!monitor grids --details`:

```text
!monitor blocktypes --grid=ID
!monitor blocks --grid=ID
```

If you sit at the controls of the grid, you can type `--this` in place of `--grid=ID`.

**The two lists:**

- **Block types** groups blocks by the game's kind, such as `MyMotorStator` for rotors. The names are the game's code names.
- **Block definitions** uses the exact block, such as `LargeStator`. A large rotor and a small rotor are two rows.

![The Costs tab with the list Block types. MyMotorStator is at the top with 0.06 main ms per frame, 6 calls per frame.](images/costs-block-types.png)

*The Block types list for the whole test server. Rotors (`MyMotorStator`) are at the top, with 0.06 ms per frame.*

A block type at the top doesn't have to be slow itself. There may just be many of them.

## Look by player or faction

A player with many small grids can cost more than one big ship.

- **On the page:** on the **Costs** tab, pick **Players** or **Factions** under **List**.
- **In chat:** `!monitor players` or `!monitor factions`. To see the grids of one player, type `!monitor grids --player=NAME`.

![The Costs tab with the list Players. LivePlayer is first with 0.09 main ms per frame, and a line chart shows that player over time.](images/costs-players.png)

*The Players list on a test server. **Nobody** is the row for blocks that no player owns.*

A player's cost is the cost of the blocks they own, on all grids.

## Grids that cost while their owner is offline

1. Open the **World** tab.
2. Look for **Costing time while offline**, under the charts and the block type table.

It lists owners who are not online, but whose blocks still take time. It only looks at the 20 costliest owners. If the list isn't there, none of those 20 is offline.

## What to do about it

1. **Talk to the owner.** Give them the name of the grid and the block type at the top. Players can check their own grids with `!monitor mine` and `!monitor test`. See [Check your own grids](Lag-your-own-grids).
2. **Have fewer of the block type at the top,** or turn off the ones that do nothing.
3. **Check the scripts on the grid.** See [Lag from a slow script](Lag-slow-script).
4. **Is the grid not used at all?** Ask the owner whether it can go.
5. **Measure again** and compare. On the **Runs** tab, open the new run and click **Compare** next to the old one.

---

**Next:** [Lag from physics](Lag-physics) · **See also:** [Find lag](Find-lag), [Lag from a slow script](Lag-slow-script), [Grids and players example](Example-grids-and-players)
