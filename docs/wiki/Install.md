# Install

Monitor has two parts. Install both for the full set of features:

1. The **Quasar plugin**, once, in Quasar.
2. The **Magnetar plugin**, on each server.

You can also install only the Magnetar plugin. See [Without Quasar](#without-quasar).

## What you need

- Quasar version 1.6 or newer.
- Servers that run the Magnetar plugin loader, version 2.4.2.1 or newer. Monitor uses Magnetar's plugin services, which came in that version, and the loader can't check the version for you: on an older Magnetar, Monitor doesn't build. Monitor is built for Windows servers (Legacy and Interim) and Linux servers (Interim).

## Quasar

1. Get the package folder `senx.monitor`. There is no download yet, so build it from source. You need:
   - the .NET 10 SDK;
   - the Dedicated Server files: run `Setup.ps1` once (right-click it and choose Run with PowerShell), or add `-DS64 <DedicatedServer64 folder>` to the command below. Setup checks that the folder holds `Sandbox.Game.dll`, and quotes around a pasted folder are fine. It also asks for a Torch folder. Leave that empty: only the unsupported Torch build needs it;
   - Quasar's app folder, the one that holds `Agent\Magnetar.Protocol.dll`.

   Then run `tools/Package-Local.ps1 -QuasarInstall <that folder>`. It builds the folder in `artifacts/senx.monitor`.
2. Stop Quasar.
3. Copy the `senx.monitor` folder into Quasar's `Plugins` folder. If an older `senx.monitor` folder is there, replace it.
4. Start Quasar.
5. Quasar builds a small companion part and sends it to each managed server. Restart each server, so that it loads the companion.

Quasar keeps Monitor's history and settings in the `monitor` folder inside Quasar's install folder.

## Magnetar

Magnetar builds Monitor from its source code. There is no DLL to copy.

### From MagnetarHub

When Monitor is on MagnetarHub, install it like any other hub plugin: turn on **Monitor** in the server's plugin list (in Quasar, or in MagnetarConfig under **Plugins**, **Hub**), then restart the server.

### From your own copy of the source

1. Download the source from https://github.com/buttheadbob/Monitor.
2. Open MagnetarConfig for the server, and press F8 (**Plugins**, **Local & Dev Folders**).
3. Choose **Add**, and pick `Monitor.xml` from the Monitor source folder. This only registers the folder.
4. Open **Plugins**, **Hub**, and turn on Monitor. It shows as "Monitor - dev folder".
5. Restart the server.

If the server runs under Quasar, you can add the folder in Quasar's dev folders instead.

## Check that it works

1. Wait until the world is loaded, then wait 30 more seconds.
2. In the game or the server console, type `!monitor status`. You should see sim speed and frame times.
3. In Quasar, open the **Monitor** page and pick the server. After about a minute the charts fill in.

If the Monitor page says "Monitor's server plugin isn't running on this server", the Quasar part works, but the server does not run the Magnetar plugin. Turn Monitor on in that server's plugin list and restart the server. If it is on, look in the server's log for a Monitor build error. See [Troubleshooting](Troubleshooting).

## Without Quasar

A Magnetar server without Quasar still measures everything, and every chat command works.

- It keeps about one hour of history in memory.
- Monitor writes no files of its own. On a standalone server, Magnetar keeps the state that plugins share in its `PluginState` folder (`records.json` and `owner.lock`), because Monitor offers its API to other plugins there. If those plugin services don't start, Monitor writes a warning to the server log after about a minute, and keeps trying.
- It uses the default settings. See [Settings](Settings).

## Update

Both parts must come from the same version.

1. Replace the `senx.monitor` folder in Quasar's `Plugins` folder.
2. Update the Magnetar plugin (from the hub, or from your source folder).
3. Restart Quasar, then restart each server.

## Remove

1. Delete the `senx.monitor` folder from Quasar's `Plugins` folder.
2. Remove Monitor from each server's plugin list.
3. Restart Quasar and the servers.

Monitor removes all its patches when it stops. To delete its history too, delete the `monitor` folder inside Quasar's install folder.

## Torch

A Torch build exists as source code in `src/SenX.Monitor.Torch`. It is not supported and gets no new features. See `docs/Torch.md` in the source if you build it anyway.

## Build from source

The server plugin needs the Dedicated Server files and `PluginSdk.dll`.

1. Create a file `Directory.Build.props.user` next to `Directory.Build.props`.
2. In it, set `DS64` to the Dedicated Server's `DedicatedServer64` folder, and, if Magnetar isn't in `%APPDATA%\Magnetar` (Windows) or `~/.local/share/Magnetar` (Linux), `Magnetar` to Magnetar's install folder. The build finds `PluginSdk.dll` under it: in `Libraries/MagnetarLegacy` on Windows, and in `Libraries/MagnetarInterim` or `Bin` on Linux. Or set `MagnetarBin` to the folder that holds `PluginSdk.dll`. You can also pass them on the command line.
3. Run `build.ps1`. It raises the version, then builds. `build.ps1 magnetar` builds the server plugin, `build.ps1 quasar -QuasarInstall <your Quasar app folder>` the Quasar package, and `build.ps1` on its own all of them.

Every build gets the same version. It is kept in `Versioning/AssemblyVersion.cs`, which every part compiles, and `build.ps1` adds 1 to its last number each time and copies it into the Torch manifest and `quasar-plugin.json`. A build that isn't made through `build.ps1`, such as building `Monitor.slnx` in an IDE, keeps the version it finds. To start a new release, set the first three numbers in `Versioning/AssemblyVersion.cs` by hand, such as `0.2.0.0`.

- `tools/Package-Local.ps1 -QuasarInstall <your Quasar app folder>` builds the Quasar package in `artifacts/senx.monitor`. Add `-Destination <Quasar's Plugins folder>/senx.monitor` to build straight into Quasar. The package's files go into that folder itself, so never give the `Plugins` folder. The folder is emptied first, so nothing from an older build is left. A folder that isn't empty is refused unless it already holds this package.
- `samples/PreviewHost` shows the Quasar pages with made-up data, without Quasar or a game.

| Project | Holds |
|---|---|
| `src/SenX.Monitor.Core` | The measuring code. It has no game references, so it can be tested anywhere. |
| `src/SenX.Monitor.Magnetar` | The server plugin. On Magnetar, the loader builds it from `Monitor.xml`. |
| `src/SenX.Monitor.QuasarCompanion` | The small part that Quasar sends to each server. It passes Quasar's requests to the server plugin. |
| `src/SenX.Monitor.Contracts` | Message types shared by the server plugin and Quasar. |
| `src/SenX.Monitor.Api` | The public API for other plugins. |
| `src/SenX.Monitor` | The pages and the history store. |
| `src/SenX.Monitor.Quasar` | The Quasar plugin. `quasar-hub.xml` publishes it. |
| `src/SenX.Monitor.Torch` | The unsupported Torch build. |

### After a game update

Monitor patches 90 call sites in 54 game methods. Its table lists them as 84 sites, because some sites cover a call that comes more than once in the same method. PatchCheck, a separate patch site checker that grew out of Monitor's own tools, checks them against a game build in seconds, with no server running. Build it from its own repository, as its README says. Monitor's patch table is in `tools/patch-sites.json`, and a test keeps it the same as the code's table.

1. Check the sites, with Harmony's reader for Magnetar and Torch's for the Torch build:

   ```bash
   PatchCheck check tools/patch-sites.json --game "<DedicatedServer64>" --format text --strict
   PatchCheck check tools/patch-sites.json --torch "<Torch folder>" --format text --strict
   ```

2. When the sites are right, write the fingerprints again. A fingerprint is a short hash of a method's code, so the next game update shows which methods changed. Harmony (Magnetar's patching library) and Torch read code slightly differently, so each has its own set:

   ```bash
   PatchCheck lock tools/patch-sites.json --game "<DedicatedServer64>" --update --csharp src/SenX.Monitor.Magnetar/Patching/Fingerprints.Generated.cs --namespace SenX.Monitor.Magnetar.Patching
   PatchCheck lock tools/patch-sites.json --torch "<Torch folder>" --update --csharp src/SenX.Monitor.Torch/Worker/Fingerprints.Generated.cs --namespace SenX.Monitor.Magnetar.Patching
   ```

3. Run Monitor's own offline checks. They really patch every method, send the chat commands through the SDK, time clusters on real Havok (the game's physics engine), and rewrite every method with Torch's reader. Each prints what passed and exits with 0 when everything did:

   ```bash
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --apply
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --commands
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --physics
   PatchCheck host --torch "<Torch folder>" --assembly tools/SenX.Monitor.Torch.Checks/bin/Release/net48/SenX.Monitor.Torch.Checks.dll --entry SenX.Monitor.Torch.Checks.DryRewrite.Run
   ```

PatchCheck loads the game's DLLs from the folder it's given, so nothing in Monitor's repository loads code from a folder.

More technical details are in `docs/Phase1.md` to `docs/Phase7.md` and `docs/Charts.md` in the source.

**No unsafe code:** Monitor has no `unsafe` code and no pointers. The measuring code keeps its data in plain managed arrays that it allocates once, when the game is ready and off the game thread, and keeps for as long as the server runs. Who allocates gets its arrays the first time it is turned on, also off the game thread. Nothing is allocated per call or per frame, so measuring makes no garbage of its own. The runtime itself can allocate a few kilobytes on that thread once or twice in a day, which Monitor's day-long test allows for. Monitor ships no native files.
