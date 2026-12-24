# Build from source

**In short:** this page is for developers. It shows how to build each part of Monitor, make a local Quasar package, and check Monitor against a new game version.

You only want to use Monitor? Follow [Install](Install). It has the one build command you need.

## On this page

- [What you need](#what-you-need)
- [Set up once](#set-up-once)
- [Build](#build)
- [Run the tests](#run-the-tests)
- [Make a Quasar package](#make-a-quasar-package)
- [Versions](#versions)
- [See the pages without a server](#see-the-pages-without-a-server)
- [The projects](#the-projects)
- [After a game update](#after-a-game-update)
- [No unsafe code](#no-unsafe-code)

## What you need

- The .NET 10 SDK.
- The Dedicated Server's `DedicatedServer64` folder.
- For the server plugin: `PluginSdk.dll`, which comes with Magnetar.
- For the Quasar package: Quasar's app folder, which holds `Quasar.Plugin.Abstractions.dll`, `Quasar.Ui.Abstractions.dll` and `Agent\Magnetar.Protocol.dll`.
- To build `Monitor.slnx`, run the tests or see the preview: Quasar's source code, in a folder named `quasar` next to the Monitor folder. The build finds it there by itself. `build.ps1 magnetar` and the Quasar package don't need it.

## Set up once

1. Run `Setup.ps1`: right-click it and choose **Run with PowerShell**.
2. Give it the folder that holds `SpaceEngineersDedicated.exe`.
3. Leave the Torch folder empty, unless you build the unsupported Torch version.

It makes a link named `GameBinaries` in the source folder. The build finds the game's files through it.

To give the folders without questions:

```powershell
.\Setup.ps1 -GameDirectory D:\DedicatedServer\DedicatedServer64
```

### Other folders

You can set the paths in a file named `Directory.Build.props.user`, next to `Directory.Build.props`. It wins over the links. Git ignores it.

```xml
<Project>
  <PropertyGroup>
    <DS64>D:\DedicatedServer\DedicatedServer64</DS64>
    <Magnetar>D:\Magnetar</Magnetar>
  </PropertyGroup>
</Project>
```

| Name | What it is | When you need it |
|---|---|---|
| `DS64` | The `DedicatedServer64` folder | When you don't use `Setup.ps1` |
| `Magnetar` | Magnetar's install folder. `PluginSdk.dll` is looked for in `Libraries/MagnetarLegacy` on Windows, and in `Libraries/MagnetarInterim` or `Bin` on Linux. | When Magnetar isn't in `%APPDATA%\Magnetar` (Windows) or `~/.local/share/Magnetar` (Linux) |
| `MagnetarBin` | The folder that holds `PluginSdk.dll` | Instead of `Magnetar` |

You can also pass them on the command line, such as `-p:DS64=...`. That wins over everything else.

## Build

| Command | What it builds | Where it goes |
|---|---|---|
| `.\build.ps1 magnetar` | The server plugin | `src\SenX.Monitor.Magnetar\bin\Release` |
| `.\build.ps1 quasar -QuasarInstall <Quasar's app folder>` | The Quasar plugin and its companion | `artifacts\senx.monitor` |
| `.\build.ps1 torch` | The unsupported Torch version, on Windows only | `artifacts\torch\Monitor.zip` |
| `.\build.ps1 -QuasarInstall <Quasar's app folder>` | All of them | |

- Add `debug` after the target for a debug build, such as `.\build.ps1 magnetar debug`. The Quasar package and the Torch zip are made by release builds only.
- You can set `MONITOR_QUASAR_INSTALL` to Quasar's app folder instead of giving `-QuasarInstall`.

On a server, Magnetar builds the server plugin itself from `Monitor.xml`. You don't copy the result of `build.ps1 magnetar` to it.

## Run the tests

1. Build first: `dotnet build Monitor.slnx -c Release`.
2. Run every test that needs no server:

   ```powershell
   .\tests\Test-All.ps1
   ```

At the end it says **All tests passed.**, or **FAILED:** with the names of the groups that failed.

It runs the C# tests, the tests of the pages' browser scripts, and the live test tool's own tests. The browser script tests need Node.js. The live test tool's tests need Python with pytest. A group whose program isn't installed, or that has no test files, counts as failed, so tests that didn't run can't look like a pass.

Add `-Torch` for the unsupported Torch version's tests. Build `Monitor.Torch.slnx` first. They run on Windows only.

To test Monitor on a real server in Docker, with a browser, read `tests/LiveTest/README.md` in the source.

## Make a Quasar package

`build.ps1 quasar` raises the version. To make a package without that, run the packaging script itself:

```powershell
.\tools\Package-Local.ps1 -QuasarInstall <Quasar's app folder>
```

| Option | What it does |
|---|---|
| `-QuasarInstall` | Quasar's app folder. Required. |
| `-DS64` | The `DedicatedServer64` folder, when the build can't find it |
| `-Destination` | Where the package goes. The default is `artifacts\senx.monitor`. |

To build straight into Quasar, give the package's own folder, `<Quasar's data folder>\Plugins\senx.monitor`. Then restart Quasar, and restart each server.

> **Careful:** Never give the `Plugins` folder itself as `-Destination`. The package's files go straight into the folder you name, and what an older package left there is removed.

The script protects you from mistakes:

- A folder that isn't empty is refused, unless it already holds this package.
- The source folder, a link and a file are refused.
- It builds in a temporary folder first. If the build fails, the old package stays as it was.

## Versions

All parts carry the same version. It is in `Versioning/AssemblyVersion.cs`.

- `build.ps1` adds 1 to the last number before it builds. It doesn't when nothing you asked for can be built, or when the Quasar folder you gave isn't there.
- It copies the version to the other files that name it, such as `quasar-plugin.json`, the Torch manifest, the sample plugin and this release's heading in `CHANGELOG.md`.
- Building `Monitor.slnx` in an IDE keeps the version as it is.
- For a new release, change the first three numbers in `Versioning/AssemblyVersion.cs` by hand, such as `0.2.0.0`.

## See the pages without a server

`samples/PreviewHost` shows Monitor's pages with made-up data. It needs no running Quasar and no game server.

1. Get Quasar's source code, as in [What you need](#what-you-need).
2. Run `dotnet run --project samples/PreviewHost` in the Monitor folder.
3. Open `http://127.0.0.1:5188` in your browser. Only your own computer can reach it.

![The Overview tab in the preview, with sim speed 0.58 and charts of made-up data](images/pv-overview.png)

*The preview, with made-up data.*

## The projects

| Project | What it holds |
|---|---|
| `src/SenX.Monitor.Core` | The code that measures. It doesn't need the game, so it can be tested anywhere. |
| `src/SenX.Monitor.Magnetar` | The server plugin. Magnetar builds it from `Monitor.xml`. |
| `src/SenX.Monitor.QuasarCompanion` | The small part Quasar puts on each server. It passes Quasar's requests to the server plugin. |
| `src/SenX.Monitor.Contracts` | The messages between the server plugin and Quasar. |
| `src/SenX.Monitor.Api` | The public [API](API) for other plugins. |
| `src/SenX.Monitor` | The history, the charts, and what the pages ask for. |
| `src/SenX.Monitor.Browser` | The pages. They run in the browser. |
| `src/SenX.Monitor.Quasar` | The Quasar plugin. |
| `src/SenX.Monitor.Torch` | The unsupported Torch version. |

More details are in `docs/Phase1.md` to `docs/Phase7.md` and `docs/Charts.md` in the source.

## After a game update

Monitor times the game by changing calls inside the game's methods while they are in memory. Such a change is a [patch](Glossary#patch). Monitor patches 90 calls in 54 game methods. Its table lists them as 84 places, because some calls come more than once in the same method.

A game update can change those methods. **PatchCheck** checks them against the new game version in seconds, with no server running. It is a separate tool. Build it from its own repository, as its README says.

Monitor's list of places is `tools/patch-sites.json`.

1. Build Monitor and its checks against the new game files: `dotnet build Monitor.slnx -c Release`. For the Torch checks, build `Monitor.Torch.slnx` the same way.
2. Check the places, for Magnetar and for Torch:

   ```bash
   PatchCheck check tools/patch-sites.json --game "<DedicatedServer64>" --format text --strict
   PatchCheck check tools/patch-sites.json --torch "<Torch folder>" --format text --strict
   ```

3. Fix the places that are reported, then check again.
4. When all are right, write the fingerprints again. A [fingerprint](Glossary#fingerprint) is a short code made from a method. It shows after the next game update which methods changed. Magnetar and Torch read methods a little differently, so each has its own set:

   ```bash
   PatchCheck lock tools/patch-sites.json --game "<DedicatedServer64>" --update --csharp src/SenX.Monitor.Magnetar/Patching/Fingerprints.Generated.cs --namespace SenX.Monitor.Magnetar.Patching
   PatchCheck lock tools/patch-sites.json --torch "<Torch folder>" --update --csharp src/SenX.Monitor.Torch/Worker/Fingerprints.Generated.cs --namespace SenX.Monitor.Magnetar.Patching
   ```

5. Run Monitor's own checks. They patch every method for real, send the chat commands, time physics clusters, and change every method with Torch's reader. Each prints what passed, and exits with 0 when all did:

   ```bash
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --apply
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --commands
   PatchCheck host --game "<DedicatedServer64>" --assembly tools/SenX.Monitor.Checks/bin/Release/net48/SenX.Monitor.Checks.dll --entry SenX.Monitor.Checks.Offline.Run -- --physics
   PatchCheck host --torch "<Torch folder>" --assembly tools/SenX.Monitor.Torch.Checks/bin/Release/net48/SenX.Monitor.Torch.Checks.dll --entry SenX.Monitor.Torch.Checks.DryRewrite.Run
   ```

PatchCheck loads the game's files from the folder you give it.

## No unsafe code

Monitor has no `unsafe` code and no pointers, and it ships no native files.

<details>
<summary>How it measures without making garbage</summary>

The measuring code keeps its data in plain managed arrays. It makes them once, when the game is ready and off the game thread, and keeps them as long as the server runs. **Who allocates** gets its arrays the first time you turn it on, also off the game thread.

Nothing is allocated for each call or each frame. The .NET runtime itself can allocate a few kilobytes on that thread once or twice in a day. Monitor's day-long test allows for that.

</details>

---

**Next:** [API](API) · **See also:** [Install](Install), [Troubleshooting](Troubleshooting)
