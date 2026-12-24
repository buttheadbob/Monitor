# Install

**In short:** Monitor has two parts, one in Quasar and one on each game server. This page helps you install both, step by step, and check that they work.

## On this page

- [What you need](#what-you-need)
- [How the parts fit together](#how-the-parts-fit-together)
- [Step 1: get Monitor's files](#step-1-get-monitors-files)
- [Step 2: make the Quasar package](#step-2-make-the-quasar-package)
- [Step 3: put the package in Quasar](#step-3-put-the-package-in-quasar)
- [Step 4: turn Monitor on for your servers](#step-4-turn-monitor-on-for-your-servers)
- [Check that it works](#check-that-it-works)
- [Without Quasar](#without-quasar)
- [On a Quasar cluster](#on-a-quasar-cluster)
- [When Monitor is on the hubs](#when-monitor-is-on-the-hubs)
- [Update](#update)
- [After a game update](#after-a-game-update)
- [Remove](#remove)
- [Torch](#torch)

## What you need

- **Quasar** 1.8.22 or newer. Quasar is the web page you manage your servers with.
- **Magnetar** 2.4.2.3 or newer on each server. Magnetar is the program that loads plugins into the game server. An older Magnetar can't build Monitor, and it can't tell you that its version is the reason.
- A Windows server (Magnetar Legacy or Interim) or a Linux server (Magnetar Interim).
- An admin account in Quasar.

To make the Quasar package you also need these on the computer where you make it:

- the **.NET 10 SDK**, Microsoft's free tool for building programs;
- the game's Dedicated Server files;
- Quasar's app folder.

> **Careful:** Monitor is not on MagnetarHub or QuasarHub, the lists that plugins are normally installed from. So you install it from its source files, as this page shows.

## How the parts fit together

| Part | Where it goes | What it does |
|---|---|---|
| The **Quasar plugin** | Once, in Quasar | Shows the Monitor page, keeps the history and sends Discord alerts |
| The **Magnetar plugin** | On each game server | Measures the server and answers chat commands |

There is also a small **companion**. It passes messages between the two parts. It is inside the Quasar package, and Quasar copies it to a server when that server starts. You don't install it yourself.

You can use the Magnetar plugin alone. Then go to [Without Quasar](#without-quasar).

## Step 1: get Monitor's files

1. Open https://github.com/buttheadbob/Monitor in your browser.
2. Download the source and unpack it. On GitHub that is **Code**, then **Download ZIP**.
3. Put the folder in a place where it can stay, on the computer that Quasar runs on, for example `C:\Monitor`. Don't leave it in Downloads or on your Desktop: Quasar runs under its own Windows account, which may not be allowed to read those. Magnetar reads the folder again later.

You should see the files `Monitor.xml`, `Setup.ps1` and `quasar-plugin.json` in the folder.

## Step 2: make the Quasar package

There is no ready-made package, so you build it with one command.

> **Quasar runs on Linux?** These steps are for Windows. The scripts in them make Windows links. Making the package on Linux isn't described yet.

1. Install the .NET 10 SDK.
2. In the Monitor folder, right-click `Setup.ps1` and choose **Run with PowerShell**.
3. When it asks for the folder that holds `SpaceEngineersDedicated.exe`, paste the path of the game's `DedicatedServer64` folder and press Enter.
4. When it asks for a Torch folder, press Enter. Leave it empty.
5. Find Quasar's app folder. It is the folder that holds `Quasar.exe` and an `Agent` folder. With Quasar's guided installer on Windows it is `C:\Program Files\Quasar`, unless you chose another one.
6. Open PowerShell in the Monitor folder and run this command, with your own app folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\tools\Package-Local.ps1 -QuasarInstall "C:\Program Files\Quasar"
   ```

At the end you should see **Package ready:** and a path. The package is the folder `artifacts\senx.monitor` inside the Monitor folder.

<details>
<summary>If the command stops with an error</summary>

| Message | What to do |
|---|---|
| "The term 'dotnet' is not recognized" | The .NET 10 SDK isn't installed, or PowerShell was open while you installed it. Install it, then open a new PowerShell window. |
| "The Quasar adapter failed to build." | Read the first error above it. Check that you have the .NET 10 SDK and an internet connection. |
| "Not found: … Set -QuasarInstall to your Quasar install." | The path is not Quasar's app folder. Check step 5. |
| "The Magnetar companion failed to build." | The game's files may not be found. Run `Setup.ps1` again, or add `-DS64 "<your DedicatedServer64 folder>"` to the command. |
| "'…' isn't empty and doesn't hold this package, so nothing was built." | You gave a `-Destination` folder that holds other files. Leave `-Destination` out. |

</details>

More options are on [Build from source](Build-from-source).

## Step 3: put the package in Quasar

Quasar reads plugins from the `Plugins` folder in its **data folder**. With the guided installer on Windows, the data folder is `C:\ProgramData\Quasar`, unless you chose another one. On Linux it is Quasar's install folder.

1. Stop Quasar. In Quasar, click the power button at the top right, then **Shutdown Quasar**. Your game servers keep running.
2. Open Quasar's data folder, then its `Plugins` folder. Make the `Plugins` folder if it isn't there.
3. Copy the whole `senx.monitor` folder into `Plugins`. If an older `senx.monitor` is there, replace it.
4. Check that you now have `Plugins\senx.monitor\quasar-plugin.json`.
5. Start Quasar again. On Windows, open PowerShell as administrator and run `Start-Service Quasar`. On Linux, run `systemctl --user start quasar.service`, or `sudo systemctl start quasar.service` if Quasar was installed for the whole machine.
6. In Quasar, open **UI Plugins**. Only admins can.

You should see **1** or more at **Loaded**, and **0** at **Load errors**. **Monitor** is in the menu on the left.

![Quasar's UI Plugins page. Loaded is 1, Load errors is 0, and Monitor is in the menu on the left. Below is the QuasarHub Catalog.](images/quasar-ui-plugins.png)

*The UI Plugins page on a test server, with one plugin loaded and no load errors.*

## Step 4: turn Monitor on for your servers

In Quasar, a **config profile** holds a server's settings, mods and plugins. You turn Monitor on in the profile. All servers that use the profile get it.

![Quasar's Configs page with one profile open. It has a Save profile button and the tabs World, Plugins, Mods and Command aliases.](images/quasar-configs.png)

*The Configs page on a test server. The Plugins tab is next to World.*

First tell Quasar where Monitor's files are:

1. Open **Configs** and pick the profile your server uses.
2. Scroll to the bottom and open **Developer**.
3. Click **Add dev folder...**. The window **Pick plugin manifest** opens. It shows the files of the computer Quasar runs on.
4. Go to your Monitor folder and click `Monitor.xml`.
5. Click **Use this manifest**.

Then turn Monitor on:

1. In the same profile, open the **Plugins** tab.
2. Under **Plugin catalog**, search for **Monitor**. If you don't see it, turn on **Show dev folders**.
3. Tick **Use** in Monitor's row. The row is marked **Local dev folder**. Monitor then shows under **Plugins to load**.
4. Untick **Debug build** in that row. Monitor is then built as a release build.
5. Click **Save profile**.
6. Restart each server that uses the profile.

Magnetar builds Monitor from its source files when the server starts. There is no file for you to copy.

> **Careful:** The **Plugins** page in Quasar's main menu is a different page. It changes the settings of plugins that are already running. You can't turn a plugin on there.

![Quasar's Plugins page, titled Plugin configuration, with a server picked and an empty list of recent plugin logs](images/quasar-plugins.png)

*The Plugins page on a test server. This is not the place to turn Monitor on.*

## Check that it works

1. Wait until the server's world is loaded, then wait 30 seconds more.
2. In Quasar, open **Chat**, pick the server, and send `!monitor status`. You can also type it in the game, or in the server console.

You should see a reply with the sim speed and frame times.

![Quasar's Chat page with the end of a reply to !monitor status: memory, world counts and what Monitor itself costs](images/chat-status.png)

*The end of a reply on a test server. Quasar's Chat page shows the star marks as plain text.*

3. Click **Monitor** in Quasar's menu.
4. Pick your server under **Server**.

After about a minute the charts start to fill in.

![The Monitor page inside Quasar, with Monitor picked in the menu on the left and the Overview tab open](images/quasar-menu.png)

*The Monitor page on a test server, with **Range** set to 1 hour.*

If the page says **"Monitor's server plugin isn't running on this server"**, the Quasar part works, but the server doesn't run the Magnetar plugin. See [Troubleshooting](Troubleshooting#the-monitor-page-says-monitors-server-plugin-isnt-running-on-this-server).

Everything works? Go to [Quick start](Quick-start).

## Without Quasar

A server without Quasar still measures everything, and every chat command works. You don't get the Monitor page, the charts or Discord alerts.

You need Monitor's files from [step 1](#step-1-get-monitors-files), on the computer the game server runs on. You don't need step 2 or 3.

1. Open **MagnetarConfig** for the server.
2. Press F8. That opens **Plugins**, **Local & Dev Folders**.
3. Choose **Add Dev Folder…**, and pick `Monitor.xml` in your Monitor folder. This only tells Magnetar where the files are.
4. Open **Plugins**, **Hub**, and turn on **Monitor - dev folder**.
5. Restart the server.
6. When the world is loaded, wait 30 seconds and type `!monitor status`.

Good to know:

- Monitor keeps about one hour of history, in memory only.
- It uses the default [settings](Settings).
- Monitor writes no files of its own. Magnetar keeps two small files, `records.json` and `owner.lock`, in its `PluginState` folder, because other plugins can ask Monitor for data there. If those plugin services don't start, Monitor writes a warning to the server log after about a minute, and keeps trying.

## On a Quasar cluster

A cluster is several game servers, called nodes, that Quasar runs as one world.

**Monitor's pages can't show a cluster's nodes while Monitor isn't on QuasarHub.** A cluster takes the companion only from a plugin that was installed from QuasarHub.

A node needs two parts:

- **The Magnetar plugin.** Turn on **Monitor** in the config profile the cluster uses. It can come from a dev folder only if that folder is a Git checkout with no uncommitted changes.
- **The companion.** Quasar gives it to nodes only when the Quasar plugin came from QuasarHub. If you copied the `senx.monitor` folder, a node can't get it.

<details>
<summary>What Quasar says about the missing companion, and what to do</summary>

The messages name `SenX.Monitor.QuasarCompanion`:

| Step | What happens |
|---|---|
| Setting up a new cluster | It goes on, and lists the companion as "left out, no provenance metadata". |
| Turning a server into a cluster | It stops: "Conversion cannot preserve plugins without source provenance". |
| Staging a profile on a cluster you already have | It stops: "Selected plugins lack pinned provenance". |

To get past a step that stops:

1. Stop Quasar.
2. Move the `senx.monitor` folder out of Quasar's `Plugins` folder.
3. Start Quasar and try the step again.

Monitor's page is gone from Quasar until you put the folder back the same way.

Don't use **Disable** on the **UI Plugins** page for this. After a restart, that page can turn a plugin on again only if it came from QuasarHub.

On a cluster without the companion, the Monitor page still opens, but it has no data from the nodes. A node's page says: "This server isn't answering. Monitor needs its worker running on the server. (Companion plugin 'senx.monitor' is not loaded or does not expose a Quasar handler.)"

</details>

## When Monitor is on the hubs

These ways work only when Monitor is listed there:

- **QuasarHub, for the Quasar plugin.** Open **UI Plugins**, find Monitor under **QuasarHub Catalog**, click **Install**, then **Restart Quasar**. Restart your servers after that. For a cluster you already have, stage its profile again, so the nodes get the companion.
- **MagnetarHub, for the Magnetar plugin.** Turn on **Monitor** on the profile's **Plugins** tab in Quasar, or in MagnetarConfig under **Plugins**, **Hub**. Then restart the server.

## Update

Both parts must come from the same version of Monitor.

1. Download the new source and replace the files in your Monitor folder.
2. Make the package again, as in [step 2](#step-2-make-the-quasar-package). Run `Setup.ps1` again only if the `GameBinaries` link it made is gone from the folder.
3. Put the package in Quasar, as in [step 3](#step-3-put-the-package-in-quasar).
4. Restart each server. That loads both the new Magnetar plugin and the new companion.

## After a game update

You don't have to do anything first. If the game changed a part that Monitor times, Monitor leaves that part out and measures the rest.

1. Start the server.
2. Send `!monitor health` in chat. It lists what Monitor could not time.
3. If Monitor doesn't answer at all, look in the server's log for a Monitor build error.
4. If something is listed, look for a newer version of Monitor and [update](#update).

Developers can check Monitor against a new game version without a server. See [Build from source](Build-from-source#after-a-game-update).

## Remove

1. In Quasar, open **Configs**, pick the profile, open the **Plugins** tab and take Monitor out. Click **Save profile**. Without Quasar, turn Monitor off in MagnetarConfig under **Plugins**, **Hub**.
2. Stop Quasar.
3. Delete the `senx.monitor` folder from Quasar's `Plugins` folder.
4. Start Quasar, then restart the servers.

Monitor's history and settings stay in the `monitor` folder in Quasar's data folder. Delete that folder too if you don't want to keep them.

> **Careful:** Deleting the `monitor` folder deletes all history, incidents, saved runs and settings for all servers.

## Torch

There is a Torch version as source code only. It is not supported and gets no new features. If you build it anyway, read `docs/Torch.md` in the source.

---

**Next:** [Quick start](Quick-start) · **See also:** [Troubleshooting](Troubleshooting), [Permissions](Permissions), [Build from source](Build-from-source)
