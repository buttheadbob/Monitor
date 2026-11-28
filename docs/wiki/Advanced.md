# Advanced

Monitor has two extra measurements. They are called **Advanced** measurements.

- **Not running** shows how long the game thread was off its CPU core in the middle of a frame, for any reason.
- **Who allocates** shows which code makes the memory garbage that later makes the game pause.

Both are **off** by default. While a measurement is off, it costs nothing.

## Turn them on or off

**In Quasar:** open the **Incidents** tab, then open **Advanced**. Tick the measurement, then click **Save**.

![The Advanced section on the Incidents tab, with both measurements ticked](images/advanced-setting.png)

Quasar saves the setting. It sends the setting to each server when the server starts, so the setting stays after a restart.

**In chat, on a server without Quasar:**

```text
!monitor advanced notrunning on
!monitor advanced notrunning off
!monitor advanced allocs on
!monitor advanced allocs off
```

A Magnetar server without Quasar has nowhere to save the setting. It starts with both measurements off every time.

**On Torch,** the same commands save the choice in Monitor's own settings, so it lasts through restarts. Turning one on starts the reply with, for example, "Not running is on, and that's saved." Turning one off is saved too, though the reply, "Not running is off.", doesn't say so. Each command saves only the measurement it names. The Torch build's Incidents tab also has an **Advanced** part with both measurements, which shows "n/a on this server" where one can't be made. `!monitor advanced` on its own, a usage reply, or a refused command, such as `notrunning on` on a server that can't measure it, saves nothing. If Monitor didn't start properly, the reply doesn't say it's saved, and ends "Monitor didn't start properly, so this isn't saved and lasts until the server restarts."

## Not running

### The idea

Think of two clocks:

- A **wall clock** shows how much time passed.
- A **stopwatch** runs only while the game thread is really working on a CPU core.

Normally both show almost the same time. But sometimes the game thread stops running on its core. It may wait for its own worker threads, for a lock, for the disk or for a garbage collection. Or the computer may give its core to another program, to another server on the same machine, or to the system itself. Then the wall clock keeps going, but the stopwatch stops.

**Not running** is the difference: wall clock time minus stopwatch time, during the busy part of each frame.

### Why it matters

A frame can be slow even when no grid, script or mod is slow. If the game thread was not running for 5 ms, the frame is 5 ms longer. Not running tells you that the frame lost that time while the game thread waited, not while it worked.

The wait can be inside the game, such as the game thread waiting for its own worker threads or for a garbage collection, or outside it, when the machine is too busy. On Linux, **Waiting for a core** shows the part that was the machine being busy.

### What you see

- On the **Overview** tab: the chart **Game thread not running**, in ms per frame.
- On the **Tree** tab: the row **Game thread not running**.
- On Linux, also the row **Waiting for a core**. This is the part of the time when the game thread was ready to work, but every core was busy with other work. It comes from a reading the system gives about once a second, so each second shows the share from the latest reading. It is never more than that second's Not running.
- Where Monitor can't read the game thread's CPU time, Not running shows as not available. In Quasar, the Advanced section shows "n/a on this server" next to **Not running**, and says "Monitor can't read the game thread's CPU time on this server. Not running measures nothing there."
- In a run: the tile **Not running**.

![The Game thread not running chart on the Overview tab](images/advanced-not-running-chart.png)

### How to read it

| What you see | What it means |
|---|---|
| Near 0 ms | The game thread kept working all the time. Look for the cause of lag in the lists. |
| A few ms, and **Main waiting** or GC is high too | The game thread waits for its own worker threads, or for garbage collections. Look at worker time and at [Who allocates](#who-allocates). |
| A few ms, all the time, with **Waiting for a core** high (Linux) | Something else uses the same cores. Check other programs and other servers on the machine. |
| High only during lag | Something held the game thread up at that time: a garbage collection, the disk, or the machine being busy with a backup, an update or another server. |
| **Waiting for a core** is high | There are not enough free cores. Give the server more cores, or move other work away. |

### How it is measured

Monitor reads the game thread's own CPU time from the operating system at the start and end of each frame. On Windows it reads the thread's CPU cycles. On Linux it reads the thread's CPU time clock, and once a second it reads the wait for a core from `/proc`. The README lists every system call in its security notes.

## Who allocates

### The idea

.NET programs, like the game, make temporary objects in memory. When they are not needed any more, they become **garbage**. From time to time, the .NET **garbage collector** (GC) cleans the garbage up. While it cleans, it can pause the game.

Think of a cleaner in an office. When the cleaner comes in, everybody must stop working for a moment. But the cleaner did not make the mess. Other people made it, earlier.

A GC pause stops the game, but the code that runs during the pause is usually not the cause. **Who allocates** shows who made the mess: how much memory each grid, block type, script, mod or other timed thing allocates.

### What you see

- On the **Costs** tab: the column **Alloc KB/f**, in KB per frame. Choose **Order: Allocations** to put the biggest first.
- In a run: the column **Alloc KB/f** in each list.
- In chat: `!monitor top allocs` shows the code that allocated the most in the latest background total.
- In chat, during a run: add `--alloc`, for example `!monitor grids --alloc`. The list is then ordered by memory allocated. If Who allocates wasn't on for the whole run, the reply says "Who allocates is on, but it wasn't measuring for the whole run, so this run has no allocation figures. Run it again."

![The Costs tab ordered by allocations](images/advanced-costs-allocations.png)

### How to read it

- **Alloc KB/f** means kilobytes allocated per frame. At 60 frames a second, 100 KB/f is about 6 MB of garbage every second.
- A row with a **small time but a large Alloc KB/f** is a likely cause of GC pauses. It is quick itself, but it makes work for the cleaner.
- Compare rows with each other. A few rows usually make most of the garbage.

Background totals keep the top 20 rows of each list by time (40 for mods, 80 for what's inside mods), and also the top 5 by memory allocated. So a quick row that makes a lot of garbage still appears.

### What it cannot see

- Memory allocated in code that Monitor does not time is counted for the nearest timed code that called it.
- A script that runs on its own schedule (every 1, 10 or 100 ticks) is run by the game's script component, not by its grid. The script list shows each script's own memory. That memory is also part of whatever ran the script, which is the script component, so it does not show in the grid list. Don't add the script list to other lists.
- A plugin's own Update is counted for that plugin, on Magnetar and on Torch.
- It counts .NET memory only. Native memory, for example memory used by physics, is not garbage and is not counted.

## Not available

Sometimes a value shows **n/a**. This means Monitor could not measure it there. For example:

- the measurement was off at that time;
- it was turned on part of the way through that total, so the total is not complete;
- the system does not give the value. For example, some Linux systems do not give the wait for a core, and Linux on a processor other than x64 gives no Not running at all;
- the server's .NET version can't count the memory each thread allocates. Then Who allocates can't be turned on, and the chat reply is "Who allocates isn't available on this server's .NET version.";
- Who allocates couldn't set up the memory it needs. Then `!monitor advanced` shows it as "on, but its memory couldn't be set up", and turning it on while it's on replies "Who allocates couldn't set up the memory it needs, so it measures nothing. Turning it off and on again tries again. The server log says why." Turning it on from off tries again, and the reply adds "Its memory couldn't be set up last time, so Monitor is trying again. !monitor advanced shows whether it worked."

Monitor shows **n/a** instead of a number that would be wrong.

## Cost

| State | Cost to the game |
|---|---|
| Off | Nothing. Timed code only checks one flag. Who allocates does not even reserve its memory. |
| Not running, on | Two reads of the thread's CPU time per frame, on the game thread. |
| Who allocates, on | Two reads of the thread's allocated bytes for each timed call. Up to about 7 MB of extra memory, reserved once, not on the game thread: 2 MB for the game thread, and 128 KB for each of up to 40 worker thread slots (one for each CPU core up to 32, plus 8). |

## Defaults

Both measurements are off. Turn one on when you need it:

- Turn on **Not running** when frames are slow but no list shows a cause, or when the server shares its machine with other servers or programs.
- Turn on **Who allocates** when you see GC pauses, or slow frames that come with garbage collections on the Overview tab.

You can leave them on, but they are made for looking into a problem.
