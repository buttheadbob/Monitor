# Example: find which method call is slow

**In short:** a list has named a mod, a plugin or a part of the game. This page shows how to look inside it, and follow the slow call down until you reach the cause.

A **method** is one named piece of a program. One method calls others, and those call others again. **Look inside** times every call that one method makes. You pick the biggest one, look inside that, and go on.

You don't need the source code, and the author doesn't have to help. You need admin rights in the game, or the CanControlServers permission in Quasar.

The replies and pictures come from a small test server with a plugin that was made slow. For the short version, see [Look inside a method](Lag-look-inside).

## On this page

- [The plan, in five steps](#the-plan-in-five-steps)
- [In Quasar, click by click](#in-quasar-click-by-click)
- [In chat](#in-chat)
- [How to read the numbers](#how-to-read-the-numbers)
- [A longer chain](#a-longer-chain)
- [When to stop](#when-to-stop)
- [When it says it never ran](#it-never-ran)
- [Limits](#time-and-limits)
- [Audit what a patch costs](#audit-what-a-patch-costs)

## The plan, in five steps

1. A list names the owner. Open its row on the **Mods** tab, or find its class with `!monitor session`.
2. Look inside the part that costs the most.
3. Read **Calls/f** first. Hundreds or thousands of calls per frame mean the code runs in a loop.
4. Follow the biggest call down, until the time is in the work itself.
5. Give the author the method's name, its Calls/f and its Peak.

## In Quasar, click by click

### 1. Find the method

1. Open **Monitor** and click the **Inside** tab.
2. In **Find**, type part of the name of a method, a plugin or a mod.
3. Click **Search**. You should see a list of methods.

![The Inside tab after a search. One method is listed, LiveProbePlugin.Update, whose is Plugin: Example plugin, with a Look inside button.](images/inside-found.png)

*A test server. The search found one method.*

> **Tip:** on the **Mods** tab, open a row and click **Look inside** next to a part. That does the search for you.

### 2. Time it

1. Leave **Time for this many seconds** at 10, or type a number from 1 to 120.
2. Click **Look inside** next to the method.

![The Inside tab while it times. It says: Timing what LiveProbePlugin.Update calls, 7 s left.](images/inside-timing.png)

*While it times, the page counts down.*

> **Careful:** this rebuilds the method while the server runs, so there is a short pause when it starts and when it ends. It takes itself out when it is done.

### 3. Read the answer

![The result. Tiles: Calls 1 per frame, Main 2.27, Work 0, Its own work 0, Peak 15.95 ms, Timing added 0. The table lists two calls, FrameCost.Spend with 2.27 ms and LiveProbePlugin.get_Cost with 0.](images/inside-result.png)

*The result for LiveProbePlugin.Update. All of its time is in one call, FrameCost.Spend.*

- **Calls** 1/f: the method runs once in every [frame](Glossary#frame).
- **Main** 2.27 ms/f: this is what it takes on the game thread, with everything it calls.
- **Its own work** 0.00: the method itself does almost nothing. So the time is in what it calls.
- The table shows the calls. `FrameCost.Spend` takes all of the 2.27 ms.

### 4. Go one level down

Click **Look inside** in the row of `FrameCost.Spend`.

![The result one level down, for FrameCost.Spend. Thread.SpinWait is called 1893.78 times per frame and takes 1.91 ms. A notice says: Timing added enough here that these figures read high.](images/inside-callee.png)

*One level down. The two buttons above the tiles are the path. Click one to go back to it.*

- **Calls/f** for `Thread.SpinWait` is about 1,900. So `FrameCost.Spend` calls it 1,900 times in every frame. That is a loop, and it is the cause.
- The notice says that timing added enough to make the figures read high. With so many calls, timing each of them takes time too. Trust the list for how much it costs, and Look inside for where.

That is as far as you need to go. The author now knows: `FrameCost.Spend` waits in a loop, 1,900 times per frame.

## In chat

The command is `!monitor drill`. The same example:

```text
!monitor drill LiveProbePlugin.Update --secs=8
```

First you get "Timing what LiveProbePlugin.Update calls, for 8 s. Results follow when it's done." Then:

```text
### LiveProbePlugin.Update
`Owner   ` **Plugin: Example plugin**
`Over    ` **8 s**
`Calls   ` **1 /f**
`Main    ` **2.93 ms/f**
`Work    ` **0.00 ms/f**
`Own work` **0.01 ms/f**
> `Calls/f  Main  Work   Peak  On` Call
> `      1  2.91  0.00  16.01   M` [0] FrameCost.Spend (Plugin: Example plugin)
> `      1  0.00  0.00   0.00   M` [1] LiveProbePlugin.get_Cost (Plugin: Example plugin)
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded. !monitor drill N looks inside row N. The Inside tab shows the same.*
```

Each row has a number in `[ ]`. To look inside row 0, type its number:

```text
!monitor drill 0 --secs=8
```

```text
### FrameCost.Spend
`Owner   ` **Plugin: Example plugin**
`Over    ` **8 s**
`Calls   ` **1 /f**
`Main    ` **3.12 ms/f**
`Work    ` **0.00 ms/f**
`Own work` **0.00 ms/f**
> `Calls/f  Main  Work   Peak  On` Call
> `1126.62  3.09  0.00  16.08   M` [0] Thread.SpinWait (Plugin: System.Private.CoreLib)
> `1128.62  0.05  0.00   1.05   M` [1] Stopwatch.GetTimestamp (Plugin: System.Private.CoreLib)
> `      2  0.00  0.00   0.02   M` [2] FrameCost.get_Milliseconds (Plugin: Example plugin)
*Main and Work are ms/f, Peak is ms. On is M for the game thread, W for workers, M+W for both, and - where no time was recorded. !monitor drill N looks inside row N. The Inside tab shows the same.*
```

If a name matches several methods, Monitor lists them, and you pick one by its number:

```text
!monitor drill MySector
5 matches. Pick one with !monitor drill N:
> [0] MySector.Simulate (Game)
> [1] MySector.UpdateAfterSimulation (Game)
> [2] MySector.UpdateBeforeSimulation (Game)
> [3] MySectorWeatherComponent.UpdateAfterSimulation (Game)
> [4] MySectorWeatherComponent.UpdateBeforeSimulation (Game)

!monitor drill 2
```

You can search the updates of plugins, session components, methods that other plugins patched, and anything Monitor has already timed.

## How to read the numbers

The facts at the top are about the method itself. The table is about the calls it makes.

| In Quasar | In chat | Meaning |
|---|---|---|
| **Calls**, **Calls/f** | `Calls`, `Calls/f` | How many times per frame it runs. |
| **Main ms/f** | `Main` | Time on the game thread, in ms per frame. |
| **Work ms/f** | `Work` | Time on worker threads, in ms per frame. |
| **Its own work** | `Own work` | Time in the method itself, and not in the calls it makes. |
| **Peak ms** | `Peak` | The slowest single call, in ms. |
| **Timing added** | | What the measuring itself added to each frame. |
| **Thread** | `On` | Where it ran: `M` the game thread, `W` workers, `M+W` both. |
| **Whose** | in brackets | Whose code it is. `System.Private.CoreLib` is .NET itself. |

## A longer chain

Here is a real chain, down the game's physics. Each time, the next command is `!monitor drill 0`, because row 0 costs the most:

```text
!monitor drill MyPhysics.Simulate --secs=8
> `Calls/f  Main  Work  Peak  On` Call
> `      1  2.77  0.00  9.37   M` [0] MyPhysics.SimulateInternal (Game)

!monitor drill 0 --secs=8
> `Calls/f  Main  Work   Peak  On` Call
> `      1  3.74  0.00  21.88   M` [0] MyPhysics.StepWorlds (Game)

!monitor drill 0 --secs=8
> `Calls/f  Main  Work   Peak  On` Call
> `      1  2.96  0.00  14.09   M` [0] MyPhysics.StepWorldsInternal (Game)

!monitor drill 0 --secs=8
> `Calls/f  Main  Work  Peak  On` Call
> `      1  3.01  0.00  9.28   M` [0] MyPhysics.StepWorldsParallel (Game)
```

At each level, row 0 takes nearly all of the time of the level above it. So nothing in between is slow. The time is further down, where the physics engine moves things. The numbers differ a little, because each one is a new measurement.

## When to stop

Stop when one of these is true:

- **Its own work** is large. The method itself is the cause.
- A call runs hundreds or thousands of times per frame. The loop around it is the cause.
- The biggest call is code you can't change, such as the game's.
- The row has no **Look inside** button. It is an interface or a delegate, which has no code of its own.

## "It never ran"

In chat the reply is "It never ran, or the compiler built it into its caller. Try the caller." The **Inside** tab says the same in its own words.

It means no call was counted. There are two usual reasons:

- The method does not run on this server.
- It is so small that .NET copied it into the method that calls it. Look inside that one instead.

It can also happen on a row that is a call through a base class or an interface. The code that runs is then in another class. Search for that one by name.

## Time and limits

- It times for 10 seconds unless you say so, and for 120 at most. In chat, add `--secs=30`.
- Only one goes at a time. A second one gets "A drill-down is already going, about N s left."
- If timing adds more than 3 ms to every frame, it stops early and says so.
- If timing added more than a tenth of the method's own time, the answer says so. In chat, for example: "Timing added about 40% to its time, so these read high."
- `!monitor drill 9` with no row 9 gets "There's no row 9 in the last result. Search with !monitor drill NAME first."

## Audit what a patch costs

A plugin can change one of the game's own methods. That is called a **patch**. The **Patches** tab lists every patched method, and an **audit** measures what the patches cost.

![The Patches tab. Tables: Last audit, By plugin with four plugins, and Patched methods with a check box in front of each method.](images/patches.png)

*A test server. By plugin counts what each plugin changes. Patched methods lists every changed method.*

To audit:

1. Click the **Patches** tab.
2. In **Find**, type part of a method's or a plugin's name.
3. In the **Audit** column, click the box in front of up to 8 methods.
4. Click **Audit N chosen**. The page counts down.
5. Read the result under **Last audit**.

![The Patches tab with two methods checked, the button Audit 2 chosen, and the table Last audit over 30 s with Calls, Prefixes, Original and Postfixes. All are 0.](images/patches-audit.png)

*Two methods chosen, with the result under Last audit. These two were never called in the 30 seconds, so every number is 0.*

| Column | Meaning |
|---|---|
| **Prefixes ms/f** | Time in plugin code that runs before the game's method |
| **Original ms/f** | Time in the game's method itself |
| **Postfixes ms/f** | Time in plugin code that runs after it |

If **Prefixes** or **Postfixes** is large, a plugin is the cost. If **Original** is large, it is the game's method, or a plugin that rewrote its code (a transpiler). If several plugins patch one method, their time is added together.

Pick methods that a list shows as costly. A method that isn't called in those seconds gives only zeros, as in the picture. See [Lag from a mod or a plugin](Lag-mod-or-plugin).

---

**Next:** [Example: set it up](Example-setup-and-options) · **See also:** [Look inside a method](Lag-look-inside), [Commands](Commands#monitor-drill-name), [Lag from a mod or a plugin](Lag-mod-or-plugin)
