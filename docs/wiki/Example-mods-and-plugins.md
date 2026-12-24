# Example: track a mod or a plugin

**In short:** this page shows how to find out which mod or plugin costs your server time, when it became slow, and which part of it is slow.

The replies and pictures come from a small test server. It runs the Workshop mod WeaponCore, and a plugin called Example plugin that was made to cost 2 ms in every [frame](Glossary#frame), so there is something to find.

New to Monitor? Start with [Find lag](Find-lag).

## On this page

- [The plan, in five steps](#the-plan-in-five-steps)
- [Step 1: find the costliest](#step-1-find-the-costliest)
- [Step 2: see when it became slow](#step-2-see-when-it-became-slow)
- [Step 3: see which part is slow](#step-3-see-which-part-is-slow)
- [Step 4: compare before and after](#step-4-compare-before-and-after)
- [Step 5: do something about it](#step-5-do-something-about-it)
- [What the names mean](#what-the-names-mean)
- [More ways to look](#more-ways-to-look)

## The plan, in five steps

1. Type `!monitor mods`. Find the row with the biggest **Main**, and the row with the biggest **Peak**.
2. Open the **Mods** tab in Quasar. Find the moment its line stepped up.
3. Open its row with the arrow. The parts tell you which piece of the mod or plugin it is.
4. On the **Compare** tab, compare before and after that moment.
5. Update it, turn it off, or tell its author.

## Step 1: find the costliest

You type:

```text
!monitor mods --secs=10
```

Monitor times every call for 10 seconds, then answers. After the facts about the run comes this table:

```text
> `Main  Frame  Work   Peak  On` Mod or plugin
> `9.33  62.2%  0.03  46.02   M` Game
> `5.12  34.1%  0.00  46.02   M`  Sandbox.Game.World.MySector
> `3.83  25.5%  0.00  33.84   M`  Sandbox.Engine.Physics.MyPhysics
> `0.21   1.4%  0.00   1.96   M`  VRage.Game.Components.Session.MyEntityComponentUpdater
> `4.56  30.4%  0.00  45.25   M` Mod: unnamed
> `4.56  30.4%  0.00  45.25   M`  Sandbox.Game.EntityComponents.MyIngameScriptComponent
> `2.41  16.1%  0.00  17.16   M` Plugin: Example plugin
> `2.41  16.1%  0.00  17.16   M`  SenX.Monitor.LiveProbe.LiveProbePlugin
> `0.05   0.3%  0.00   1.43   M` Mod: WeaponCore - 3.0
> `0.00   0.0%  0.00   0.05   M` Mod: MagnetarMod
> `0.00   0.0%  0.00   0.00   M` Plugin: LinuxCompat
> `0.00   0.0%  0.00   0.00   M` Plugin: Error Reporting
> `0.00   0.0%  0.00   0.00   M` Plugin: SenX.Monitor.QuasarCompanion
> `0.00   0.0%  0.00   0.00   M` Plugin: DotNetCompat
```

Read it row by row:

| Row | What it tells you |
|---|---|
| `Plugin: Example plugin` | It takes 2.41 ms in every frame, 16.1% of the frame. The row under it is its one part, the plugin's own class. **This is the row to act on.** |
| `Mod: WeaponCore - 3.0` | It takes 0.05 ms. It is a large mod, but here it costs almost nothing. |
| `Mod: unnamed` | The game's own part that runs programmable blocks. Its 4.56 ms is the cost of the scripts. See [Lag from a slow script](Lag-slow-script). |
| `Game` | The game's own code, with its three costliest parts under it. |
| The rows at 0.00 | They cost nothing you can measure. |

Three things to know:

- **Main** is time on the game thread. Only this can slow a frame. A frame has 16.67 ms.
- **Peak** is the slowest single call. A mod with a small Main and a large Peak causes stutters.
- Rows can overlap. The scripts are counted under `Mod: unnamed` and also inside `MySector`. Don't add the rows up.

> **Tip:** the server is already struggling? Type `!monitor top mods`. It reads the latest background total, so it costs nothing.

<details><summary>A reply to !monitor top mods</summary>

```text
### Background mods and plugins
*Taken 20 s ago. A run gives accurate numbers.*
> `Main  Work   Peak  On` Name
> `5.31  0.00  32.32   M` Mod: unnamed
> `4.74  0.00  16.29   M` Plugin: Example plugin
> `0.06  0.00   3.18   M` Mod: WeaponCore - 3.0
> `0.00  0.00   1.05   M` Plugin: Error Reporting
> `0.00  0.00   0.05   M` Mod: MagnetarMod
> `0.00  0.00   0.00   -` Plugin: LinuxCompat
> `0.00  0.00   0.00   -` Plugin: SenX.Monitor.QuasarCompanion
> `0.00  0.00   0.00   -` Plugin: DotNetCompat
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded.*
```

The first note says how old the total is. These numbers are estimates. This total is from another moment than the run above, so the numbers differ.

</details>

## Step 2: see when it became slow

1. Open **Monitor** in Quasar's menu.
2. Click the **Mods** tab.
3. Pick a longer time in **Range** if the problem is older than an hour.
4. Look at the chart. A line that steps up is a mod or plugin that became slower.

![The Mods tab. A line chart of the costliest six, a table of mods and plugins, and below it the parts of the row that is open, Plugin: Example plugin. Its line steps up from 0 to 2 ms at about 13:22, and to 12 ms at 13:30.](images/mods.png)

*A test server. The row Plugin: Example plugin is open, so a second chart below shows the class inside it.*

In this picture:

- The line of `Plugin: Example plugin` is at 0 until about 13:22. Then it steps up to 2 ms. That is when it became slow.
- At 13:30 it jumps to 12 ms for about a minute. The dashed red line there is **Lag**: Monitor noticed it.
- The line of `Mod: unnamed` stays the same. So the scripts are not what changed.

The dashed lines mark events, such as a save, a run or lag. If a step lines up with a restart or with a plugin or mod change, an update may be the cause.

## Step 3: see which part is slow

1. In the table on the **Mods** tab, click the small arrow in front of the mod or plugin.
2. Scroll down to **Where ... spends its time**. It has a chart and a table of its parts.
3. Click **Look inside** next to a part. This opens the **Inside** tab, which shows what that part calls.

You need the CanControlServers permission for **Look inside**. [Example: which method is slow](Example-method-calls) goes on from here.

## Step 4: compare before and after

You changed something and want to know what it did. The **Compare** tab puts two stretches of time side by side.

1. Click the **Compare** tab.
2. In **Around**, pick an event, such as a restart. Monitor fills in the times before and after it. **Minutes each side** sets how long each side is.
3. Or set the four times yourself, from **Before, from** to **After, to**.
4. Click **Compare**.

![The Compare tab. Four tiles compare before and after: sim speed 1.00 to 0.94, frame average 10.6 to 14.0 ms, frame worst 90 to 79 ms, available 6.2 to 3.8 ms. Below, lists for the frame, grids, players and more.](images/compare.png)

*A test server, 30 minutes before and after an event at 13:30.*

Read it from the top:

- **Sim speed** went from 1.00 to 0.94, which is worse.
- **Frame average** went from 10.6 to 14.0 ms. The server needs 3.4 ms more for each frame.
- **Available**, the time left in a frame, went from 6.2 to 3.8 ms.
- In **Frame**, **Plugins** has the biggest change: +2.80 ms. So a plugin is the cause. The grids, players and block types stayed the same.
- The list **Mods and plugins**, further down, names the plugin.

A dash means a row was not in the top 20 of that stretch. It doesn't mean it cost nothing.

> **Tip:** click **Same time yesterday** to compare the last minutes with the same minutes a day earlier.

## Step 5: do something about it

| It is | Do this |
|---|---|
| A plugin | Look for an update. If there is none, tell its author the row, the Main and the Peak. |
| A mod | The same, on its Workshop page. If you can't get it fixed, remove it or limit its use. |
| `Mod: unnamed` | It is the scripts. Go to [Lag from a slow script](Lag-slow-script). |
| Not clear which | Turn one off, wait, and compare before and after. Then the next one. |

## What the names mean

| Name | Whose code |
|---|---|
| `Game` | The game's own code |
| `Mod: NAME` | A Workshop or local mod, under the name the game has for it |
| `Plugin: NAME` | A plugin, such as one loaded by Magnetar |
| `Mod: unnamed` | Code the game runs as a script of no mod. On this server it is the part that runs programmable blocks. |

## More ways to look

### The Costs tab

The **Costs** tab has the same list. Pick **Mods and plugins** in **List**.

![The Costs tab with List set to Mods and plugins. The donut shows Mod: unnamed at 4.27 ms and Plugin: Example plugin at 2.01 ms. The table lists eight owners.](images/costs-mods.png)

*The Costs tab on the same server, with List set to Mods and plugins.*

### By session component

Many mods have a session component, which is code that runs once per frame for the whole world. `!monitor session` lists them by class name, together with the game's own:

```text
> `Main  Frame  Work   Peak  On` Component
> `5.28  32.1%  0.00  75.06   M` Sandbox.Game.World.MySector
> `4.23  25.7%  0.00  77.01   M` Sandbox.Engine.Physics.MyPhysics
> `0.19   1.2%  0.00   3.30   M` VRage.Game.Components.Session.MyEntityComponentUpdater
> `0.05   0.3%  0.00   3.55   M` CoreSystems.Session
> `0.03   0.2%  0.00   7.90   M` Sandbox.Game.SessionComponents.MySessionComponentTrash
```

`CoreSystems.Session` is WeaponCore. So one mod shows here under its class name, and in `!monitor mods` under its own name. `!monitor logic` and `!monitor callbacks` show other kinds of code that mods use.

### By memory

A mod can be quick and still cause pauses, because it throws away a lot of memory. This orders the list by new memory:

```text
!monitor mods --secs=8 --alloc
```

```text
> `Alloc KB/f   Main  Work` Mod or plugin
> `       2.5  10.34  0.03` Game
> `       1.5   4.67  0.00` Mod: unnamed
> `       0.3   0.06  0.00` Mod: WeaponCore - 3.0
```

**Alloc KB/f** is KB of new memory per frame. Turn on [Who allocates](Advanced#who-allocates) first. See [Lag from memory and garbage collection](Lag-memory-and-gc).

---

**Next:** [Example: which method is slow](Example-method-calls) · **See also:** [Lag from a mod or a plugin](Lag-mod-or-plugin), [Commands](Commands#monitor-mods), [Find lag](Find-lag)
