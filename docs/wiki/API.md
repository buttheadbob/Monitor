# API

Other plugins can read Monitor's data and ask for runs. This page is for plugin developers.

> **Today:** this works for Quasar plugins, and for every Magnetar server plugin, including one MagnetarHub builds, because a server plugin only sends JSON. A Quasar plugin that QuasarHub builds can't reference the API yet, because the hub builds from your repository alone. See "Not solved yet" below.

## The ways in

| API | For | Reaches | Get it from |
|---|---|---|---|
| `IMonitorApi` | Quasar plugins | Every server that Quasar has data for, connected or not | Quasar's services (dependency injection) |
| Monitor's topics | Server plugins on Magnetar | Only the server it runs on | PluginSdk's plugin message channel, with JSON in and out |
| `IMonitorServerApi` | Torch plugins (Torch is not supported) | Only the server it runs on | `MonitorServerApi.Current` |

All lead to the same tools for one server, `IMonitorTools`, with the same replies. A Quasar plugin gets them with `For(server)`. A Magnetar server plugin asks for each tool by its topic. See [Server plugins on Magnetar](#server-plugins-on-magnetar).

How far back the data goes:

| | Quasar plugin | Magnetar server plugin |
|---|---|---|
| History | Up to the history setting: 3 days by default, 7 at most | About one hour, which is what the server holds in memory |
| Saved runs | All of them | The latest one |
| Incidents | Yes | No, because Quasar keeps those |

The types are in the `SenX.Monitor.Api` project. It targets netstandard2.0, so Legacy servers can load it. A Magnetar server plugin doesn't reference it: it copies the records it needs. Times are UTC, and values are in milliseconds.

## Versions

| Version | `IMonitorApi` | `IMonitorServerApi` | Adds |
|---|---|---|---|
| 1 | 1 | 1 | The first API |
| 2 | 2 | 1 | `ChartImageAsync`, and `LostSites` on runs |
| 3 | 3 | 2 | `MonitorEventKind.JoinHitch` |
| 4 | 4 | 3 | `MonitorThread`, `MonitorThreads.Of`, `Thread` on rows, `MonitorEventKind.ThreadJump`, `MainWaitMs` and `ParallelWorkerMs` on runs |
| 5 | 5 | - | `NotRunningMs` on runs and `AllocKb` on rows. Both are null when their [Advanced](Advanced) setting was off. No build reports `IMonitorServerApi` 4: it goes from 3 to 5 with version 6. |
| 6 | 5 | 5 | Magnetar server plugins use Monitor's topics on PluginSdk's message channel. Monitor no longer loads its API assembly for other plugins on Magnetar, so **`MonitorServerApi.Current` is always null on Magnetar**: a Magnetar plugin that used it must move to the topics. `Current` is for Torch plugins. Adds `MonitorTopics`, `MonitorMessageReply<T>`, the request records and `MonitorServerApi.Unregister`. No type or member was removed, and Quasar plugins are unchanged. |

- Check `Version` before you use anything newer than version 1. Calling something the installed Monitor does not have throws `MissingMethodException`.
- No type or member is ever removed or changed. A breaking change to the types would be a new interface beside the old one. Two things behave differently from before: version 6 on Magnetar, in the table above, and `MonitorServerApi.Register` on every host, which keeps the first Monitor registered and ignores a second, where it used to take the last.
- The assembly version stays 1.0.0.0, so a plugin built against a newer API still loads with an older Monitor.
- A test pins every public member, in `tests/SenX.Monitor.Ui.Tests/PublicApi.approved.txt`.
- New enum values can appear. Treat an event kind you do not know as information.

## Reference the project

Monitor is open source. Link to its project, and do not ship the DLL:

```xml
<ProjectReference Include="..\Monitor\src\SenX.Monitor.Api\SenX.Monitor.Api.csproj" Private="false" ExcludeAssets="runtime" />
```

Monitor brings the only copy. Quasar loads every plugin into one context and finds assemblies by name in every enabled plugin's folder. A copy in your plugin's folder could load instead of Monitor's, and an old copy could break Monitor.

A Magnetar server plugin references nothing of Monitor's. Put Monitor's id `f58cf508-46b1-4964-9836-fd42429adbe0` in your manifest's `DependencyIds`, so Monitor is turned on with your plugin.

**Not solved yet:** QuasarHub builds a plugin from its own repository, where `..\Monitor` does not exist, so a Quasar plugin published through the hub cannot compile against this project yet. This works today for a Quasar plugin you build yourself.

## Monitor might not be there

Monitor can be missing or turned off. Check first, by name only, and keep all code that names Monitor's types in methods or classes that run only after the check. The examples below show how.

## Rules

- **Permissions are your job.** The API cannot see who asks. On Quasar, check `CanView` before you show anything, and `CanControlServers` before a run, looking inside a method, or an audit. On a server, your command's permission level does this.
- **Say who asked.** Runs, looking inside and audits need `RequestedBy`. It goes in the log and on the saved run.
- **Never wait on a task on the game thread.** Some answers need the game thread, so `.Result` there freezes the server. Use `await`.
- **Events arrive off the game thread.** Do not touch the game in a handler. Keep handlers short. A Magnetar server plugin polls instead of listening.
- **A "no" is a reply, not an exception.** A refused request comes back with `State = Refused`, a `Message`, and `RetryAfter` when it is known. An exception means you cancelled.
- **Runs are limited.** Plugins get one run a minute on a server, counted from the end of the last run of any kind. The longest run is 600 seconds. Cancelling only stops your wait: the run finishes and is saved.

## IMonitorApi (Quasar plugins)

| Member | Gives |
|---|---|
| `int Version` | The API version. See [Versions](#versions). |
| `IReadOnlyList<MonitorServerInfo> Servers()` | Every server with data: `Id`, `Name`, `Cluster`, `Connected` and `LastSeen`. A server's `Id` stays the same when a cluster node is replaced. |
| `IMonitorTools For(string server)` | That server's tools. Everything that reads history works for a server that is not connected. |
| `MonitorLatest? Latest(string server)` | The same as the tool of that name. |
| `IReadOnlyList<MonitorSavedRun> SavedRuns(string server)` | Finished runs, newest first. |
| `void KeepFresh(string server)` | One-second collection for a few seconds. Call it again to keep going. |
| `Task<MonitorReply> RequestAsync(MonitorRequest, CancellationToken)` | One request for lists of costs. See [One request, one reply](#one-request-one-reply). |
| `event Action<MonitorRunFinished> RunFinished` | A run finished, on any server. |
| `event Action<MonitorEvent> EventRecorded` | An event was recorded, on any server. |
| `event Action<MonitorIncident> IncidentChanged` | Lag began or ended, on any server. `MonitorIncident` has `Server`, `Id`, `Opened`, `Closed` (null while it goes on), `Reason` and `LowestSim`. `Reason` is text for people, not a code: it is "Lag noticed" until the evidence arrives. |

None of these reach a game server. Only a run, looking inside, an audit and the patch list do.

## Server plugins on Magnetar

Monitor answers on PluginSdk's plugin message channel (`PluginSdk.Clustering`), on standalone servers and in clusters, with one topic per tool. Send a request to Monitor's plugin id, `f58cf508-46b1-4964-9836-fd42429adbe0`, on your own node, with `PluginCluster.Current.RequestAsync`, and read the JSON that comes back:

This is a fragment. It needs `using PluginSdk.Clustering;` and `using System.Text;`, and `channel` is null when there are no plugin services, so check it before using it.

```csharp
IPluginClusterProvider? channel = PluginCluster.Current;   // null: no plugin services, so no Monitor either
NodeContext node = channel.Context;
PluginResult result = await channel.RequestAsync(
    "f58cf508-46b1-4964-9836-fd42429adbe0",                // Monitor's plugin id
    new PluginTarget { Kind = PluginTargetKind.Node, Node = node.Node, Incarnation = node.Incarnation },
    "latest",                                               // the topic
    Encoding.UTF8.GetBytes("{}"),                           // the request, as JSON
    Guid.NewGuid(),
    TimeSpan.FromSeconds(30),                               // the channel's longest wait
    cancellationToken);
// Success: result.Payload holds the reply. Unsupported: Monitor is not installed.
```

- **Every reply** is a `MonitorMessageReply<T>`: `Version`, `Ok`, `Pending`, `Error` and `Result`. `Ok` false means Monitor could not answer, and `Error` says why, for example a request that is not JSON or a reply over the channel's 64 KB. A refused run is a normal answer inside `Result`.
- **The JSON** has the property names of the records in `SenX.Monitor.Api`. Enum values go as names, such as `"Grids"`, and times are UTC. Copy the records you need into your plugin, or read the JSON your own way. The request records are in `MonitorMessages.cs`.
- **Pending:** the channel waits 30 seconds at most. A run, looking inside or an audit that takes longer than 25 seconds answers `Pending` true and goes on. A run's result follows on `saved-run` and `runs-finished`. For looking inside or an audit, ask again with the same `RequestedBy` and methods: you get `Pending` while it runs, then its result once. A finished one waits 2 minutes to be asked for. After that, or after its result was given, the same ask starts a new one. `!lagnotes inside` in the [example below](#example-a-magnetar-server-plugin) does this.
- **Events are polled.** `runs-finished` takes the cursor from its last answer and gives the runs that finished since. Monitor keeps the last 32, and `Missed` says when you fell behind. Poll `events` and `samples` by time the same way. Incidents are Quasar's, so there are none here.
- **Threads:** Monitor moves each answer off the game thread at once, so asking costs no frame. Never wait for a reply on the game thread.
- Before the game is ready, and after Monitor shuts itself down, every topic answers `Ok` false.

| Topic | Request | `Result` |
|---|---|---|
| `latest` | nothing | `MonitorLatest`, or null before the first data |
| `status` | nothing | `MonitorStatus` |
| `request` | `MonitorRequest` | `MonitorReply`. A run can come back pending |
| `players` | nothing | list of `MonitorPlayerNow` |
| `factions` | nothing | list of `MonitorFactionNow` |
| `top` | `MonitorTopRequest` (`List`, `Count` 1 to 50) | list of `MonitorRow` |
| `samples` | `MonitorSamplesRequest` (`From`, `To`, `Lists`, `Top`) | list of `MonitorSample` |
| `history` | `MonitorRange` (`From`, `To`) | `MonitorHistory` |
| `costs` | `MonitorCostsRequest` (`From`, `To`, `Lists`) | `MonitorReply` |
| `cost-history` | `MonitorCostHistoryRequest` (`List`, `Name` or `Id`, `From`, `To`) | list of `MonitorCostPoint` |
| `chart-image` | `MonitorChartRequest` | always null on Magnetar |
| `events` | `MonitorRange` | list of `MonitorEvent`, newest first |
| `compare` | `MonitorCompareRequest` (`Before`, `After`, `Lists`) | `MonitorComparison` |
| `measure` | `MonitorRunOptions` | `MonitorReply`, or pending while it runs |
| `current-run` | nothing | `MonitorRunProgress`, or null |
| `saved-runs` | nothing | list of `MonitorSavedRun` (only the latest on Magnetar) |
| `saved-run` | `MonitorSavedRunRequest` (`Id` or null for the newest, `Lists`) | `MonitorReply` |
| `incidents` | nothing | an empty list on Magnetar |
| `find-methods` | `MonitorFindMethodsRequest` (`Text`) | list of `MonitorMethod` |
| `look-inside` | `MonitorLookInsideRequest` (`MethodId`, `Seconds`, `RequestedBy`) | `MonitorInside`, or pending |
| `patches` | nothing | list of `MonitorPatchedMethod` |
| `audit` | `MonitorAuditRequest` (`Methods`, `Seconds`, `RequestedBy`) | `MonitorAudit`, or pending |
| `runs-finished` | `MonitorRunsFinishedRequest` (`After`, a cursor) | `MonitorRunsFinished` (`Cursor`, `Runs`, `Missed`) |

How far back the data goes on Magnetar is in the table at the top. On Torch, `MonitorServerApi.Current` gives the typed tools, `IMonitorServerApi`. It is null until the game is ready, so read it each time. Only Monitor calls `MonitorServerApi.Register` and `Unregister`: the first Monitor registered stays until it unregisters itself.

## The tools (IMonitorTools)

### Live

`Latest()` and `Status()` do not wait, so you can call them as often as you like, on any thread. The one exception is the first `Status()` for a server that hasn't sent anything since Quasar started, which has to look it up. On Magnetar, `PlayersAsync`, `FactionsAsync` and `TopAsync` take names from the game, in small batches, and remember them for a minute.

| Member | Gives |
|---|---|
| `string Server` | Which server these tools are for. |
| `MonitorLatest? Latest()` | The latest second: `Frame` (sim speed, average and worst frame, free time), `FrameP99`, `PartsMs` (what the frame went on), `Network` and `World`. Null before the first data. |
| `MonitorStatus Status()` | `Connected`, `Started`, `LastData`, `RunGoing`, `LagSince` and `HistoryReach`. |
| `Task<IReadOnlyList<MonitorPlayerNow>> PlayersAsync(ct)` | Who is online, with ping and traffic, from the last census. |
| `Task<IReadOnlyList<MonitorFactionNow>> FactionsAsync(ct)` | Each faction's size, from the last census. |
| `Task<IReadOnlyList<MonitorRow>> TopAsync(list, count, ct)` | The costliest rows of one list, from the latest background total. |

`World` comes from the census, which takes about 30 seconds to come round. On Quasar, frame figures can be 30 seconds old too, unless you call `KeepFresh`.

### History

These read what has already been collected. They cost the game server nothing.

| Member | Gives |
|---|---|
| `SamplesAsync(from, to, lists, top, ct)` | Background totals across a range, oldest first, each with the server's figures from that moment. |
| `HistoryAsync(from, to, ct)` | Timings, world figures and events across a range, without lists. |
| `CostsAsync(from, to, lists, ct)` | What cost time across a range, as one total. The same as a `History` request. |
| `CostHistoryAsync(list, id, from, to, ct)` | One row of a list over time, by its id. |
| `CostHistoryAsync(list, name, from, to, ct)` | The same by name, for rows without an id. Two grids with one name both come back. |
| `EventsAsync(from, to, ct)` | Saves, restarts, changes, lag, runs, join hitches and thread changes across a range. |
| `CompareAsync(before, after, lists, ct)` | Two ranges side by side, for example before and after a change. |
| `ChartImageAsync(chart, from, to, width, height, ct)` | One chart as PNG bytes (version 2 and up). Null on a Magnetar server plugin, and when there is nothing to draw. Sizes from 320 x 200 to 1920 x 1080. |

Samples: every 30 seconds Monitor adds up the background measurements, and it keeps one as a sample every 2 minutes, or every minute while sim speed is below 0.7 and for 5 minutes after. A run leaves a gap, and a server with detail off keeps none.

### Runs

| Member | Gives |
|---|---|
| `MeasureAsync(MonitorRunOptions, ct)` | Measures now, with every call timed, and answers when done. This costs the server while it runs. |
| `CurrentRun()` | The run going now, who asked, and how long is left. |
| `SavedRunsAsync(ct)` | Finished runs, newest first, including lag trip runs. |
| `SavedRunAsync(id, lists, ct)` | A finished run by id, or the newest when `id` is null. |

`MonitorRunOptions` has `Seconds`, `Lists`, `RequestedBy`, and the filters `GridId`, `Player`, `Faction` and `BlockType`, which work as in chat.

### Going deeper

Only `LookInsideAsync` and `AuditAsync` rebuild methods on the running server. One of those goes at a time, each ends by itself, each runs for at most 120 seconds, and plugins get one a minute. The other calls here only read.

| Member | Gives |
|---|---|
| `IncidentsAsync(ct)` | Lag noticed in the history kept, newest first. Empty on a Magnetar server plugin. |
| `FindMethodsAsync(text, ct)` | Methods that can be looked inside, by part of their name. Searches are 10 seconds apart. |
| `LookInsideAsync(methodId, seconds, requestedBy, ct)` | Times what a method calls, like `!monitor drill`. |
| `PatchesAsync(ct)` | Which methods other plugins patched, and how. |
| `AuditAsync(methods, seconds, requestedBy, ct)` | Splits up to 8 patched methods into plugin prefixes, the original and plugin postfixes. |

### Events

| Event | When |
|---|---|
| `SampleRecorded` | A sample was kept, with every list and 20 rows. On the tools only. |
| `RunFinished` | A run finished, whoever started it, a lag trip included. A player's `!monitor test` is not one. |
| `EventRecorded` | A save, lag, a run starting, detail changing, a join hitch or a thread change. Through Quasar or on Torch, also a restart or a plugin or mod change. |
| `IncidentChanged` | Lag began or ended. Never raised on a Magnetar server plugin. |

Events come on Monitor's own queue, one at a time. A handler that throws is logged, and the next one still runs. If the queue fills, the oldest are dropped, so do not count on hearing every one.

`MonitorEventKind` values: `Save`, `Restart`, `Change`, `Lag`, `Measuring`, `JoinHitch` (version 3) and `ThreadJump` (version 4). `JoinHitch` and `ThreadJump` are never alerts. A `ThreadJump` text can show `#` and an id when the name is not known yet.

## One request, one reply

`RequestAsync` asks for lists of costs, and every source gives the same reply shape. `MeasureAsync`, `CostsAsync` and `SavedRunAsync` do the same by name.

| `MonitorRequest` field | Meaning |
|---|---|
| `Server` | The server's id. Ignored on a Magnetar or Torch server plugin, which only answers about its own server. |
| `Source` | `Run` (measure now), `History` (a past range) or `SavedRun` (a finished run). |
| `Lists` | Which lists come back. Empty means all of them. |
| `Seconds`, `GridId`, `Player`, `Faction`, `BlockType`, `RequestedBy` | For a run. |
| `From`, `To` | For history. |
| `RunId` | For a saved run. Null means the newest. |

The lists: `Grids`, `BlockTypes`, `BlockDefinitions`, `Players`, `Factions`, `Scripts`, `SessionComponents`, `GameLogic`, `Callbacks`, `EntityTypes`, `Mods`, `Rpcs`, `RpcsSent` and `Clusters`.

| `MonitorReply` field | Meaning |
|---|---|
| `State` | `Finished`, `Refused` or `Failed`. |
| `Message`, `RetryAfter` | Why it was refused or failed, and when to try again. |
| `Source`, `From`, `To` | What answered, and the exact time range. |
| `Accuracy` | `EveryCall` for a run. `Background` for history, which is good for trends but not for naming a lag cause. |
| `Frame`, `PartsMs` | Sim speed and frame times, and what the frame went on. |
| `Run` | For a run: `Seconds`, `Frames`, `TimingMsPerFrame`, `Coverage`, `EndedEarly`, `LostSites`, `MainWaitMs`, `ParallelWorkerMs`, `NotRunningMs` (version 5, null when [Not running](Advanced#not-running) was off), `RequestedBy`, `RunId`. |
| `Lists` | One entry per list asked for: `List`, `Available`, `Why` (when not available), `PerFrame` and `Rows`. |
| `SlowCalls` | The slowest single calls. |
| `Timeline`, `World`, `Events` | For history: timings, world figures and events across the range. |

Every `MonitorRow` has the same fields from every source:

| Field | Meaning |
|---|---|
| `Name` | The row's name. |
| `Id` | For grids, players, factions and scripts, whose ids outlast a restart. Null for other rows. |
| `MainMs`, `WorkerMs` | Game thread and worker time, in ms per frame. |
| `PeakMs` | The slowest single call. |
| `CallsPerFrame` | Calls per frame. For `RpcsSent`, events per frame. |
| `Thread` | `Main`, `Worker`, `Mixed`, or `Unknown` for no time and for clusters (version 4). `MonitorThreads.Of(main, worker)` is the rule: a side under 5% does not count. |
| `SeenShare` | For history: the share of background totals the row appeared in. 0.1 means it was in the top a tenth of the time. Always 1 for a run. |
| `Blocks`, `Grids` | Size, on grids, players and factions. |
| `BytesPerSecond` | For `RpcsSent`. |
| `SizeKm`, `Members` | For clusters. |
| `AllocKb` | KB allocated per frame, when the [Who allocates](Advanced#who-allocates) setting was on. Null when it was off, and for clusters and traffic (version 5). |

Good to know:

- Clusters are not in history. That list comes back with `Available = false` and a reason.
- A run has the top 20 of each list. History has the top 20, or 40 for mods.
- A cluster's time is not per frame: `PerFrame` is false on that list.
- Requests share a run: two plugins asking for different lists get one run, as long as it has no filter.

## Example: a Magnetar server plugin

This is `samples/ServerApiConsumer` in the source. Four admin commands: `!lagnotes sim` answers with the latest figures, `!lagnotes grids` measures for 10 seconds, then lists the costliest grids, `!lagnotes status` says how Monitor stands, and `!lagnotes inside NAME` looks inside a method, which you run twice: once to start it, and again for the result. A poll hears of every finished run. It references nothing of Monitor's, so a hub can build it, and it still loads and answers when Monitor is not installed.

Project file (the paths to the game and to Magnetar's `PluginSdk.dll` are your own):

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    A Magnetar server plugin that reads Monitor through PluginSdk's plugin message channel. It references nothing of
    Monitor's: it sends JSON to Monitor's topics and reads the JSON back into its own copies of Monitor's records, so it
    builds from its own repository alone and still loads when Monitor isn't installed.
  -->
  <PropertyGroup>
    <TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('Windows'))">net48;net10.0</TargetFrameworks>
    <TargetFramework Condition="!$([MSBuild]::IsOSPlatform('Windows'))">net10.0</TargetFramework>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>LagNotes</AssemblyName>
    <RootNamespace>LagNotes</RootNamespace>
    <IsPackable>false</IsPackable>
    <Platforms>x64</Platforms>
    <PlatformTarget>x64</PlatformTarget>
  </PropertyGroup>

  <!-- All of these come with the server, so none are copied. -->
  <ItemGroup>
    <Reference Include="Sandbox.Game" HintPath="$(DS64)\Sandbox.Game.dll" Private="False" />
    <Reference Include="VRage" HintPath="$(DS64)\VRage.dll" Private="False" />
    <Reference Include="VRage.Game" HintPath="$(DS64)\VRage.Game.dll" Private="False" />
    <Reference Include="VRage.Library" HintPath="$(DS64)\VRage.Library.dll" Private="False" />
    <Reference Include="VRage.Math" HintPath="$(DS64)\VRage.Math.dll" Private="False" />
    <Reference Include="Newtonsoft.Json" HintPath="$(DS64)\Newtonsoft.Json.dll" Private="False" />
    <Reference Include="PluginSdk" HintPath="$(MagnetarBin)/PluginSdk.dll" Private="False" />
  </ItemGroup>

</Project>
```

`MonitorChannel.cs`: asking Monitor.

```csharp
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using PluginSdk.Clustering;

namespace LagNotes;

/// <summary>
/// Asks Monitor on this server through PluginSdk's plugin message channel: JSON to one of Monitor's topics, JSON back.
/// Nothing of Monitor's is loaded, so this works, and says so, when Monitor isn't installed.
/// </summary>
internal static class MonitorChannel
{
    /// <summary>Monitor's plugin id, the one in its MagnetarHub manifest. The channel addresses plugins by it.</summary>
    public const string MonitorId = "f58cf508-46b1-4964-9836-fd42429adbe0";

    // The channel waits 30 seconds at most. Monitor answers a longer run as pending, and the result follows.
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerSettings s_json = new()
    {
        Converters = { new StringEnumConverter() },
        DateTimeZoneHandling = DateTimeZoneHandling.Utc,
    };

    /// <summary>
    /// Monitor's reply to one topic. When Monitor isn't there or didn't answer, the reply has <c>Ok</c> false and says why,
    /// so callers only ever look at one shape.
    /// </summary>
    public static Task<MonitorMessageReply<T>> AskAsync<T>(string topic, object? request, CancellationToken cancellationToken) =>
        AskAsync<T>(PluginCluster.Current, topic, request, cancellationToken);

    /// <summary>The same, on a channel of your choosing, such as PluginSdk's standalone one in a test.</summary>
    internal static async Task<MonitorMessageReply<T>> AskAsync<T>(IPluginClusterProvider? channel, string topic, object? request, CancellationToken cancellationToken)
    {
        // A server with no plugin services at all has no Monitor to ask either.
        if (channel == null)
            return Failed<T>("Monitor isn't running on this server.");

        // Monitor runs in this process, so the request goes to this node.
        NodeContext node = channel.Context;
        var here = new PluginTarget { Kind = PluginTargetKind.Node, Node = node.Node, Incarnation = node.Incarnation };
        byte[] payload = Encoding.UTF8.GetBytes(request == null ? "{}" : JsonConvert.SerializeObject(request, s_json));

        PluginResult result = await channel.RequestAsync(MonitorId, here, topic, payload, Guid.NewGuid(), s_timeout, cancellationToken).ConfigureAwait(false);

        return result.Code switch
        {
            PluginResultCode.Success => JsonConvert.DeserializeObject<MonitorMessageReply<T>>(Encoding.UTF8.GetString(result.Payload ?? []), s_json)
                                        ?? Failed<T>("Monitor's reply was empty."),
            PluginResultCode.Unsupported => Failed<T>("Monitor isn't installed on this server, or it's an older version without topics."),
            PluginResultCode.Timeout => Failed<T>("Monitor didn't answer in time."),
            _ => Failed<T>("Monitor couldn't be asked: " + result.Code + "."),
        };
    }

    private static MonitorMessageReply<T> Failed<T>(string error) => new() { Ok = false, Error = error };
}
```

`LagNotesCommands.cs`: the commands.

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PluginSdk.Clustering;
using PluginSdk.Commands;
using Sandbox;
using VRage.Game.ModAPI;

namespace LagNotes;

/// <summary>
/// !lagnotes sim answers with Monitor's latest figures. !lagnotes grids measures for 10 seconds, then lists the
/// costliest grids. !lagnotes status says how Monitor stands. !lagnotes inside looks inside a method, which takes
/// longer than one reply, so it's run twice: once to start it, and again for the result. They all return at once and
/// reply when Monitor has answered, because asking never happens on the game thread.
/// </summary>
[CommandRoot("lagnotes", "Lag notes", "Reads Monitor's numbers")]
public sealed class LagNotesCommands : CommandModule
{
    // Longer than the 25 s Monitor waits before it answers that it's still going, so the first ask always comes back
    // pending, and the second one gets the result Monitor kept.
    internal const int InsideSeconds = 30;

    [Command("sim", "Sim speed and frame time now")]
    [Permission(MyPromoteLevel.Admin)]
    public string Sim()
    {
        _ = ReplyAsync(Context, SimAsync);
        return "Asking Monitor.";
    }

    [Command("grids", "Measures for 10 s, then lists the 5 costliest grids")]
    [Permission(MyPromoteLevel.Admin)]
    public string Grids()
    {
        // Monitor's run log shows who started a run, so it names the admin who asked rather than this plugin.
        string requestedBy = Context.Caller.Name;
        _ = ReplyAsync(Context, () => GridsAsync(requestedBy));
        return "Measuring for 10 s.";
    }

    [Command("status", "Whether Monitor has data, and how far back its history goes")]
    [Permission(MyPromoteLevel.Admin)]
    public string Status()
    {
        _ = ReplyAsync(Context, () => StatusAsync(PluginCluster.Current));
        return "Asking Monitor.";
    }

    [Command("inside", "Looks inside a method for 30 s. Run it again after that for the result")]
    [Permission(MyPromoteLevel.Admin)]
    public string Inside(string method)
    {
        // Monitor keeps the result for whoever asked, by name, so the second run has to come from the same admin.
        string requestedBy = Context.Caller.Name;
        _ = ReplyAsync(Context, () => InsideAsync(PluginCluster.Current, method, requestedBy));
        return "Asking Monitor.";
    }

    private static async Task<string> SimAsync()
    {
        MonitorMessageReply<MonitorLatest> reply = await MonitorChannel.AskAsync<MonitorLatest>("latest", null, CancellationToken.None).ConfigureAwait(false);

        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        if (reply.Result is not { } latest)
            return "Monitor has no numbers yet.";

        return string.Format(CultureInfo.InvariantCulture, "Sim speed {0:0.00}, frame p99 {1:0.0} ms, {2:0.0} ms free.",
            latest.Frame.SimSpeed, latest.FrameP99, latest.Frame.AvailableMs);
    }

    private static async Task<string> GridsAsync(string requestedBy)
    {
        var options = new MonitorRunOptions { Seconds = 10, Lists = ["Grids"], RequestedBy = requestedBy };
        MonitorMessageReply<MonitorReply> reply = await MonitorChannel.AskAsync<MonitorReply>("measure", options, CancellationToken.None).ConfigureAwait(false);

        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        // Ten seconds fit in one reply. A longer run comes back pending, and its result follows on saved-run.
        if (reply.Pending || reply.Result is not { } run)
            return "The run is still going. Its result follows on Monitor's saved-run topic.";

        // A refusal is a normal answer, such as a run already going or the one-a-minute limit.
        if (run.State != "Finished")
        {
            string wait = run.RetryAfter is { } after ? " Try again in " + ((int)after.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s." : string.Empty;
            return run.State + ": " + run.Message + wait;
        }

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "Sim speed {0:0.00}", run.Frame?.SimSpeed ?? 0d).AppendLine();

        foreach (MonitorRow row in run.Lists.Where(list => list.List == "Grids").SelectMany(list => list.Rows).Take(5))
            text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f {1} {2}", row.MainMs, row.Thread, row.Name).AppendLine();

        return text.ToString();
    }

    // The two below take the channel, so a test can ask through PluginSdk's standalone one.
    internal static async Task<string> StatusAsync(IPluginClusterProvider? channel)
    {
        MonitorMessageReply<MonitorStatus> reply = await MonitorChannel.AskAsync<MonitorStatus>(channel, "status", null, CancellationToken.None).ConfigureAwait(false);
        return StatusText(reply, DateTime.UtcNow);
    }

    internal static string StatusText(MonitorMessageReply<MonitorStatus> reply, DateTime now)
    {
        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        if (reply.Result is not { } status)
            return "Monitor sent no status.";

        var text = new StringBuilder();
        text.AppendLine(status.Connected ? "Connected: yes" : "Connected: no");

        if (status.Started is { } started)
            text.Append("Up for ").AppendLine(Span(now - started));
        else
            text.AppendLine("Not up yet");

        if (status.LastData is { } last)
            text.Append("Last data ").Append(Span(now - last)).AppendLine(" ago");
        else
            text.AppendLine("No data yet");

        text.AppendLine(status.RunGoing ? "A run is going" : "No run going");
        text.Append("History reaches back ").AppendLine(Span(status.HistoryReach));
        return text.ToString();
    }

    // Short and plain: "45 s", "12 min", "3 h 05 min", "2 d 4 h".
    private static string Span(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;

        if (span.TotalMinutes < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} s", (int)span.TotalSeconds);

        if (span.TotalHours < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} min", (int)span.TotalMinutes);

        if (span.TotalDays < 1d)
            return string.Format(CultureInfo.InvariantCulture, "{0} h {1:00} min", (int)span.TotalHours, span.Minutes);

        return string.Format(CultureInfo.InvariantCulture, "{0} d {1} h", (int)span.TotalDays, span.Hours);
    }

    // Monitor only looks inside a method a search has found, so this searches first. A method keeps its id, so running
    // this again with the same name asks the same again, and gets the result Monitor kept.
    internal static async Task<string> InsideAsync(IPluginClusterProvider? channel, string name, string requestedBy)
    {
        var search = new MonitorFindMethodsRequest { Text = name };
        MonitorMessageReply<List<MonitorMethod>> found = await MonitorChannel.AskAsync<List<MonitorMethod>>(channel, "find-methods", search, CancellationToken.None).ConfigureAwait(false);

        if (!found.Ok)
            return found.Error ?? "Monitor couldn't answer.";

        List<MonitorMethod> methods = found.Result ?? [];

        if (Pick(methods, name) is not { } method)
            return NotPickedText(methods, name);

        var request = new MonitorLookInsideRequest { MethodId = method.Id, Seconds = InsideSeconds, RequestedBy = requestedBy };
        MonitorMessageReply<MonitorInside> reply = await MonitorChannel.AskAsync<MonitorInside>(channel, "look-inside", request, CancellationToken.None).ConfigureAwait(false);

        return InsideText(reply, method.Name);
    }

    // Part of a name can match several methods. The one whose name is exactly what was typed wins, then the only one.
    internal static MonitorMethod? Pick(List<MonitorMethod> methods, string name) =>
        methods.Find(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? (methods.Count == 1 ? methods[0] : null);

    internal static string NotPickedText(List<MonitorMethod> methods, string name)
    {
        if (methods.Count == 0)
            return "Monitor has no method called " + name + " to look inside.";

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0} methods match {1}. Run one of these:", methods.Count, name).AppendLine();

        foreach (MonitorMethod method in methods.Take(5))
            text.Append("!lagnotes inside ").AppendLine(method.Name);

        return text.ToString();
    }

    internal static string InsideText(MonitorMessageReply<MonitorInside> reply, string method)
    {
        if (!reply.Ok)
            return reply.Error ?? "Monitor couldn't answer.";

        // Still going, the first time and every time until it's done. Monitor keeps the result for 2 minutes after.
        if (reply.Pending)
        {
            var going = new StringBuilder();
            going.AppendFormat(CultureInfo.InvariantCulture, "Monitor is looking inside {0} for {1} s.", method, InsideSeconds).AppendLine();
            going.AppendFormat(CultureInfo.InvariantCulture, "Run !lagnotes inside {0} again after that for the result.", method).AppendLine();
            return going.ToString();
        }

        if (reply.Result is not { } inside)
            return "Monitor sent no result.";

        // A refusal is a normal answer, such as another look inside going or the one-a-minute limit.
        if (inside.State != "Finished")
            return inside.State + ": " + inside.Message;

        var text = new StringBuilder();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0} ({1}) over {2} s", inside.Method, inside.Owner, inside.Seconds).AppendLine();
        text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f, {1:0.00} ms/f of it its own", inside.MainMs, inside.SelfMs).AppendLine();

        foreach (MonitorRow row in inside.Rows.OrderByDescending(row => row.MainMs).Take(5))
            text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms/f {1} {2}", row.MainMs, row.Thread, row.Name).AppendLine();

        return text.ToString();
    }

    // Replies go out on the game thread, and nothing waits for Monitor there. Nobody waits for this either, so every
    // failure is caught here and the admin always gets a reply.
    private static async Task ReplyAsync(CommandContext context, Func<Task<string>> ask)
    {
        string text;

        try
        {
            text = await Task.Run(ask).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The whole error goes to the log, and the admin gets a short reply.
            Console.WriteLine(exception);
            text = "Asking Monitor failed. The server log says why.";
        }

        MySandboxGame.Static.Invoke(() => context.Respond(text), "LagNotes");
    }
}
```

`MonitorRecords.cs` copies the parts of Monitor's records the plugin reads, and `LagNotesPlugin.cs` registers the commands and polls `runs-finished` every 10 seconds, writing `Monitor finished run ID` to the server log for each run that finished. Both are in the sample.

What `!lagnotes grids` replies, with made-up names:

```text
Measuring for 10 s.
Sim speed 0.97
3.20 ms/f Mixed Iron Hauler
1.75 ms/f Main Outpost Kappa
0.06 ms/f Mixed Drill Rig 7
```

If another run happened less than a minute ago, the reply starts with `Refused:` and says when to try again. Without Monitor, it says "Monitor isn't installed on this server".

What `!lagnotes status` replies:

```text
Asking Monitor.
Connected: yes
Up for 2 h 05 min
Last data 1 s ago
No run going
History reaches back 1 h 00 min
```

`!lagnotes inside` looks for 30 seconds, longer than Monitor waits before it answers that it's still going, so the first run of it shows the pending reply:

```text
Asking Monitor.
Monitor is looking inside MyCubeGrid.UpdateAfterSimulation for 30 s.
Run !lagnotes inside MyCubeGrid.UpdateAfterSimulation again after that for the result.
```

Run it again while it's going and the reply is the same. Run it again after that, as the same admin, and Monitor gives the result it kept, with made-up times:

```text
Asking Monitor.
MyCubeGrid.UpdateAfterSimulation (Game) over 30 s
3.10 ms/f, 0.40 ms/f of it its own
1.60 ms/f Main MyGridConveyorSystem.UpdateAfterSimulation
0.70 ms/f Main MyCubeGrid.UpdatePhysicsShape
```

Monitor keeps the result for 2 minutes after it finishes, and gives it once. After that, running it again starts a new look inside, which plugins get once a minute: "Refused: Plugins can only do this once a minute. Try again in 40 s." Part of a name that matches several methods lists them to pick from. Monitor finds plugin updates, session components, methods other plugins patched, and anything it has already timed.

## Example: a Quasar plugin

This is `samples/ApiConsumer` in the source. It adds a page that lists every server with its sim speed, and two buttons: the grids of the last hour (history, free) and the grids measured now (a run, which needs `CanControlServers`). It works with and without Monitor.

`ApiConsumer.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk.Razor">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>ApiConsumer</AssemblyName>
    <RootNamespace>ApiConsumer</RootNamespace>
    <IsPackable>false</IsPackable>
    <QuasarPluginAbstractionsProject Condition="'$(QuasarPluginAbstractionsProject)' == ''">../../../quasar/Quasar.Plugin.Abstractions/Quasar.Plugin.Abstractions.csproj</QuasarPluginAbstractionsProject>
  </PropertyGroup>

  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />

    <!--
      Compile against the API and don't ship it: Monitor brings the one copy. A real plugin links
      to this project the same way, from its own copy of this repository.
    -->
    <ProjectReference Include="..\..\src\SenX.Monitor.Api\SenX.Monitor.Api.csproj" Private="false" ExcludeAssets="runtime" />
  </ItemGroup>

  <!-- Quasar's own build passes the assembly. A local build uses a quasar checkout next to this repository. -->
  <ItemGroup Condition="'$(QuasarPluginAbstractionsAssembly)' != '' and Exists('$(QuasarPluginAbstractionsAssembly)')">
    <Reference Include="Quasar.Plugin.Abstractions">
      <HintPath>$(QuasarPluginAbstractionsAssembly)</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>

  <ItemGroup Condition="('$(QuasarPluginAbstractionsAssembly)' == '' or !Exists('$(QuasarPluginAbstractionsAssembly)')) and Exists('$(QuasarPluginAbstractionsProject)')">
    <ProjectReference Include="$(QuasarPluginAbstractionsProject)" Private="false" />
  </ItemGroup>

</Project>
```

`quasar-plugin.json`:

```json
{
  "id": "senx.monitor.sample",
  "displayName": "Monitor API sample",
  "version": "0.1.0",
  "entryAssembly": "ApiConsumer.dll",
  "entryType": "ApiConsumer.ApiConsumerPlugin",
  "projectPath": "samples/ApiConsumer/ApiConsumer.csproj"
}
```

`ApiConsumerPlugin.cs`: the plugin and its menu entry.

```csharp
using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Extensions;
using Quasar.Plugin.Abstractions.Navigation;
using Quasar.Plugin.Abstractions.Security;

namespace ApiConsumer;

/// <summary>
/// A small plugin that uses Monitor's public API, to prove it through a real Quasar host, with Monitor
/// both installed and not. It's also the example docs/PublicApi.md points to.
/// </summary>
public sealed class ApiConsumerPlugin : IQuasarPlugin
{
    public string Id => "senx.monitor.sample";

    public string DisplayName => "Monitor API sample";

    public void ConfigureServices(IServiceCollection services, QuasarPluginContext context)
    {
    }

    public void ConfigureEndpoints(IEndpointRouteBuilder endpoints, QuasarPluginContext context)
    {
    }

    public IEnumerable<Assembly> GetRazorAssemblies()
    {
        yield return typeof(ApiConsumerPlugin).Assembly;
    }

    public IEnumerable<QuasarNavItem> GetNavItems()
    {
        yield return new QuasarNavItem("Monitor API sample", "/monitor-api-sample", string.Empty, QuasarNavZones.Tools, 900, QuasarPolicyNames.CanView);
    }

    public IEnumerable<QuasarExtensionContribution> GetExtensions() => [];
}
```

`SamplePage.razor`: the page. It names no Monitor type, so it loads when Monitor is missing.

```razor
@page "/monitor-api-sample"
@using System.Runtime.CompilerServices
@using Microsoft.AspNetCore.Authorization
@using Microsoft.AspNetCore.Components
@using Quasar.Plugin.Abstractions.Security
@attribute [Authorize(Policy = QuasarPolicyNames.CanView)]
@inject IServiceProvider Services

@* Nothing on this page names a Monitor type, so it still loads when Monitor isn't installed. *@

@if (_panel == null)
{
    <p>Monitor isn't installed, so there's nothing to show.</p>
}
else
{
    <DynamicComponent Type="@_panel" />
}

@code {
    private const string ApiType = "SenX.Monitor.Api.IMonitorApi, SenX.Monitor.Api";

    private Type? _panel;

    protected override void OnInitialized()
    {
        // Null when Monitor is missing or disabled, because no folder Quasar looks in has the file.
        Type? api = Type.GetType(ApiType, throwOnError: false);

        if (api != null && Services.GetService(api) != null)
            _panel = Panel();
    }

    // Kept apart, so the runtime only loads Monitor's types once it's known they're there.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Type Panel() => typeof(MonitorPanel);
}
```

`MonitorPanel.razor`: everything that uses Monitor. It is only created after the check.

```razor
@using System.Globalization
@using Microsoft.AspNetCore.Authorization
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Authorization
@using Microsoft.AspNetCore.Components.Web
@using Quasar.Plugin.Abstractions.Security
@using SenX.Monitor.Api
@inject IMonitorApi Monitor
@inject IAuthorizationService Authorization
@inject AuthenticationStateProvider Authentication

<h1>Monitor API sample</h1>

<ul>
    @foreach (MonitorServerInfo server in Monitor.Servers())
    {
        <li>
            @server.Name: sim @(Monitor.Latest(server.Id)?.Frame.SimSpeed.ToString("0.00", CultureInfo.InvariantCulture) ?? "not collected yet")
            <button type="button" @onclick="() => HistoryAsync(server.Id)">Grids, last hour</button>
            <button type="button" @onclick="() => RunAsync(server.Id)">Grids, measure now</button>
        </li>
    }
</ul>

@if (_reply is { } reply)
{
    <p>@reply.State, @reply.Accuracy, @reply.Message</p>

    @foreach (MonitorListReply list in reply.Lists)
    {
        <h2>@list.List @(list.Available ? null : "(" + list.Why + ")")</h2>
        <ul>
            @foreach (MonitorRow row in list.Rows)
            {
                <li>@row.Name: @((row.MainMs + row.WorkerMs).ToString("0.00", CultureInfo.InvariantCulture)) ms/f</li>
            }
        </ul>
    }
}

@code {
    private MonitorReply? _reply;

    // The same reply shape from both, so showing it doesn't care which this was.
    private async Task HistoryAsync(string server) => _reply = await Monitor.RequestAsync(
        new MonitorRequest
        {
            Server = server,
            Source = MonitorSource.History,
            Lists = [MonitorList.Grids],
            From = DateTime.UtcNow.AddHours(-1),
            To = DateTime.UtcNow,
        },
        CancellationToken.None);

    private async Task RunAsync(string server)
    {
        // The API can't see who's asking, so checking is this plugin's job.
        AuthenticationState state = await Authentication.GetAuthenticationStateAsync();
        if (!(await Authorization.AuthorizeAsync(state.User, QuasarPolicyNames.CanControlServers)).Succeeded)
            return;

        _reply = await Monitor.RequestAsync(
            new MonitorRequest
            {
                Server = server,
                Source = MonitorSource.Run,
                Lists = [MonitorList.Grids],
                Seconds = 10,
                RequestedBy = "Monitor API sample, for " + state.User.Identity?.Name,
            },
            CancellationToken.None);
    }
}
```

Do not ask for Monitor's services in `ConfigureServices`. Plugins register in no fixed order, and services exist only after all of them have finished.

### Listening to events in a Quasar plugin

`IMonitorApi` raises events for every server. Subscribe once, for example in a component that lives as long as your page, or in your own singleton service that you create after the check above:

```csharp
Monitor.IncidentChanged += incident =>
{
    // Off the request thread, on Monitor's queue. Hand real work off.
    string state = incident.Closed == null ? "began" : "ended";
    Console.WriteLine($"Lag on {incident.Server} {state}: {incident.Reason}, lowest sim {incident.LowestSim:0.00}");
};
```

Remove your handler again when your component or service is disposed.

## More

The full technical notes are in [docs/PublicApi.md](https://github.com/buttheadbob/Monitor/blob/main/docs/PublicApi.md) in the source.
