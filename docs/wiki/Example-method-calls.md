# Example: find which method call is slow

The lists name an owner: a mod, a plugin, a session component. **Look inside** goes one step further. It times every call that one method makes, so you can see which call takes the time. You follow the biggest one down until you reach the cause.

It works in chat as `!monitor drill`, and in Quasar on the **Inside** tab. Both need admin rights, and both do the same thing.

The examples come from a small example server. See [Look inside a method](Lag-look-inside) for the short version.

## Start from a part you already suspect

You usually arrive with a name from a list. In Quasar, the **Mods** tab opens a row to show its parts, and each part has a **Look inside** button. It takes you to the Inside tab with that method found.

![The Inside tab with a plugin's method found](images/example/inside-mod-found.png)

*The Inside tab after pressing Look inside on a part of `Plugin: Example plugin`. The method, `LiveProbePlugin.Update`, is listed with its owner. Press **Look inside** again to start timing. **Time for** sets the seconds.*

In chat, give part of the name:

```text
!monitor drill LiveProbePlugin.Update --secs=8
```

When the name matches several methods, Monitor lists them, and you pick one by its number:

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

You can search the updates of plugins and mods, session components, methods that other plugins patched, and anything Monitor has already timed.

## Reading an answer

Here is an answer for a plugin's update, which costs 2 ms in every frame:

![The result of looking inside a plugin's update](images/example/inside-mod-result.png)

*The result for `LiveProbePlugin.Update`. The tiles say what the method itself did, and the table lists the calls it made.*

```text
### LiveProbePlugin.Update
`Owner ` **Plugin: Example plugin**
`Over ` **8 s**
`Calls ` **1 /f**
`Main ` **0.04 ms/f**
`Work ` **0.00 ms/f**
`Own work` **0.00 ms/f**
⚠️ **Timing cost as much as the method's own time, or more, so these read high.**
> ` Calls/f Main Work Peak On` Call
> `15044.96 0.43 0.00 7.26 M` [0] Stopwatch.GetTimestamp (Plugin: System.Private.CoreLib)
> `15042.96 0.02 0.00 3.82 M` [1] Math.Sqrt (Plugin: System.Private.CoreLib)
```

Read it in this order:

1. **Calls 1 /f.** The method runs once in every frame.
2. **Calls/f in the table: about 15,000.** The method calls two small functions 15,000 times in every frame. A method that makes thousands of tiny calls is a loop. That is a finding in itself: the plugin does its work in a loop.
3. **The warning.** Timing 30,000 calls in every frame costs about as much as the method itself, which is why **Timing added** in Quasar reads 2.07 ms/f. Looking inside takes its own cost off the method's time, so Main is left at 0.04 ms/f, when the method really costs 2 ms/f.
4. **Believe the list for the cost.** `!monitor mods` showed this plugin at 2.01 ms/f. Use Look inside for what the method calls, and the lists for how much.

So a method that is a tight loop reads low here. When you see thousands of calls in every frame and a warning, the loop is the cause.

### The columns

| Column | Meaning |
|---|---|
| Calls/f | How many times each call is made in every frame. |
| Main, Work | Time on the game thread and on workers, in ms per frame. |
| Peak | The slowest single call, in ms. |
| On | `M` the game thread, `W` workers, `M+W` both. |

The facts at the top are for the method itself. **Own work** is time in the method, and not in its calls. A big Own work means the method does the work itself, and a big call row means the time is in what it calls.

## Follow the biggest call down

Take row 0 of the last answer, and look inside it:

```text
!monitor drill 0
```

Do it again on each answer. Here is a real chain, down the game's physics step:

```text
!monitor drill MyPhysics.Simulate
> ` 1 1.64 0.00 2.10 M` [0] MyPhysics.SimulateInternal (Game)

!monitor drill 0
> ` 1 1.60 0.00 2.16 M` [0] MyPhysics.StepWorlds (Game)

!monitor drill 0
> ` 1 1.60 0.00 2.22 M` [0] MyPhysics.StepWorldsInternal (Game)

!monitor drill 0
> ` 1 1.58 0.00 1.96 M` [0] MyPhysics.StepWorldsParallel (Game)
```

At each level the time is the same, 1.6 ms, so nothing in between is slow. The cost is in the physics engine's own step. In Quasar, each row of a result has its own **Look inside** button, and the path you took is shown above the table, so you can click down and back.

![Looking inside a call, one level down](images/example/inside-mod-callee.png)

*One level down. The path above the result shows where you are.*

You stop when:

- the biggest call is the work itself, with a large **Own work**;
- the biggest call is code you cannot change;
- the row has no **Look inside** button, such as an interface or a delegate.

## Time and limits

```text
!monitor drill LiveProbePlugin.Update --secs=30
```

- **`--secs=N`** sets how long it times, from 1 to 120 seconds. The default is 10.
- It rebuilds the method while the server runs, so there is a short pause on the game thread when it starts and ends. It takes itself out when it is done.
- Only one runs at a time. A second one gets "A drill-down is already going, about N s left."
- If timing adds more than 3 ms to every frame, it stops early and says so.
- If timing added more than a tenth of the method's own time, the answer says so: "Timing added about 40% to its time, so these read high."

When a request cannot start, the reply says why:

```text
!monitor drill 9
There's no row 9 in the last result. Search with !monitor drill NAME first.
```

## "It never ran"

```text
It never ran, or the compiler built it into its caller. Try the caller.
```

This reply means no call was counted. It happens when the method does not run on this server, for example `MySector.Simulate` in the list above. It also happens when the compiler built a small method into its caller. Look inside the caller instead.

It can also happen on a row that is a call through a base class or an interface. The method that runs is then a version of it in another class. If one answer says a row is called once in every frame, and looking inside that row says it never ran, start again from a different method.

## Audit what a patch costs

Another plugin can change a game method with a patch. The **Patches** tab lists the patched methods and the plugins that patch them, and it can measure what the patches cost.

![The Patches tab with the list of patched methods](images/example/patches-list.png)

*The Patches tab. Tick up to 8 methods, then start an audit.*

![An audit result](images/example/patches-audit-result.png)

*An audit result. Each method is split into the plugins' code that runs before it, the game's own method, and the plugins' code that runs after it.*

Use the audit when a list shows a hot game method with a plugin patching it: it says whether the patch or the method is the cost. See [Lag from a mod or a plugin](Lag-mod-or-plugin).

## A plan for a slow method

1. A list names the owner. Open its row on the **Mods** tab, or find its class in `!monitor session`.
2. Look inside the part with the biggest cost.
3. Read **Calls/f** first. Thousands of calls mean a loop.
4. Follow the biggest call down with `!monitor drill 0`, until the cost is in the work itself.
5. Take the method name, the Calls/f and the Peak to the author.
