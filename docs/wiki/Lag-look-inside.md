# Look inside a method

**In short:** you know what is slow, and now you want to know why. Look inside times everything that one piece of code calls, so you can follow the time down to the slow part.

A **method** is one named piece of code, such as `MyPhysics.Simulate`. Methods call other methods. **Look inside** shows which of those calls takes the time. You don't need to understand the code. You follow the biggest number, and give the name you end up with to the author.

## On this page

- [When to use it](#when-to-use-it)
- [Steps on the page](#steps-on-the-page)
- [Steps in chat](#steps-in-chat)
- [What the numbers mean](#what-the-numbers-mean)
- [What to do with the answer](#what-to-do-with-the-answer)
- [When it says it never ran](#when-it-says-it-never-ran)
- [What it costs the server](#what-it-costs-the-server)

## When to use it

Use it when a run already told you who is slow:

| What is slow | Where to start |
|---|---|
| A mod or a plugin | Open its row on the **Mods** tab, and click **Look inside** next to its biggest part |
| A message from players (RPC) | Click **Look inside** in the table **RPCs from clients** on the **Network** tab |
| A session component, such as `MyPhysics` | Search for its name on the **Inside** tab, or start at `MyPhysics.Simulate` |
| A game method that a plugin changed | First use the audit on the **Patches** tab. See [Lag from a mod or a plugin](Lag-mod-or-plugin#plugins-that-change-the-game). |

You need permission to control servers. In chat you need to be an admin.

## Steps on the page

1. Open the **Inside** tab. If you came from a **Look inside** button on another tab, the search is already done.
2. Type part of a name in **Find**, and click **Search**. You see the methods that match.

![The Inside tab after a search. One method was found, LiveProbePlugin.Update, which belongs to Plugin: Example plugin.](images/inside-found.png)

*A search on a test server. One method matches. **Whose** says which plugin it belongs to.*

3. Click **Look inside** next to the method. Monitor times it for 10 seconds. You can change that in **Time for this many seconds**, from 1 to 120.

![The Inside tab while it works. It says: Timing what LiveProbePlugin.Update calls, 7 s left.](images/inside-timing.png)

*While it works, the page counts down.*

4. Read the result. The biggest call is at the top of the table.

![The result for LiveProbePlugin.Update. It takes 2.27 ms per frame, and the call FrameCost.Spend takes all of it.](images/inside-result.png)

*The method takes 2.27 ms per frame. Its call `FrameCost.Spend` takes all of it, so that is where to look next.*

5. Click **Look inside** next to that call. Do this again until you reach the slow part.

![The result one level deeper, for FrameCost.Spend. Above the tiles are two buttons with the path. A notice says that timing added enough here that these figures read high.](images/inside-callee.png)

*One level deeper. The buttons above the result are the path you took. Click one to go back and time that method again.*

## Steps in chat

```text
!monitor drill MySector
```

- If one method matches, Monitor starts at once.
- If more match, you get a list with numbers, 10 at most. Pick one with `!monitor drill 2`.

After 10 seconds you get the answer. This one is from a test server, and shortened:

```text
### MyPhysics.Simulate
`Owner   ` **Game**
`Calls   ` **1 /f**
`Main    ` **1.65 ms/f**
`Own work` **0.00 ms/f**
> `Calls/f Main Work Peak On` Call
> `      1 1.64 0.00 2.10  M` [0] MyPhysics.SimulateInternal (Game)
> `      1 0.00 0.00 0.13  M` [1] MyPhysics.UpdateMemoryStats (Game)
```

To go deeper, use the number in brackets: `!monitor drill 0` looks inside row 0 of the last answer. To time for longer or shorter, add `--secs=N`, from 1 to 120.

## What the numbers mean

| On the page | In chat | Meaning |
|---|---|---|
| **Calls** | `Calls` | How many times the method runs in each frame |
| **Main** | `Main` | Time on the [game thread](Glossary) in each frame. This is what slows the server. |
| **Work** | `Work` | Time on helper threads in each frame |
| **Its own work** | `Own work` | Time in the method itself, and not in what it calls |
| **Peak** | `Peak` (each row) | The slowest single call |
| **Timing added** | (not shown) | What this measurement cost |

How to go on:

- **One call has almost all the time:** look inside that call.
- **Its own work is the biggest:** you are there. This method is the slow part.
- **Many small calls:** look at **Calls/f**. The method may do something quick, but far too often. In the last picture, `Thread.SpinWait` runs about 1,900 times in each frame.

## What to do with the answer

1. Write down the path from the first method to the last one, with the times.
2. Send it to the author of the mod or plugin, and say what was going on in the world at the time.
3. If it ends in the game's own code (**Whose** says **Game**), the author can't change that code. Ask why it is called so much. For physics, look for the place in the world. See [Lag from physics](Lag-physics).

## When it says it never ran

The page says "It never ran in that time, or the compiler built it into whatever calls it. Try looking inside the caller." The chat reply is almost the same. There are three common reasons:

- **The method didn't run** in those seconds. Many methods run only now and then. Try a longer time.
- **It has no call of its own.** .NET can build a small method into the one that calls it. Look inside the caller.
- **Another version of it runs.** Code can call a method through a base class, and then a replacement in another class does the work. A row can then say it runs in every frame, while looking inside it finds nothing. `Game.Update` is an example. Start from another method.

If a row has no **Look inside** button, it has no code of its own to look at.

## What it costs the server

- Monitor rebuilds the method while the server runs. That takes a moment on the game thread. It takes itself out again at the end.
- If the timing adds more than 3 ms to each frame, it stops early and says so.
- When timing makes the numbers too high, a notice says "Timing added enough here that these figures read high." The order of the rows is still useful, but the real times are lower.
- Only one can run at a time on a server.

<details><summary>What can be searched</summary>

You can find the update methods of plugins, session components, methods that other plugins changed, and everything Monitor has timed since the server started. Time that a method spends on other threads through tasks or timers shows as the call that started them, and not as the work itself.

</details>

---

**Next:** [Method calls example](Example-method-calls) · **See also:** [Lag from a mod or a plugin](Lag-mod-or-plugin), [Lag from physics](Lag-physics), [Commands](Commands)
