# Example: track a mod or a plugin

Mods and plugins cost time in code that is not in any grid. Monitor groups time by whose code it is, and keeps it, so you can find the slow one and see when it became slow.

The examples come from a small example server. It runs the Workshop mod WeaponCore, and a plugin called Example plugin that was made to cost 2 ms in every frame, so there is something to find. New to Monitor? Start with [Find lag](Find-lag).

## What the names mean

Every list that groups by owner uses the same names:

| Name | Whose code |
|---|---|
| `Game` | The game's own code. |
| `Mod: NAME` | A Workshop or local mod, under the name the game gives it. |
| `Plugin: NAME` | A plugin, such as one loaded by Magnetar. |
| `Mod: unnamed` | Components that the game registers itself, as scripts of no mod. In this example it is the game's component that runs programmable blocks. |

A mod shows under the name the game has for it, for example `Mod: WeaponCore - 3.0`.

## Find the costliest, in chat

```text
!monitor mods
```

This times every call for 10 seconds, then lists every owner of code. The top three show the parts inside them.

```text
### Mods and plugins
> `Main Frame Work Peak On` Mod or plugin
> `6.39 66.1% 0.01 40.86 M` Game
> `4.41 45.5% 0.00 40.86 M`  Sandbox.Game.World.MySector
> `1.84 19.1% 0.00 3.56 M`  Sandbox.Engine.Physics.MyPhysics
> `0.08 0.9% 0.00 0.23 M`  VRage.Game.Components.Session.MyEntityComponentUpdater
> `4.21 43.5% 0.00 21.51 M` Mod: unnamed
> `4.21 43.5% 0.00 21.51 M`  Sandbox.Game.EntityComponents.MyIngameScriptComponent
> `2.01 20.7% 0.00 4.84 M` Plugin: Example plugin
> `2.01 20.7% 0.00 4.84 M`  SenX.Monitor.LiveProbe.LiveProbePlugin
> `0.02 0.2% 0.00 0.17 M` Mod: WeaponCore - 3.0
> `0.00 0.0% 0.00 0.01 M` Mod: MagnetarMod
> `0.00 0.0% 0.00 0.00 M` Plugin: SenX.Monitor.QuasarCompanion
> `0.00 0.0% 0.00 0.00 M` Plugin: Error Reporting
> `0.00 0.0% 0.00 0.00 M` Plugin: DotNetCompat
> `0.00 0.0% 0.00 0.00 M` Plugin: LinuxCompat
*!monitor drill NAME looks inside one part.*
```

Read it from the top:

- **`Plugin: Example plugin`** costs 2.01 ms in every frame, 20.7% of the frame. Its one part is `LiveProbePlugin`, the plugin's own class. This is the row to act on.
- **`Mod: WeaponCore - 3.0`** costs 0.02 ms. It is a large mod, and on this server it costs almost nothing.
- **`Mod: unnamed`** is the game's own script component, which runs programmable blocks. Its 4.21 ms is the cost of the scripts. See [Lag from a slow script](Lag-slow-script).
- **Game** is the game's own code. It is large because it includes the parts under it.
- The plugins at 0.00, such as `Plugin: LinuxCompat`, cost nothing you can measure.

Rows can overlap, as here: the scripts are counted under `Mod: unnamed` and under `MySector`. Do not add the rows up.

The **Peak** column is the slowest single call. The plugin has a Peak of 4.84 ms, about twice its average. A plugin with a small average and a large Peak is the one that causes stutters.

## Without a run: `!monitor top mods`

```text
!monitor top mods
```

```text
### Background mods and plugins
*Taken 104 s ago. A run gives accurate numbers.*
> `Main Work Peak On` Name
> `4.16 0.00 13.15 M` Mod: unnamed
> `2.66 0.00 13.10 M` Plugin: Example plugin
> `0.02 0.00 0.03 M` Mod: WeaponCore - 3.0
> `0.00 0.00 0.00 M` Mod: MagnetarMod
```

The same answer from the latest background total. It costs nothing, so it is the one to use on a server that is already struggling. The note says how old the total is. Background totals are good for trends and a first look. A run gives exact numbers: here the plugin reads 2.66 ms/f in the background total and 2.01 ms/f in the run above.

## Where a mod's code runs

A mod can add session components, which are parts that run on each frame. `!monitor session` lists them, with the game's own:

```text
!monitor top session
```

```text
> `Main Work Peak On` Name
> `4.29 0.00 18.24 M` Sandbox.Game.World.MySector
> `1.30 0.00 3.39 M` Sandbox.Engine.Physics.MyPhysics
> `0.07 0.00 0.18 M` VRage.Game.Components.Session.MyEntityComponentUpdater
> `0.01 0.00 0.14 M` CoreSystems.Session
```

`CoreSystems.Session` is WeaponCore's session component, at 0.01 ms. A mod's name in `!monitor mods` and the class names of its parts in `!monitor session`, `!monitor logic` and `!monitor callbacks` are two views of the same cost.

## What a mod allocates

```text
!monitor mods --alloc
```

```text
> `Alloc KB/f Main Work` Mod or plugin
> ` 2.5 5.99 0.01` Game
> ` 1.5 4.15 0.00` Mod: unnamed
> ` 0.3 0.01 0.00` Mod: WeaponCore - 3.0
```

The list is ordered by memory allocated, in KB per frame. A mod with a small time and a large Alloc KB/f makes garbage that causes pauses. It needs the Advanced measurement **Who allocates**. See [Lag from memory and garbage collection](Lag-memory-and-gc).

## Track it over time, in Quasar

The **Mods** tab keeps the same numbers for as long as you keep history. Open a row with its arrow to see the parts inside it.

![The Mods tab, with WeaponCore opened to show its parts](images/example/mods-opened.png)

*The Mods tab. The chart shows each owner's cost over the hour. The line for `Plugin: Example plugin` is flat at 0, then steps up to 2 ms when it was switched on, drops to 0 over a restart, and comes back. `Mod: WeaponCore - 3.0` is opened under the table: its parts are `CoreSystems.Session` and `ShieldAPI.NerdShieldAPI`, each with a **Look inside** button.*

How to use it:

- **Find the step.** A cost that stepped up is a change. The dashed lines are events: saves, restarts, and runs. If the step lines up with a **Plugin or mod changed** marker, an update may be the cause.
- **Open the row.** The parts say which class of the mod or plugin it is.
- **Press Look inside.** It sends a part to the [Inside tab](Example-method-calls), which shows what that part calls.

The **Costs** tab has the same, with the list set to **Mods and plugins**:

![The Costs tab, with Mods and plugins](images/example/costs-mods.png)

*The Costs tab with List set to Mods and plugins. The donut shows the shares now: `Mod: unnamed` and `Plugin: Example plugin`. The line chart shows the top 6 over time, and the table below has Main, Work, Peak, Calls per frame and Thread for every row.*

## Compare before and after

When a mod updates, or you add a plugin, ask what changed. The **Compare** tab puts two stretches of history side by side. Here, the stretch before the example plugin was switched on is compared with the stretch after:

![The Compare tab, before and after a plugin was switched on](images/example/compare-plugin.png)

*The Compare tab. The tiles at the top: sim speed 1.00 to 1.00 (no change), frame average 5.9 to 9.4 ms (+59%, worse), and the available time per frame 10.7 to 7.3 ms. In **Frame**, **Plugins** went from 0.14 to 2.05 ms. In **Mods and plugins**, `Plugin: Example plugin` went from 0.00 to 2.01 ms, and every other row stayed where it was.*

Sim speed did not change, but the server lost 3.4 ms of free time in every frame. That time is no longer there for anything else.

To compare around an event, pick one in **Around**. It fills in the stretches before and after it. **Same time yesterday** compares the last minutes with the same minutes a day earlier.

## What to do about a slow mod or plugin

- **A plugin:** ask its author, with the row and the Peak. Turn it off to see the difference: the Compare tab shows it.
- **A mod:** the author is in the Workshop page. A mod you cannot change can be removed, or its use limited.
- **Not sure which one:** a run on its own shows only the top rows. Turn the others off one at a time, and compare.
- **Want the method:** look inside the part. See [Look inside a method](Example-method-calls).

## A plan for a mod or plugin that is slow

1. `!monitor mods` to see the owners, or the **Mods** tab for the history.
2. Find the owner with the biggest **Main**, and the owner with the biggest **Peak**.
3. Open its row. The parts tell you which of its classes it is.
4. `!monitor drill PartName` to look inside. See [Look inside a method](Example-method-calls).
5. On the **Mods** tab, find when the cost stepped up, and compare around that time.
