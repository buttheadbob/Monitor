# Lag from a mod or a plugin

Mods and plugins run their own code every frame. When one of them is slow, no grid or block list shows it, because the cost is not in a block. It is in the mod's code. Monitor groups time by whose code it is, so you can see it.

## Find them

```text
!monitor mods
```

This times every call for 10 seconds, then lists the costliest owners of code: each mod, each plugin, and the game. The top few show the parts under them. From the example server:

```text
### Mods and plugins
> `Main Frame Work Peak On` Mod or plugin
> `5.78 82.9% 0.01 14.38 M` Game
> `4.35 62.4% 0.00 14.38 M`  Sandbox.Game.World.MySector
> `1.30 18.6% 0.00 1.84 M`  Sandbox.Engine.Physics.MyPhysics
> `0.08 1.1% 0.00 0.12 M`  VRage.Game.Components.Session.MyEntityComponentUpdater
> `4.16 59.7% 0.00 12.98 M` Mod: unnamed
> `4.16 59.7% 0.00 12.98 M`  Sandbox.Game.EntityComponents.MyIngameScriptComponent
> `0.00 0.0% 0.00 0.00 M` Plugin: LinuxCompat
> `0.00 0.0% 0.00 0.00 M` Plugin: Error Reporting
> `0.00 0.0% 0.00 0.00 M` Plugin: DotNetCompat
> `0.00 0.0% 0.00 0.00 M` Plugin: SenX.Monitor.QuasarCompanion
*!monitor drill NAME looks inside one part.*
```

The names are written `Game`, `Mod: NAME` and `Plugin: NAME`. The indented rows are parts of the row above. The last line tells you how to go further: `!monitor drill` looks inside one part.

### Reading it

- **Game** is the game's own code. It is the largest here, and the parts under it show where its time goes.
- **Mod: unnamed** is time in code that the game groups as a mod without a name. Here it holds one part, `MyIngameScriptComponent`, which runs programmable blocks. The same time is counted under Game too, so the shares add up to more than 100%.
- **Plugin: NAME** rows show each plugin. A plugin at 0.00, like these, costs nothing you can measure. A plugin with a real Main is what you are looking for.

Rows can overlap, so do not add them up. Compare rows in the same list.

## A mod at the top

Say a list shows a mod called `Mod: Example Shields` with a Main of 2.40. The names and numbers here are made up. Ask what it does with that time, and open its biggest part:

```text
!monitor drill ExampleShields.ShieldSession
```

See [Look inside a method](Lag-look-inside) for how to read the answer. The **Mods** tab in Quasar lists the same rows, and its **Costs** and **Compare** tabs show whether the mod got slower after an update.

If a mod costs a lot and you cannot change it, the options are to remove it, to ask its author, or to limit what players do that uses it.

## A plugin at the top

A plugin that patches the game's own methods can slow many things at once, so the cost shows up in the game's rows, not in a row with the plugin's name. To see which plugins patch the game, type:

```text
!monitor patches
```

```text
### 125 methods patched by other plugins
> `Methods Patches` Plugin
> ` 51 53` DotNetCompat
> ` 40 40` LinuxCompat
> ` 20 38` Quasar.Agent
> ` 22 22` MagnetarInterim
```

Each plugin has the number of game methods it changes and the number of patches. A patch is code that runs before, after, or in place of a game method. Many patches are fine. Look for a plugin that patches a method that your measurement showed to be hot.

The **Patches** tab in Quasar lists the methods, with which plugins patch each one. Select up to 8 and start an **audit**. The audit measures what the patches cost, by splitting each call into plugin code that runs before, the game's own method, and plugin code that runs after.

![The Patches tab, with the audit result](images/example/patches-audit-result.png)

*An audit result on the Patches tab. Each method is split into the plugins' code before, the original method, and the plugins' code after.*

## Is Monitor itself working?

```text
!monitor health
```

```text
### Monitor health
`Methods patched` **54**
`Sites ok ` **84**
`Drifted ` **0**
`Unavailable ` **0**
`Taken over ` **0**
`Left alone ` **0**
```

Monitor measures by patching too. `Taken over` or `Unavailable` means another plugin rewrote some calls that Monitor times, or a game update changed them. Monitor skips only those parts, and runs say when some numbers read low because of it. The server is not affected. See [Troubleshooting](Troubleshooting).

## Over time

The **Mods** tab shows time by whose code it is, over the range you pick. Open a row to see where that mod or plugin spends its time. A mod that was fine yesterday and costs 2 ms today is easy to see here, and the **Compare** tab puts the two days side by side.

![The Mods tab](images/example/tab-Mods.png)

*The Mods tab.*
