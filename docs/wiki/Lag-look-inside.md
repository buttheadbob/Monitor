# Look inside a method

The lists show who is slow. Sometimes you want to know why. **Look inside** times every call that one method makes, so you can see which of them takes the time. You start at a method that runs on every frame, look at what it calls, and follow the biggest call down.

It works in chat as `!monitor drill`, and in Quasar on the **Inside** tab. Both do the same thing and need admin rights.

Looking inside rebuilds the method while the server runs, so it takes a moment on the game thread. It is done when you ask, one method at a time, and it takes itself out when it ends. If the timing costs too much, it stops early.

## Find a method to start from

Type part of a name:

```text
!monitor drill MySector
```

```text
5 matches. Pick one with !monitor drill N:
> [0] MySector.Simulate (Game)
> [1] MySector.UpdateAfterSimulation (Game)
> [2] MySector.UpdateBeforeSimulation (Game)
> [3] MySectorWeatherComponent.UpdateAfterSimulation (Game)
> [4] MySectorWeatherComponent.UpdateBeforeSimulation (Game)
```

When a name matches several methods, Monitor lists them. Pick one by its number: `!monitor drill 2`. When it matches one, it starts at once. You can search plugin updates, session components, methods that other plugins patched, and anything Monitor has already timed.

A good place to start is a part that your lists showed as large. If `!monitor session` showed `MyPhysics` as large, start at `MyPhysics.Simulate`.

## Read the answer

```text
!monitor drill MyPhysics.Simulate
```

```text
### MyPhysics.Simulate
`Owner ` **Game**
`Over ` **8 s**
`Calls ` **1 /f**
`Main ` **1.65 ms/f**
`Work ` **0.00 ms/f**
`Own work` **0.00 ms/f**
> `Calls/f Main Work Peak On` Call
> ` 1 1.64 0.00 2.10 M` [0] MyPhysics.SimulateInternal (Game)
> ` 1 0.00 0.00 0.13 M` [1] MyPhysics.UpdateMemoryStats (Game)
> ` 1 0.00 0.00 0.01 M` [2] MyPhysics.ProcessCollisionFilterRefreshes (Game)
> ` 1 0.00 0.00 0.00 M` [3] MyPhysics.AddTimestamp (Game)
```

The facts at the top are for the method itself:

- **Calls** is how many times it ran in each frame. `1 /f` is once a frame.
- **Main** and **Work** are the time in it on the game thread and on workers, in ms per frame.
- **Own work** is the time in the method itself, and not in the calls it makes. Here it is 0.00, so everything is in the calls.

Each row is a call the method makes, biggest first. `MyPhysics.SimulateInternal` has 1.64 of the 1.65 ms, so that is where to look. The number in brackets is the row. `On` is `M` for the game thread and `W` for workers.

## Follow it down

`!monitor drill 0` looks inside row 0 of the last answer. Each answer lists what that method called:

```text
!monitor drill 0
### MyPhysics.SimulateInternal
> ` 1 1.60 0.00 2.16 M` [0] MyPhysics.StepWorlds (Game)

!monitor drill 0
### MyPhysics.StepWorlds
> ` 1 1.60 0.00 2.22 M` [0] MyPhysics.StepWorldsInternal (Game)

!monitor drill 0
### MyPhysics.StepWorldsInternal
> ` 1 1.58 0.00 1.96 M` [0] MyPhysics.StepWorldsParallel (Game)
```

Each level has the same 1.6 ms, so the time is all inside the physics engine's own step. You stop when the biggest call is the work itself, or when you reach code that is not yours to change.

Do this on a script runner, a mod or a plugin, and you reach the part that is slow. Take that row to the author.

### Start at the whole game update

The widest start is the game's own update:

```text
!monitor drill Game.UpdateInternal
```

```text
### Game.UpdateInternal
`Calls ` **1 /f**
`Main ` **7.33 ms/f**
> `Calls/f Main Work Peak On` Call
> ` 1 7.32 0.00 19.22 M` [0] Game.Update (Game)
> ` 2 0.00 0.00 0.00 M` [1] MyStats.Measure (Game)
> ` 1 0.00 0.00 0.00 M` [3] Game.AfterDraw (Game)
```

Almost all of it is one call, `Game.Update`. See the note on calls through a base class below before you look inside that row.

## In Quasar

The **Inside** tab does the same with buttons. Type in **Find**, press Enter, pick **Look inside** on a method, and set **Time for** in seconds.

![The Inside tab after looking inside MyPhysics.Simulate](images/example/inside-result.png)

*The Inside tab after looking inside `MyPhysics.Simulate`. Each row has a Look inside button, so you follow the time down by clicking.*

![The Inside tab after looking inside one of its calls](images/example/inside-callee.png)

*Looking inside `MyPhysics.SimulateInternal`, one of the calls in the first result. The path you took is shown above the result, and you can go back to any step.*

## When it says it never ran

```text
It never ran, or the compiler built it into its caller. Try the caller.
```

This is the reply when no call was counted. There are three common causes:

- The method does not run on this server. `MySector.Simulate` in the list above is one: it exists, but it did not run in 8 seconds.
- The compiler built the method into the one that calls it, so there is no separate call to count. Look inside the caller.
- The row is a call made through a base class or an interface. The method that runs is a version of it in another class, so looking inside the row you picked counts nothing. For example, `Game.Update` is a method that another class replaces. If one answer says a row is called once every frame, and looking inside that row says it never ran, this is the reason. Start from a different method.

## How much does it cost?

Timing every call costs the server a little, and the answer says when it matters:

```text
Timing cost as much as the method's own time, or more, so these read high.
```

Read the numbers in such an answer as upper limits. A method with almost no time of its own can read like this. Monitor also stops early if timing adds more than 3 ms to every frame, and says so.

Use a shorter time to cost less. `--secs=N` sets it, from 1 to 120 seconds.

## When to use it

| You know | Look inside |
|---|---|
| A session component is large | Its update method, such as `MyPhysics.Simulate` |
| A mod is large | The mod's own update, from `!monitor mods` |
| A plugin is large | The plugin's update, or the method it patched |
| A plugin patches a hot method | The patched method, with the audit on the **Patches** tab for the split |

See [Lag from a mod or a plugin](Lag-mod-or-plugin) and [Lag from physics](Lag-physics).
