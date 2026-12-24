# Lag from a mod or a plugin

**In short:** see how much time each mod and plugin takes, find the slow part inside it, and collect what its author needs to fix it.

A **mod** changes the world and is loaded from the Steam Workshop. A **plugin** changes the server program. Both can run their own code in every frame. That cost is not in a block, so the grid lists don't show it. Monitor also groups time by **whose code it is**.

## On this page

- [Is it this kind of lag?](#is-it-this-kind-of-lag)
- [Find the mod or plugin](#find-the-mod-or-plugin)
- [What the rows mean](#what-the-rows-mean)
- [Did it get slower?](#did-it-get-slower)
- [See what is slow inside it](#see-what-is-slow-inside-it)
- [Plugins that change the game](#plugins-that-change-the-game)
- [What to do about it](#what-to-do-about-it)
- [When a list stays empty](#when-a-list-stays-empty)

## Is it this kind of lag?

It probably is when you see one or more of these:

- On the **Overview** tab, the **Plugins** band is big.
- The **Session components** band is big, and the **Scripts** list doesn't explain it.
- The lag began after you added or updated a mod or a plugin.

## Find the mod or plugin

**On the page:**

1. Open the **Mods** tab. The chart shows the 6 costliest. The table below it has the latest total.
2. Look at the top row under **Main ms/f**.
3. Click the small arrow before its name. Below the table you see **Where … spends its time**, with a chart and a table of its parts.
4. To be sure, open the **Runs** tab, click **Start run**, and read the **Mods and plugins** list.

![The Mods tab. The line of Plugin: Example plugin jumps from about 2 to about 12 ms at 13:30. In the table its row is open, and a second chart shows the part inside it.](images/mods.png)

*The Mods tab on a test server. **Plugin: Example plugin** was made slow on purpose at 13:30. Its row is open, so the part inside it has its own chart.*

**In chat:**

```text
!monitor mods
```

This times every call for 10 seconds, then lists each mod, each plugin and the game. The top ones also show their parts, a little further to the right. For the latest background total without a run, type `!monitor top mods`.

## What the rows mean

| Row | What it is |
|---|---|
| **Mod: NAME** | Code from that mod |
| **Plugin: NAME** | Code from that plugin |
| **Mod: unnamed** | Mod code for which Monitor has no name. If its part is `MyIngameScriptComponent`, it is programmable blocks. See [Lag from a slow script](Lag-slow-script). |
| **Game** | The game's own code. It is in runs, not on the Mods tab. |

- **Main ms/f** is the time in every frame. A frame has 16.7 ms for everything. Many plugins read 0.00, and those cost nothing you can measure.
- **Peak ms** is the slowest single call.

> **Careful:** Rows can overlap, because one owner's code can run inside another's. Compare the rows with each other. Don't add them up.

## Did it get slower?

The chart on the **Mods** tab shows it. Pick a longer **Range** at the top of the page, and look for a line that steps up. The dashed lines mark events.

To compare before and after an update:

1. Open the **Compare** tab.
2. Under **Around**, pick the event, such as the restart or the mod that changed. Monitor compares the time before it with the time after it.
3. Read the lists. **Change** says how much each row went up or down.

## See what is slow inside it

This finds the slow method. A method is one named piece of code. It needs permission to control servers.

1. On the **Mods** tab, open the row.
2. In the table of parts, click **Look inside** next to the biggest part. The **Inside** tab opens and searches for it.
3. Click **Look inside** next to the method it found. After 10 seconds you see what that method calls, and how long each call takes.

In chat, type `!monitor drill NAME` with the name of the part. [Look inside a method](Lag-look-inside) explains the answer.

## Plugins that change the game

A plugin can also change the game's own methods. This is called a **patch**. The extra time can then show up in the game's rows, and not under the plugin's name.

1. Open the **Patches** tab. **By plugin** shows how many methods each plugin changes. **Patched methods** lists them.
2. Pick the methods you suspect, up to 8. Use **Find** to search by method or plugin.
3. Click **Audit … chosen**. Monitor measures them for the seconds you set, 30 at first. This needs permission to control servers.
4. Read **Last audit**. For each method you see three times:
   - **Prefixes ms/f**: plugin code that runs before the method
   - **Original ms/f**: the method itself
   - **Postfixes ms/f**: plugin code that runs after it

![The Patches tab with two methods picked and the button Audit 2 chosen. Above it are the last audit, with zeros, and a table with the number of patches of each plugin.](images/patches-audit.png)

*The Patches tab on a test server. The two methods in the last audit were not called during the 30 seconds, so they read 0.*

In chat, `!monitor patches` lists how many methods each plugin patches. The audit is only on the page.

> **Tip:** Many patches are not a problem by themselves. Only the time they take matters.

<details><summary>What an audit can't tell you</summary>

- If several plugins change the same method, their time is shown together. Monitor can't tell one plugin's prefix from another's.
- A **transpiler** changes the inside of the method. Its cost is part of **Original ms/f** and can't be split out.
- Times are added up over all threads.

</details>

## What to do about it

1. **Check for an update** of the mod or plugin.
2. **Check its settings.** Some have an option to do less, or to work less often.
3. **Take it out for a test,** if you can do without it. Measure before and after.
4. **Tell its author.** On the **Runs** tab, open the run and click **Copy as text**. Send that text, and the name of the slow method if you found it.

## When a list stays empty

Monitor measures with patches too. Another plugin can rewrite the game code that Monitor needs, and then some rows read low or stay empty. The server isn't harmed.

- **On the page:** the **Patches** tab then has a part called **Calls Monitor can't time**. It says which plugin rewrote the method.
- **In chat:** type `!monitor health` and look at **Taken over**, **Drifted** and **Unavailable**. All three should be 0.

See [Troubleshooting](Troubleshooting).

---

**Next:** [Look inside a method](Lag-look-inside) · **See also:** [Find lag](Find-lag), [Mods and plugins example](Example-mods-and-plugins), [Lag that comes and goes](Lag-comes-and-goes)
