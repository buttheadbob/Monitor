# Advanced

**In short:** two extra measurements for lag that the normal lists don't explain. **Not running** shows when the game thread was stopped. **Who allocates** shows which code makes the memory garbage that pauses the game.

Both are **off** until you turn them on. While they are off, they cost nothing.

| Measurement | The question it answers | Turn it on when |
|---|---|---|
| [Not running](#not-running) | Was the game thread stopped by something? | Frames are slow, but no list shows a cause. Or the server shares its machine with other servers or programs. |
| [Who allocates](#who-allocates) | Which code makes the garbage? | The game freezes for a moment, and garbage collections happen at the same time. |

## On this page

- [Turn them on or off](#turn-them-on-or-off)
- [Not running](#not-running)
- [Who allocates](#who-allocates)
- [Not available](#not-available)
- [What they cost](#what-they-cost)

## Turn them on or off

**On the page:**

1. Open the **Incidents** tab. You need permission to edit configs. See [Permissions](Permissions).
2. Open **Advanced**.
3. Turn on the switch for the measurement you want.
4. Click **Save**. You see "Saved."

![The Advanced settings with two switches, Not running and Who allocates, both on, and the button Save. Each switch has a question mark next to it.](images/settings-advanced.png)

*The **Advanced** settings on a test server, with both switches on. The **?** opens this wiki page.*

The setting is for all servers. Quasar keeps it and sends it to each server, so it stays after a restart.

**In chat:**

| Type | What it does |
|---|---|
| `!monitor advanced` | Says what is on and what is off |
| `!monitor advanced notrunning on` or `off` | Turns **Not running** on or off |
| `!monitor advanced allocs on` or `off` | Turns **Who allocates** on or off |

How long a change from chat lasts:

- **On a Magnetar server:** until the server restarts, or until Quasar sends its settings again. That happens when anyone saves Monitor's settings. To keep it on, use the page. Without Quasar, both are off again after every restart.
- **On Torch:** the change is saved and stays after a restart.

<details><summary>More about Torch</summary>

- In Torch, open Monitor's page and its **Incidents** tab. It has an **Advanced** part with the same two measurements. It shows "n/a on this server" next to one that can't be made there.
- When you turn one on in chat, the reply starts with, for example, "Not running is on, and that's saved." When you turn one off, it is saved too, but the reply doesn't say so.
- Each command saves only the measurement it names. `!monitor advanced` on its own saves nothing, and neither does a command that is refused.
- If Monitor didn't start properly, the change can't be saved. The reply then ends "Monitor didn't start properly, so this isn't saved and lasts until the server restarts."

</details>

## Not running

### What it is

Think of two clocks:

- A **clock on the wall** shows how much time went by.
- A **stopwatch** runs only while the [game thread](Glossary#game-thread) is really working.

Normally, both show almost the same. But sometimes the game thread has to stop. It waits for its own helper threads, for a lock, for the disk or for a garbage collection. Or the computer gives its core to another program. Then the clock goes on and the stopwatch stops.

**Not running** is the difference, in ms per frame. A frame that lost 5 ms this way is 5 ms longer, and no grid, script or mod is to blame.

### Where you see it

- On the **Overview** tab: the chart **Game thread not running**.
- On the **Tree** tab: the row **Game thread not running**, near the bottom.
- In a run: the tile **Not running**. In chat, it is a line at the top of the reply.

![The Overview tab with the range 1 hour. In the lower left is the chart Game thread not running, mostly near 1 ms per frame with peaks up to about 3 ms.](images/overview.png)

*The Overview tab on a test server. The chart **Game thread not running** is at the lower left. It is mostly near 1 ms per frame.*

On Linux there is a second number, **Waiting for a core**. It is the part of the time when the game thread was ready to work, but all cores were busy with something else. That is the computer being too busy.

### How to read it

| What you see | What it means | What to do |
|---|---|---|
| Near 0 ms | The game thread was working all the time | Look for the cause in the lists. See [Find lag](Find-lag). |
| A few ms, and **Main waiting** in a run is high too | The game thread waits for its helper threads | Look for rows with a high **Work ms/f**. See [Thread tracking](Thread-tracking). |
| A few ms, and there are garbage collections at the same time | The memory cleaner stops the game | Turn on [Who allocates](#who-allocates) |
| High only during lag | Something stopped the game thread at that time, such as the disk, a backup or another server on the machine | Check what else runs on the machine at that time |
| **Waiting for a core** is high (Linux) | There are not enough free cores | Give the server more cores, or move other programs away |

<details><summary>How it is measured</summary>

Monitor asks the operating system how much time the game thread has worked, at the start and at the end of each frame. On Windows it reads the thread's CPU cycles. On Linux it reads the thread's CPU time clock.

On Linux, once a second, it also reads the wait for a core from `/proc`. Each second shows the share from the latest reading, and never more than that second's **Not running**.

</details>

## Who allocates

### What it is

The game makes small objects in memory all the time. When it doesn't need them any more, they are **garbage**. From time to time the .NET **garbage collector** (GC) cleans up, and it can stop the game while it works.

Think of a cleaner in an office. Everybody has to stop for a moment when the cleaner comes in. But the cleaner didn't make the mess. **Who allocates** shows who did: how much new memory each grid, script, mod and other part of the game uses.

### Where you see it

- On the **Costs** and **Mods** tabs: the column **Alloc KB/f**. Click the heading to put the biggest first.
- In a run: the same column in its lists.
- In chat: `!monitor top allocs` shows the biggest ones in the latest background total.
- In chat, for exact numbers: add `--alloc` to a list command, such as `!monitor grids --alloc`. The list is then in order of memory.

![The Costs tab with the list Mods and plugins. The column Alloc KB/f shows 1.5 for Mod: unnamed, 0.3 for Mod: WeaponCore and 0.0 for the others.](images/costs-mods.png)

*The Mods and plugins list on a test server. **Alloc KB/f** is the column before **Thread**.*

After you turn it on, wait up to a minute for the first numbers. If a run began before it was on, the chat reply says "Who allocates is on, but it wasn't measuring for the whole run, so this run has no allocation figures. Run it again."

### How to read it

- **Alloc KB/f** is kilobytes of new memory in every frame. At 60 frames a second, 100 KB/f is about 6 MB each second.
- **A small time and a large Alloc KB/f** is what you look for. That code is quick, but it makes work for the cleaner.
- **Compare the rows** with each other. A few rows usually make most of the garbage.

[Lag from memory and garbage collection](Lag-memory-and-gc) goes through this step by step.

<details><summary>What it can't see</summary>

- Memory used by code that Monitor doesn't time is counted for the nearest timed code that called it.
- A script that runs on a schedule is run by the game's script component, and not by its grid. Its memory is in the **Scripts** list, and not in the **Grids** list. Don't add the lists together.
- It counts .NET memory only. Memory that the physics engine uses is not garbage and is not counted.
- A background total keeps the top 20 rows of each list by time (40 for mods, 80 for the parts of mods), and also the top 5 by memory. So a quick row that makes a lot of garbage is still there.

</details>

## Not available

**n/a** means that Monitor couldn't measure something there. It shows this in place of a number that would be wrong. The reasons:

| Reason | What to do |
|---|---|
| The measurement was off at that time | Turn it on and wait for new numbers |
| It was turned on in the middle of that total | Wait for the next total |
| The system can't give the number. Some Linux systems don't give the wait for a core. Linux on a processor other than x64 gives no **Not running**. | Nothing. It can't be measured there. |
| The server's .NET version can't count the memory of each thread. Then **Who allocates** can't be turned on in chat. | Nothing. It can't be measured there. |
| **Who allocates** couldn't get the memory it needs | Turn it off and on again. The server log says why. |

The **Advanced** settings show "n/a on this server" next to a measurement that can't be made there.

<details><summary>What the chat says</summary>

| Reply | When |
|---|---|
| "Not running isn't available on this server, because Monitor can't read the game thread's CPU time here." | You turn on **Not running** where it can't work |
| "Who allocates isn't available on this server's .NET version." | You turn on **Who allocates** where it can't work |
| "on, but its memory couldn't be set up" | `!monitor advanced`, when **Who allocates** couldn't get its memory |
| "Who allocates couldn't set up the memory it needs, so it measures nothing. Turning it off and on again tries again. The server log says why." | You turn it on while it is on and has this problem |
| "Its memory couldn't be set up last time, so Monitor is trying again. !monitor advanced shows whether it worked." | You turn it on again after it was off |

</details>

## What they cost

| State | Cost |
|---|---|
| Both off | Nothing |
| **Not running** on | Two readings of the game thread's CPU time in each frame |
| **Who allocates** on | Two readings of the thread's memory count for each call that is timed, and up to about 7 MB of memory |

You can leave them on. They are made for looking into a problem, so turn them off when you have your answer.

---

**Next:** [Lag from memory and garbage collection](Lag-memory-and-gc) · **See also:** [Settings](Settings), [Thread tracking](Thread-tracking), [Glossary](Glossary)
