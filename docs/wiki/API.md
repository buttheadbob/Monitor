# API

**In short:** your plugin can read what Monitor has measured, and ask it to measure. This page helps you pick the right way in, gives you a small example for each, and then lists every call, record and reply.

This page is for people who write plugins. If you run a server and don't write code, you don't need it.

## On this page

- [What you can do with it](#what-you-can-do-with-it)
- [Which way in is yours](#which-way-in-is-yours)
- [Smallest example: a Magnetar server plugin](#smallest-example-a-magnetar-server-plugin)
- [Smallest example: a Quasar plugin](#smallest-example-a-quasar-plugin)
- [Rules that keep the server safe](#rules)
- [How to reference it](#reference-the-project)
- [Versions](#versions)
- [IMonitorApi, for Quasar plugins](#imonitorapi-quasar-plugins)
- [Topics, for Magnetar server plugins](#server-plugins-on-magnetar)
- [The tools: every method](#the-tools-imonitortools)
- [Requests and replies](#one-request-one-reply)
- [Every other record](#every-other-record)
- [Errors and refusals](#errors-and-refusals)
- [Limits](#limits)
- [Clusters](#clusters)
- [Full example: a Magnetar server plugin](#example-a-magnetar-server-plugin)
- [Full example: a Quasar plugin](#example-a-quasar-plugin)

## What you can do with it

| You want to | Use | What it costs the game server |
|---|---|---|
| Show sim speed, memory or player count | `Latest()` | Nothing |
| List who is online, with ping and traffic | `PlayersAsync` | Nothing through Quasar. On the server itself, a little: names are read from the game in small batches |
| Show the costliest grids, players, scripts or mods | `TopAsync` | The same as above |
| Draw the last hours, or put a chart in a message | `HistoryAsync`, `ChartImageAsync` | Nothing |
| Compare before and after a change | `CompareAsync` | Nothing |
| Hear about lag, saves and finished runs | The events, or `runs-finished` | Nothing |
| Measure now, with every call timed | `MeasureAsync` | It costs the server while it runs |
| Find what a method calls | `FindMethodsAsync`, `LookInsideAsync` | The search takes a game [frame](Glossary#frame), and looking inside rebuilds the method while the server runs |
| See what other plugins patched, and what it costs | `PatchesAsync`, `AuditAsync` | The audit rebuilds methods too |

## Which way in is yours

There are two supported APIs. Where your plugin runs decides which one you use.

1. **Your plugin runs inside Quasar** and adds pages or services there: use **`IMonitorApi`**. You get C# types and events, and you can read every server.
2. **Your plugin runs on the game server**, loaded by Magnetar: use **Monitor's topics**. You send a short JSON text and get JSON back. You can read only the server you run on, and you reference nothing of Monitor's.

| API | For | Reaches | Get it from |
|---|---|---|---|
| `IMonitorApi` | Quasar plugins | Every server that Quasar has data for, connected or not | Quasar's services (dependency injection) |
| Monitor's topics | Server plugins on Magnetar | Only the server it runs on | PluginSdk's plugin message channel, with JSON in and out |
| `IMonitorServerApi` | Torch plugins (Torch is not supported) | Only the server it runs on | `MonitorServerApi.Current` |

All lead to the same tools for one server, `IMonitorTools`, with the same replies. A Quasar plugin gets them with `For(server)`. A Magnetar server plugin asks for each tool by its topic.

How far back the data goes:

| | Quasar plugin | Magnetar server plugin |
|---|---|---|
| History | Up to the history setting: 3 days by default, 7 at most | About one hour, which is what the server holds in memory |
| Saved runs | All of them | The latest one |
| Incidents | Yes | No, because Quasar keeps those |
| Chart pictures | Yes | No |

> **Careful:** a Quasar plugin that QuasarHub builds can't reference this API, because the hub builds from your repository alone. It works for a Quasar plugin you build yourself. See [Reference the project](#reference-the-project). A Magnetar server plugin has no such limit, because it only sends JSON.

## Smallest example: a Magnetar server plugin

This asks Monitor for the latest sim speed. It uses the topic `latest`, which costs the server nothing.

```csharp
using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using PluginSdk.Clustering;

internal static class AskMonitor
{
    public static async Task<string> SimSpeedAsync(CancellationToken cancellationToken)
    {
        // Null means there are no plugin services on this server, so there is no Monitor to ask.
        var channel = PluginCluster.Current;

        if (channel == null)
            return "Monitor isn't running on this server.";

        // Monitor runs in the same process, so the request goes to this node.
        var node = channel.Context;
        var here = new PluginTarget { Kind = PluginTargetKind.Node, Node = node.Node, Incarnation = node.Incarnation };

        var result = await channel.RequestAsync(
            "f58cf508-46b1-4964-9836-fd42429adbe0",   // Monitor's plugin id
            here,
            "latest",                                 // the topic
            Encoding.UTF8.GetBytes("{}"),             // the request, as JSON
            Guid.NewGuid(),
            TimeSpan.FromSeconds(30),                 // the channel's longest wait
            cancellationToken).ConfigureAwait(false);

        if (result.Code != PluginResultCode.Success || result.Payload == null)
            return "Monitor couldn't be asked: " + result.Code;

        var reply = JObject.Parse(Encoding.UTF8.GetString(result.Payload));

        if (!(bool)reply["Ok"])
            return "Monitor couldn't answer: " + (string)reply["Error"];

        // Result is null until Monitor has its first data.
        if (!(reply["Result"] is JObject latest))
            return "No data yet.";

        return "Sim speed " + ((double)latest["Frame"]["SimSpeed"]).ToString("0.00", CultureInfo.InvariantCulture);
    }
}
```

What to know:

1. Call it with `await`. Never wait for it with `.Result` on the game thread, because that freezes the server.
2. `Unsupported` as the result code means nobody answers to that id and topic. Monitor is not installed or is too old, the topic is misspelled, or Monitor has another id because it was loaded without its `Monitor.xml`.
3. To ask for something else, change the topic and the JSON. All of them are in [the topics table](#every-topic).
4. The project references `PluginSdk.dll`, which comes with Magnetar, and `Newtonsoft.Json.dll` from the game's `DedicatedServer64` folder. Don't ship either.

A complete plugin with commands is [further down](#example-a-magnetar-server-plugin).

## Smallest example: a Quasar plugin

This lists every server with its latest sim speed.

First, check by name that Monitor is there. This code names no type of Monitor's, so it is safe when Monitor is missing. Put it in a method that has Quasar's `IServiceProvider` as `services`:

```csharp
bool hasMonitor = Type.GetType("SenX.Monitor.Api.IMonitorApi, SenX.Monitor.Api", throwOnError: false) is { } api
    && services.GetService(api) != null;
```

Then, in a class of its own that you use only after the check:

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SenX.Monitor.Api;

internal static class SimSpeeds
{
    public static List<string> Read(IServiceProvider services)
    {
        IMonitorApi monitor = services.GetRequiredService<IMonitorApi>();
        var lines = new List<string>();

        foreach (MonitorServerInfo server in monitor.Servers())
        {
            MonitorLatest? latest = monitor.For(server.Id).Latest();
            lines.Add(server.Name + ": " + (latest == null ? "no data yet" : latest.Frame.SimSpeed.ToString("0.00", CultureInfo.InvariantCulture)));
        }

        return lines;
    }
}
```

What to know:

1. Put the call to `SimSpeeds.Read` in its own method, marked `[MethodImpl(MethodImplOptions.NoInlining)]`. Then the runtime loads Monitor's types only when that method runs.
2. `services` is Quasar's service provider. In a Quasar operation it is `caller.Services`.
3. Don't ask for Monitor's services in `ConfigureServices`. Plugins register in no fixed order, and services exist only after all of them have finished.

A complete plugin with a page is [further down](#example-a-quasar-plugin).

## Rules

- **Permissions are your job.** The API can't see who asks. In Quasar, check `CanView` before you show anything, and `CanControlServers` before a run, a method search, looking inside a method, or an audit. On a server, your command's permission level does this.
- **Say who asked.** Runs, looking inside and audits need `RequestedBy`. It goes in the log. For a run it is also on the saved run. Through topics it is cut to 64 characters and kept on one line.
- **Never wait on a task on the game thread.** Some answers need the game thread, so `.Result` or `.Wait()` there freezes the server. Use `await`.
- **Events arrive off the game thread.** Don't touch the game in a handler. Keep handlers short. A Magnetar server plugin asks again from time to time instead of listening.
- **A "no" is a reply, not an exception.** A refused request comes back with `State = Refused`, a `Message`, and `RetryAfter` when it is known. An exception means you cancelled.
- **Runs are limited.** Plugins get one run a minute on a server, counted from the end of the last run of any kind. The longest run is 600 seconds. Cancelling only stops your wait: the run finishes and is saved.
- **Monitor might not be there.** It can be missing or turned off. Check first, by name only, and keep all code that names Monitor's types in methods or classes that run only after the check.

## Reference the project

### A Quasar plugin

Monitor is open source. Link to its project, and don't ship the DLL:

```xml
<ProjectReference Include="..\Monitor\src\SenX.Monitor.Api\SenX.Monitor.Api.csproj" Private="false" ExcludeAssets="runtime" />
```

Monitor brings the only copy. Quasar loads every plugin into one context and finds assemblies by name in every enabled plugin's folder. A copy in your plugin's folder could load instead of Monitor's, and an old copy could break Monitor.

> **Careful:** QuasarHub builds a plugin from its own repository, where `..\Monitor` does not exist. So a Quasar plugin published through the hub can't compile against this project. A Quasar plugin you build yourself can.

### A Magnetar server plugin

You reference nothing of Monitor's. Put Monitor's id `f58cf508-46b1-4964-9836-fd42429adbe0` in your manifest's `DependencyIds`, so Monitor is turned on with your plugin.

The types are in the `SenX.Monitor.Api` project, which targets netstandard2.0. Copy the records you need from it into your plugin, or read the JSON your own way, as the small example does. The request records are in `MonitorMessages.cs`.

If Monitor was put on the server as a plain DLL, without its `Monitor.xml`, its id is its file name instead. The server log says which id it has.

## Versions

| Version | `IMonitorApi` | `IMonitorServerApi` | Adds |
|---|---|---|---|
| 1 | 1 | 1 | The first API |
| 2 | 2 | 1 | `ChartImageAsync`, and `LostSites` on runs |
| 3 | 3 | 2 | `MonitorEventKind.JoinHitch` |
| 4 | 4 | 3 | `MonitorThread`, `MonitorThreads.Of`, `Thread` on rows, `MonitorEventKind.ThreadJump`, `MainWaitMs` and `ParallelWorkerMs` on runs |
| 5 | 5 | - | `NotRunningMs` on runs and `AllocKb` on rows. Both are null when their [Advanced](Advanced) setting was off. No build reports `IMonitorServerApi` 4: it goes from 3 to 5 with version 6. |
| 6 | 6 | 5 | `MayHoldCopies` on `MonitorWorldPoint`. Magnetar server plugins use Monitor's topics on PluginSdk's message channel. **`MonitorServerApi.Current` is always null on Magnetar**: it is for Torch plugins. Adds `MonitorTopics`, `MonitorMessageReply<T>`, the request records and `MonitorServerApi.Unregister`. |

- Check `Version` before you use anything newer than version 1. Calling something the installed Monitor does not have throws `MissingMethodException`.
- No type or member is ever removed or changed. A breaking change to the types would be a new interface beside the old one.
- The assembly version stays 1.0.0.0, so a plugin built against a newer API still loads with an older Monitor.
- A test pins every public member, in `tests/SenX.Monitor.Ui.Tests/PublicApi.approved.txt`.
- New enum values can appear. Treat an event kind you don't know as information.

## IMonitorApi (Quasar plugins)

| Member | Gives |
|---|---|
| `int Version` | The API version. See [Versions](#versions). |
| `IReadOnlyList<MonitorServerInfo> Servers()` | Every server with data. A server's `Id` stays the same when a cluster node is replaced. |
| `IMonitorTools For(string server)` | That server's [tools](#the-tools-imonitortools). Everything that reads history works for a server that is not connected. |
| `MonitorLatest? Latest(string server)` | The same as the tool of that name. |
| `IReadOnlyList<MonitorSavedRun> SavedRuns(string server)` | Finished runs, newest first. |
| `void KeepFresh(string server)` | Collects from that server every second for a few seconds. Call it again to keep going. |
| `Task<MonitorReply> RequestAsync(MonitorRequest, CancellationToken)` | One request for lists of costs. See [One request, one reply](#one-request-one-reply). |
| `event Action<MonitorRunFinished> RunFinished` | A run finished, on any server. |
| `event Action<MonitorEvent> EventRecorded` | An event was recorded, on any server. |
| `event Action<MonitorIncident> IncidentChanged` | Lag began or ended, on any server. |

Almost everything here and in the tools reads what Quasar has already collected. Only five things ask a game server to do something: a run, the search for methods, looking inside a method, an audit and the patch list.

### Listening to events in a Quasar plugin

`IMonitorApi` raises events for every server. Subscribe once, in your own singleton service that you create after the check. A page can't subscribe, because it runs in the browser:

```csharp
// monitor is the IMonitorApi you got from Quasar's services.
monitor.IncidentChanged += incident =>
{
    // Off the request thread, on Monitor's queue. Hand real work off.
    string state = incident.Closed == null ? "began" : "ended";
    Console.WriteLine($"Lag on {incident.Server} {state}: {incident.Reason}, lowest sim {incident.LowestSim:0.00}");
};
```

Remove your handler again when your service is disposed.

## Server plugins on Magnetar

Monitor answers on PluginSdk's plugin message channel (`PluginSdk.Clustering`), on standalone servers and in clusters, with one topic for each tool. You send a request to Monitor's plugin id on your own node, and read the JSON that comes back. The [small example](#smallest-example-a-magnetar-server-plugin) shows the whole call.

### What a request and a reply look like

A request for the costliest grid goes to the topic `top`:

```json
{ "List": "Grids", "Count": 1 }
```

The reply, shortened to the main fields, with made-up numbers:

```json
{
  "Version": 5,
  "Ok": true,
  "Pending": false,
  "Error": null,
  "Result": [
    { "Name": "Iron Hauler", "Id": 144115188075855873, "MainMs": 1.84, "WorkerMs": 0.62, "PeakMs": 6.1, "Thread": "Mixed" }
  ]
}
```

Every reply is a `MonitorMessageReply<T>`:

| Field | Meaning |
|---|---|
| `Version` | The API version, 5. |
| `Ok` | False when Monitor could not answer. Then `Error` says why. A refused run is a normal answer: `Ok` is true, and `Result.State` is `Refused`. |
| `Pending` | True when the work goes on after this reply. |
| `Error` | Why `Ok` is false, as text for people. |
| `Result` | The answer, in the type the [topics table](#every-topic) gives. |

The JSON has the property names of the records on this page. Enum values go as names, such as `"Grids"`. Times are UTC, in ISO 8601. A `TimeSpan`, such as `RetryAfter`, is text like `"00:00:40"`.

### When the answer takes long

The channel waits 30 seconds at most. A run, looking inside or an audit that takes longer than 25 seconds answers `Pending` true, and goes on.

- **A run:** its result follows on `saved-run` and `runs-finished`.
- **Looking inside, or an audit:** ask again with the same `RequestedBy` and the same methods. You get `Pending` while it runs, then its result once. A finished one waits 2 minutes to be asked for. After that, or after its result was given, the same request starts a new one. `!lagnotes inside` in the [full example](#example-a-magnetar-server-plugin) does this.

### Hearing about finished runs

There are no events on the channel, so you ask from time to time. `runs-finished` takes the cursor from its last answer, and gives the runs that finished since. Send 0 the first time. Monitor keeps the last 32, and `Missed` says when you fell behind. Ask `events` and `samples` by time the same way.

### Threads

Monitor moves each answer off the game thread at once, so asking costs no frame. Never wait for a reply on the game thread. Before the game is ready, and after Monitor shuts itself down, every topic but `runs-finished` answers `Ok` false.

### Every topic

| Topic | Request | `Result` |
|---|---|---|
| `latest` | nothing | `MonitorLatest`, or null before the first data |
| `status` | nothing | `MonitorStatus` |
| `request` | `MonitorRequest` | `MonitorReply`. A run can come back pending |
| `players` | nothing | list of `MonitorPlayerNow` |
| `factions` | nothing | list of `MonitorFactionNow` |
| `top` | `MonitorTopRequest` (`List`, `Count` 1 to 50) | list of `MonitorRow` |
| `samples` | `MonitorSamplesRequest` (`From`, `To`, `Lists`, `Top` 1 to 20) | list of `MonitorSample` |
| `history` | `MonitorRange` (`From`, `To`) | `MonitorHistory` |
| `costs` | `MonitorCostsRequest` (`From`, `To`, `Lists`) | `MonitorReply` |
| `cost-history` | `MonitorCostHistoryRequest` (`List`, `Name` or `Id`, `From`, `To`) | list of `MonitorCostPoint` |
| `chart-image` | `MonitorChartRequest` (`Chart`, `From`, `To`, `Width`, `Height`) | always null on Magnetar |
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

"Nothing" means an empty object, `{}`.

On Torch, `MonitorServerApi.Current` gives the typed tools, `IMonitorServerApi`. It is null until the game is ready, so read it each time. Only Monitor calls `MonitorServerApi.Register` and `Unregister`: the first Monitor registered stays until it unregisters itself.

## The tools (IMonitorTools)

One set of tools is for one server. In the tables, `ct` is a `CancellationToken`. The topic of the same name does the same on a Magnetar server plugin.

### Live

| Member | Gives |
|---|---|
| `string Server` | Which server these tools are for. Empty on Magnetar, "local" on Torch. |
| `MonitorLatest? Latest()` | The latest second: sim speed, frame times, what the frame went on, network and world. Null before the first data. |
| `MonitorStatus Status()` | Whether the server is connected, when it started, whether a run is going, and how far back history reaches. |
| `Task<IReadOnlyList<MonitorPlayerNow>> PlayersAsync(ct)` | Who is online, with ping and traffic, from the last [census](Glossary). |
| `Task<IReadOnlyList<MonitorFactionNow>> FactionsAsync(ct)` | Each faction's size, from the last census. |
| `Task<IReadOnlyList<MonitorRow>> TopAsync(list, count, ct)` | The costliest rows of one list, from the latest [background total](Glossary). |

- `Latest()` and `Status()` do not wait, so you can call them as often as you like, on any thread. The one exception is the first `Status()` for a server that hasn't sent anything since Quasar started, which has to look it up.
- On Magnetar, `PlayersAsync`, `FactionsAsync` and `TopAsync` take names from the game, in small batches, and remember them for a minute.
- `World` comes from the census, which takes about 30 seconds to come round. Through Quasar, frame figures can be 30 seconds old too, unless you call `KeepFresh`.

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

A **sample** is a background total that Monitor keeps. Every 30 seconds Monitor adds up the background measurements. It keeps one as a sample every 2 minutes, or every minute while sim speed is below 0.7 and for 5 minutes after. A run leaves a gap, and a server with detail off keeps none.

<details><summary>The names of the charts</summary>

`MonitorChart` has: `SimSpeed`, `AvailableTime`, `FrameTime`, `FrameParts`, `GameLoop`, `GarbageCollections`, `Allocation`, `Memory`, `Players`, `Blocks`, `Pcu`, `ServerPing`, `Objects`, `Traffic`, `TrafficKinds`, `RpcRate`, `GridCosts`, `OwnerCosts`, `BlockTypeCosts`, `ModCosts`, `ScriptCosts`, `SessionCosts`, `GameLogicCosts` and `CallbackCosts`.

</details>

### Runs

| Member | Gives |
|---|---|
| `MeasureAsync(MonitorRunOptions, ct)` | Measures now, with every call timed, and answers when done. This costs the server while it runs. |
| `CurrentRun()` | The run going now, who asked, and how long is left. Null when there is none. |
| `SavedRunsAsync(ct)` | Finished runs, newest first, including the runs Monitor starts itself when it notices lag. |
| `SavedRunAsync(id, lists, ct)` | A finished run by id, or the newest when `id` is null. |

### Going deeper

| Member | Gives |
|---|---|
| `IncidentsAsync(ct)` | Lag noticed in the history kept, newest first. Empty on a Magnetar server plugin. |
| `FindMethodsAsync(text, ct)` | Methods that can be looked inside, by part of their name, at most 200. The search runs on the game server and takes a game frame. Searches are 10 seconds apart, and one that comes sooner waits its turn. |
| `LookInsideAsync(methodId, seconds, requestedBy, ct)` | Times what a method calls, like `!monitor drill`. |
| `PatchesAsync(ct)` | Which methods other plugins patched, and how. |
| `AuditAsync(methods, seconds, requestedBy, ct)` | Splits up to 8 patched methods into plugin prefixes, the original and plugin postfixes. |

`LookInsideAsync` and `AuditAsync` rebuild methods on the running server. One of those goes at a time, each ends by itself, each runs for 1 to 120 seconds, and plugins get one a minute.

### Events

| Event | When |
|---|---|
| `SampleRecorded` | A sample was kept, with every list and 20 rows. On the tools only. |
| `RunFinished` | A run finished, whoever started it, Monitor's own lag runs included. A player's `!monitor test` is not one. |
| `EventRecorded` | A save, lag, a run starting, detail changing, a join hitch or a thread change. Through Quasar or on Torch, also a restart or a plugin or mod change. |
| `IncidentChanged` | Lag began or ended. Never raised on a Magnetar server plugin. |

Events come on Monitor's own queue, one at a time. A handler that throws is logged, and the next one still runs. The queue holds 256. If it fills, the oldest are dropped, so do not count on hearing every one.

## One request, one reply

`RequestAsync` asks for lists of costs, and every source gives the same reply shape. `MeasureAsync`, `CostsAsync` and `SavedRunAsync` do the same by name.

### MonitorRequest: what you ask

| Field | Type | Meaning |
|---|---|---|
| `Server` | `string` | The server's id. Ignored on a Magnetar or Torch server plugin, which only answers about its own server. |
| `Source` | `MonitorSource` | `Run` (measure now), `History` (a past range) or `SavedRun` (a finished run). `History` if you leave it out. |
| `Lists` | list of `MonitorList` | Which lists come back. Empty means all of them. |
| `Seconds` | `int` | For a run: how long, from 1 to 600. 10 if you leave it out. |
| `GridId` | `long` | For a run: only this grid. 0 means every grid. |
| `Player` | `string?` | For a run: only this player's blocks. |
| `Faction` | `string?` | For a run: only this faction's blocks. |
| `BlockType` | `string?` | For a run: only blocks whose class name has this text. |
| `RequestedBy` | `string` | For a run: who asked. A run without it is refused. |
| `From`, `To` | `DateTime` | For history: the range, in UTC. |
| `RunId` | `string?` | For a saved run. Null means the newest. |

`MonitorRunOptions`, for `MeasureAsync`, has `RequestedBy`, `Seconds`, `Lists`, `GridId`, `Player`, `Faction` and `BlockType`, with the same meanings. The filters work as in [chat](Commands#options).

The lists (`MonitorList`): `Grids`, `BlockTypes`, `BlockDefinitions`, `Players`, `Factions`, `Scripts`, `SessionComponents`, `GameLogic`, `Callbacks`, `EntityTypes`, `Mods`, `Clusters`, `Rpcs` and `RpcsSent`. `Clusters` here means physics clusters.

### MonitorReply: what you get

| Field | Type | Meaning |
|---|---|---|
| `State` | `MonitorReplyState` | `Finished`, `Refused` or `Failed`. |
| `Message` | `string?` | Why it was refused or failed. |
| `RetryAfter` | `TimeSpan?` | When to try again, if known. |
| `Server` | `string` | Which server answered. |
| `Source` | `MonitorSource` | What answered. |
| `Accuracy` | `MonitorAccuracy` | `EveryCall` for a run. `Background` for history, which is good for trends but not for naming a lag cause. |
| `From`, `To` | `DateTime` | The exact time range. |
| `Frame` | `MonitorFrame?` | Sim speed and frame times. |
| `PartsMs` | name to `double` | What the frame went on, in ms per frame. |
| `Run` | `MonitorRunDetails?` | For a run: how it went. |
| `Lists` | list of `MonitorListReply` | One entry for each list asked for. |
| `SlowCalls` | list of `MonitorSlowCall` | The slowest single calls. |
| `Timeline` | list of `MonitorPoint` | For history: timings across the range, at most 1200 points. |
| `World` | list of `MonitorWorldPoint` | For history: world figures across the range. |
| `Events` | list of `MonitorEvent` | For history: what happened in the range. |

### MonitorListReply: one list

| Field | Type | Meaning |
|---|---|---|
| `List` | `MonitorList` | Which list this is. |
| `Available` | `bool` | False when this source can't give the list. |
| `Why` | `string?` | The reason, when it is not available. |
| `PerFrame` | `bool` | True when the times are per frame. False for physics clusters, whose times are per physics step. |
| `Rows` | list of `MonitorRow` | The rows, costliest first. |

### MonitorRow: one row

Every row has the same fields from every source:

| Field | Type | Meaning |
|---|---|---|
| `Name` | `string` | The row's name. |
| `Id` | `long?` | For grids, players, factions and scripts, whose ids outlast a restart. Null for other rows, and for blocks with no owner or no faction. |
| `MainMs`, `WorkerMs` | `double` | [Game thread](Glossary) and [worker thread](Glossary) time, in ms per frame. |
| `PeakMs` | `double` | The slowest single call, in ms. |
| `CallsPerFrame` | `double` | Calls per frame. For `RpcsSent`, events per frame. |
| `Thread` | `MonitorThread` | `Main`, `Worker`, `Mixed`, or `Unknown` for no time and for clusters (version 4). `MonitorThreads.Of(main, worker)` is the rule: a side under 5% does not count. |
| `SeenShare` | `double` | For history: the share of background totals the row appeared in. 0.1 means it was in the top a tenth of the time. Always 1 for a run. |
| `Blocks`, `Grids` | `long` | Size, on grids, players and factions. |
| `BytesPerSecond` | `double` | For `RpcsSent`. |
| `SizeKm` | `double` | For clusters: how wide it is. |
| `Members` | list of `MonitorRow` | For clusters: the grids in it. |
| `AllocKb` | `double?` | KB allocated per frame, when the [Who allocates](Advanced#who-allocates) setting was on (version 5). Runs and history replies fill it. It is always null on rows from `TopAsync` and `SamplesAsync`, for clusters and for traffic. |

Good to know:

- Physics clusters are not in history. That list comes back with `Available = false` and a reason.
- A run has the top 20 of each list. History has the top 20, or 40 for mods.
- Requests share a run: two plugins asking for different lists get one run, as long as it has no filter.
- In Quasar, a range that starts before the history setting is cut to it, and `From` says so. On a Magnetar server `From` stays as you asked, even when the server no longer holds data that old. The first point in `Timeline` shows where the data starts.

## Every other record

<details><summary>MonitorFrame, MonitorRunDetails, MonitorSlowCall and MonitorPoint: timings</summary>

**MonitorFrame**

| Field | Type | Meaning |
|---|---|---|
| `SimSpeed` | `double` | Average sim speed. 1.00 is full speed. |
| `AverageFrameMs` | `double` | The average frame. |
| `WorstFrameMs` | `double` | The slowest frame. |
| `AvailableMs` | `double` | Time left in a frame of 16.67 ms. |

**MonitorRunDetails**

| Field | Type | Meaning |
|---|---|---|
| `RunId` | `string?` | The id to give to `SavedRunAsync`. |
| `Seconds` | `double` | How long it measured. |
| `Frames` | `long` | How many frames it covers. |
| `TimingMsPerFrame` | `double` | What timing added to each frame. |
| `Coverage` | `double` | The share of measured time that fitted in the lists. |
| `EndedEarly` | `bool` | True when it stopped before its time, such as when the server paused. |
| `RequestedBy` | `string` | Who asked. |
| `LostSites` | `string?` | Calls Monitor could not time, because another plugin rewrote the method (version 2). |
| `MainWaitMs` | `double` | How long the game thread waited for workers, per frame (version 4). |
| `ParallelWorkerMs` | `double` | Worker time in the game's parallel updates, per frame (version 4). |
| `NotRunningMs` | `double?` | How long the game thread was off its CPU core, per frame (version 5). Null when [Not running](Advanced#not-running) was off. |

**MonitorSlowCall**: `double Ms`, `string Kind`, `string Name`, `bool MainThread`.

**MonitorPoint**: one moment of the timeline.

| Field | Type | Meaning |
|---|---|---|
| `Time` | `DateTime` | When. |
| `SimSpeed` | `double` | Sim speed. |
| `FrameP50`, `FrameP95`, `FrameP99` | `double` | Frame times that 50%, 95% and 99% of frames stay under, in ms. |
| `FrameMax` | `double` | The slowest frame, in ms. |
| `AvailableMs` | `double` | Time left in a frame. |
| `SentKb`, `ReceivedKb` | `double` | Network traffic, in KB per second. |

</details>

<details><summary>MonitorLatest, MonitorStatus, MonitorNetwork and MonitorWorldPoint: the server</summary>

**MonitorLatest**

| Field | Type | Meaning |
|---|---|---|
| `Time` | `DateTime` | When this second was. |
| `Frame` | `MonitorFrame` | Sim speed and frame times. |
| `FrameP99` | `double` | The frame time 99% of frames stay under, in ms. |
| `PartsMs` | name to `double` | What the frame went on, in ms per frame. |
| `World` | `MonitorWorldPoint?` | The last census. Null until the first one has finished. |
| `Network` | `MonitorNetwork?` | Traffic. |

**MonitorStatus**

| Field | Type | Meaning |
|---|---|---|
| `Connected` | `bool` | Whether the server is online. |
| `Started` | `DateTime?` | When it started. |
| `LastData` | `DateTime?` | When the latest figures came. |
| `RunGoing` | `bool` | Whether a run is going. |
| `LagSince` | `DateTime?` | Since when it lags. Null when it doesn't, and always null on Magnetar. |
| `HistoryReach` | `TimeSpan` | How far back history goes. |

**MonitorNetwork**: `double SentKb`, `double ReceivedKb` and `double RpcsFromClients`, each per second.

**MonitorWorldPoint**: one census.

| Field | Type | Meaning |
|---|---|---|
| `Time` | `DateTime` | When it was counted. |
| `Players` | `long` | Players online. |
| `Grids`, `Blocks`, `Pcu` | `long` | Grids, blocks and PCU. |
| `PingMs` | `double` | The average ping of the players. |
| `MayHoldCopies` | `bool` | True when a cluster node couldn't tell what is its own (version 6 of `IMonitorApi`, version 5 of `IMonitorServerApi`). A count from longer ago than Monitor keeps in memory only says so when the players are what it couldn't tell. See [Clusters](#clusters). |
| `ConcealedGrids`, `ConcealedBlocks` | `long` | What a concealment plugin has stopped. |
| `StaticGrids`, `DynamicGrids` | `long` | Stations, and ships and other moving grids. |
| `Asteroids`, `Planets` | `long` | Voxel bodies. |
| `CpuPercent` | `double` | From 0 to 100: the server's share of the CPUs it may use, since the census before. 0 on the first one. |
| `MemoryMb`, `ManagedMemoryMb` | `double` | Memory of the whole process, and of .NET in it. |
| `Uptime` | `TimeSpan` | Time since the world finished loading. |

</details>

<details><summary>MonitorPlayerNow and MonitorFactionNow: who is there</summary>

**MonitorPlayerNow**

| Field | Type | Meaning |
|---|---|---|
| `Name`, `IdentityId`, `Faction` | `string`, `long`, `string` | Who it is. |
| `PingMs` | `double` | Ping. |
| `SentKbPerSecond`, `ReceivedKbPerSecond` | `double` | What the server sends to them, and gets from them. |
| `RpcsPerSecond` | `double` | Network messages from them that run a method. |
| `QueuedKb` | `double` | Data waiting to be sent to them. |
| `FailedSends` | `long` | Sends that failed. |

**MonitorFactionNow**: `string Name`, `long Id` (-1 for the grids that are in no faction), `long OnlineMembers`, `long Grids`, `long Blocks`, `long Pcu`.

</details>

<details><summary>MonitorServerInfo, MonitorSavedRun, MonitorRunProgress, MonitorRunFinished, MonitorIncident and MonitorEvent</summary>

**MonitorServerInfo**: `string Id`, `string Name`, `string Cluster`, `bool Connected`, `DateTime LastSeen`.

**MonitorSavedRun**: `string Id`, `DateTime Time`, `double Seconds`, `double SimSpeed`, `double AverageFrameMs`.

**MonitorRunProgress**: `string RequestedBy`, `int SecondsLeft`.

**MonitorRunFinished**: `string Server`, `string RunId`.

**MonitorIncident**

| Field | Type | Meaning |
|---|---|---|
| `Server`, `Id` | `string` | Which server, and which incident. |
| `Opened` | `DateTime` | When it began. |
| `Closed` | `DateTime?` | When it ended. Null while it goes on. |
| `Reason` | `string` | Text for people, not a code. It is "Lag noticed" until Monitor knows more. |
| `LowestSim` | `double` | The lowest sim speed in it. |

**MonitorEvent**: `string Server`, `DateTime Time`, `MonitorEventKind Kind`, `string Text`.

| `MonitorEventKind` | What happened |
|---|---|
| `Save` | The world was saved. |
| `Restart` | The server started. Not on Magnetar. |
| `Change` | A plugin or a mod changed. Not on Magnetar. |
| `Lag` | Lag was noticed. |
| `Measuring` | A run started, or detail changed. |
| `JoinHitch` | One long frame just after a player spawned (version 3). Never an alert. See [Join hitch](Join-hitch). |
| `ThreadJump` | Something's time moved between the game thread and worker threads (version 4). Never an alert. The text can show `#` and an id when the name is not known yet. See [Thread tracking](Thread-tracking). |

</details>

<details><summary>MonitorSample, MonitorHistory, MonitorCostPoint, MonitorRange and the comparison records: history</summary>

**MonitorRange**: `DateTime From`, `DateTime To`.

**MonitorSample**

| Field | Type | Meaning |
|---|---|---|
| `Server`, `Time` | `string`, `DateTime` | Where and when. |
| `Frame`, `PartsMs` | `MonitorFrame?`, name to `double` | Timings since the sample before. `Frame` is null when those timings are no longer kept. |
| `World` | `MonitorWorldPoint?` | The census of that moment. |
| `Lists` | list of `MonitorListReply` | The lists you asked for. |
| `Seconds`, `Frames` | `double`, `long` | How much time and how many frames the timings really cover. |

**MonitorHistory**: `MonitorRange Range`, `MonitorFrame? Frame`, and lists `Timeline` (`MonitorPoint`), `World` (`MonitorWorldPoint`) and `Events` (`MonitorEvent`).

**MonitorCostPoint**: one row of a list at one moment, with `DateTime Time`, `double MainMs`, `double WorkerMs`, `double PeakMs`, `double CallsPerFrame`, `MonitorThread Thread` and `double BytesPerSecond`.

**MonitorComparison**: `MonitorFrame? Before`, `MonitorFrame? After`, and `Lists` (`MonitorComparedList`, each with `List` and `Rows`).

**MonitorComparedRow**: `string Name`, `long? Id`, `double? BeforeMs`, `double? AfterMs` and `double? ChangeMs`. A null side means the row was not in the top of that range, not that it cost nothing.

</details>

<details><summary>MonitorMethod, MonitorInside, MonitorPatchedMethod and MonitorAudit: going deeper</summary>

**MonitorMethod**: `string Id` (give it to `LookInsideAsync`), `string Name`, `string Owner`.

**MonitorInside**

| Field | Type | Meaning |
|---|---|---|
| `State`, `Message` | `MonitorReplyState`, `string?` | As in `MonitorReply`. |
| `Method`, `Owner` | `string` | What was looked inside, and whose code it is. |
| `Seconds` | `int` | How long. |
| `CallsPerFrame` | `double` | How often the method itself ran. |
| `MainMs`, `WorkerMs` | `double` | Its time per frame. |
| `SelfMs` | `double` | Game thread time in the method itself, not in anything it called. |
| `PeakMs` | `double` | Its slowest call. |
| `TimingMsPerFrame` | `double` | What timing added to each frame. |
| `EndedEarly` | `bool` | True when timing cost too much, more than 3 ms per frame, so it stopped. |
| `Inflated` | `bool` | True when timing added more than a tenth of the method's game thread time, so the figures read high. |
| `Rows` | list of `MonitorInsideRow` | The calls it made. |

**MonitorInsideRow**: `string Id` (empty when it can't be looked inside), `string Name`, `string Owner`, `double CallsPerFrame`, `double MainMs`, `double WorkerMs`, `double PeakMs` and `MonitorThread Thread`.

**MonitorPatchedMethod**: `string Method`, and `Patches`, a list of `MonitorPatchEntry`: `string Kind`, `string Plugin`, `string Patch`, `int Priority`.

**MonitorAudit**: `State`, `Message`, `int Seconds` and `Rows`, a list of `MonitorAuditRow`:

| Field | Type | Meaning |
|---|---|---|
| `Method` | `string` | The patched method. |
| `Plugins` | list of `string` | Who patched it. |
| `CallsPerFrame` | `double` | How often it ran. |
| `PrefixMs`, `OriginalMs`, `PostfixMs` | `double` | Time in plugin code before it, in the method itself, and in plugin code after it, per frame. |
| `Transpiled` | `bool` | True when a plugin rewrote the method's own code. That time is inside `OriginalMs`. |
| `Problem` | `string?` | Why it could not be measured. |

</details>

## Errors and refusals

There are two kinds of "no". Through topics, look at both.

**1. Monitor could not answer.** Topics only: `Ok` is false, and `Error` has one of these.

| `Error` | What to do |
|---|---|
| "Monitor isn't ready yet, or it has shut itself down. The server log says which." | Try again a little later. |
| "Monitor is shutting down." | The server is stopping. |
| "The request couldn't be read as JSON for topic X: ..." | Fix the JSON. |
| "The reply is larger than the 64 KB one message can carry. Ask for a shorter range, fewer lists or fewer rows." | Ask for less. |
| "Monitor couldn't answer that request. The server log says why." | Read the server log. |
| "It failed after its first reply. The server log says why." | The same, for one that was pending. |

**2. Monitor refused, or it did not work out.** `State` is `Refused` or `Failed`, and `Message` says why.

| `Message` | Why |
|---|---|
| "A run needs to say who asked for it." or "This needs to say who asked for it." | `RequestedBy` is empty. |
| "Seconds must be from 1 to 600." or "Seconds must be from 1 to 120." | `Seconds` is out of range. |
| "Runs from plugins are limited, because each one costs the server." | Less than a minute since the last run. `RetryAfter` says how long to wait. |
| "A run that can't be shared is going." | A run with a filter is going, or yours has one. `RetryAfter` says how long to wait. |
| "Plugins can only do this once a minute. Try again in N s." | For looking inside and audits. |
| "A drill-down is already going." or "An audit is already going." | One at a time. |
| "That server isn't connected." | Quasar only. A run needs the server online. |
| "There's no saved run like that." | Quasar: no run has that id. |
| "This server only keeps its latest run, and there isn't one like that." | On the server: only the newest run is there. |
| "That method isn't known. List them again." | Search again, and use the new `Id`. |
| "That method has no code of its own to look inside." | It is an interface or a delegate, for example. |
| "None of those methods are patched any more." | Read the patch list again. |
| "The run didn't start, because ..." or "The run didn't start. The details are in the server log." | The reason is in the message or in the log. |
| "A newer one has finished since, and only the latest result is kept. Ask again." | Another look inside or audit ended before yours was read. |
| "The server stopped answering: ..." | Quasar only. The server restarted or lost its connection. |
| "It couldn't be read: ..." | On the server: its history couldn't be read. |
| "No grid has the id N.", "No player matches '...'" and similar | The run's filter matches nothing. |
| "The run failed. The details are in the server log." or "The run never finished." | Read the server log. |

A list can be missing while the rest of the reply is fine. Then its `Available` is false, and `Why` says, for example, "Background totals don't keep this list. Ask for a run." or "This run didn't time clusters."

A history range that ends before it starts is refused with a `Message`. Quasar also refuses one that is wholly older than the history setting. A Magnetar server answers that one as `Finished`, with no data. `HistoryAsync` and the topic `history` have no `State` or `Message`: when a range is refused or has no data, `Frame` is null and the lists are empty.

## Limits

| What | Limit |
|---|---|
| Runs from plugins | One a minute on a server, counted from the end of the last run of any kind |
| Length of a run | 1 to 600 seconds |
| Looking inside, and audits | One at a time, one a minute from plugins, 1 to 120 seconds |
| Methods in one audit | 8 |
| Method searches | 10 seconds apart, up to 200 methods each |
| `TopAsync` rows | Ask for 1 to 100, or 1 to 50 through the topic. A background total holds about 20 rows of each list, or 40 for mods, so you rarely get more |
| `SamplesAsync` rows | 1 to 20 for each list |
| Points in a timeline | 1200. Longer ranges are thinned out |
| Event queue | 256, then the oldest are dropped |
| One reply through a topic | 64 KB |
| Wait for one topic reply | 30 seconds. Monitor answers `Pending` after 25 |
| Finished runs that `runs-finished` keeps | 32 |
| Finished looks inside and audits that wait to be asked for | 16, for 2 minutes, each given once |

## Clusters

A Quasar cluster is a group of servers, called nodes, that run one world together.

- In Quasar, each node is its own server in `Servers()`. `Cluster` says which cluster it belongs to. A node keeps its `Id` when it is replaced.
- On a node, topics answer only for that node. Always send the request to your own node, as the examples do.
- A node also holds copies of grids that other nodes run. `MonitorWorldPoint` leaves the copies out when the cluster can say which grids are whose. When it can't, `MayHoldCopies` is true, and the counts can include grids or players of other nodes.
- To add up a cluster, leave out every point with `MayHoldCopies` true. Otherwise you can count the same grid twice.
- The physics clusters in the `Clusters` list are something else: grids close together that the physics engine moves as one unit.

## Example: a Magnetar server plugin

This is `samples/ServerApiConsumer` in the source. It adds four admin commands:

| Command | What it does |
|---|---|
| `!lagnotes sim` | Answers with the latest figures. |
| `!lagnotes grids` | Measures for 10 seconds, then lists the costliest grids. |
| `!lagnotes status` | Says how Monitor stands. |
| `!lagnotes inside NAME` | Looks inside a method. You run it twice: once to start it, and again for the result. |

It also asks `runs-finished` every 10 seconds, so it hears of every finished run. It references nothing of Monitor's, so a hub can build it, and it still loads and answers when Monitor is not installed.

### The project file

The paths to the game and to Magnetar's `PluginSdk.dll` are your own.

<details><summary>ServerApiConsumer.csproj</summary>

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

</details>

### Asking Monitor

`MonitorChannel.cs` is the one place that talks to Monitor:

<details><summary>MonitorChannel.cs</summary>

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

</details>

### The commands

<details><summary>LagNotesCommands.cs</summary>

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

</details>

`MonitorRecords.cs` copies the parts of Monitor's records the plugin reads. `LagNotesPlugin.cs` registers the commands and polls `runs-finished` every 10 seconds, writing `Monitor finished run ID` to the server log for each run that finished. Both are in the sample.

### What it replies

What `!lagnotes grids` replies, with made-up names:

```text
Measuring for 10 s.
Sim speed 0.97
3.20 ms/f Mixed Iron Hauler
1.75 ms/f Main Outpost Kappa
0.06 ms/f Mixed Drill Rig 7
```

If another run happened less than a minute ago, the reply starts with `Refused:` and says when to try again. Without Monitor, it says "Monitor isn't installed on this server, or it's an older version without topics."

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

This is `samples/ApiConsumer` and `samples/ApiConsumer.Browser` in the source. It adds a page that lists every server with its sim speed, and two buttons: the grids of the last hour (history, free) and the grids measured now (a run, which needs `CanControlServers`). It works with and without Monitor.

A plugin's page runs in the reader's browser, where Monitor's API isn't. So there are two projects: the plugin, which runs in Quasar and asks Monitor, and the page, which asks the plugin. Quasar sends the browser only the one file named by `browserAssembly`, so the page's project can't reference Monitor's.

### The plugin

<details><summary>ApiConsumer.csproj</summary>

```xml
<Project Sdk="Microsoft.NET.Sdk">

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
    <ProjectReference Include="..\ApiConsumer.Browser\ApiConsumer.Browser.csproj" />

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

</details>

`quasar-plugin.json`:

```json
{
  "id": "senx.monitor.sample",
  "displayName": "Monitor API sample",
  "version": "0.1.0.1",
  "entryAssembly": "ApiConsumer.dll",
  "browserAssembly": "ApiConsumer.Browser.dll",
  "entryType": "ApiConsumer.ApiConsumerPlugin",
  "projectPath": "samples/ApiConsumer/ApiConsumer.csproj",
  "browserSdkVersion": 1,
  "quasarVersion": ">=1.8.22"
}
```

`ApiConsumerPlugin.cs` is the plugin, its menu entry and its operations. Quasar checks each operation's policies before it runs.

<details><summary>ApiConsumerPlugin.cs</summary>

```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using ApiConsumer.Browser;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Quasar.Plugin.Abstractions;
using Quasar.Plugin.Abstractions.Extensions;
using Quasar.Plugin.Abstractions.Navigation;
using Quasar.Plugin.Abstractions.Operations;
using Quasar.Plugin.Abstractions.Security;

namespace ApiConsumer;

/// <summary>
/// A small plugin that uses Monitor's public API, and still works when Monitor isn't installed. It's the example
/// docs/PublicApi.md points to. Its page runs in the reader's browser, so only the operations here reach Monitor.
/// </summary>
public sealed class ApiConsumerPlugin : IQuasarPlugin
{
    private const string ApiType = "SenX.Monitor.Api.IMonitorApi, SenX.Monitor.Api";

    public string Id => SampleOperations.PluginId;

    public string DisplayName => "Monitor API sample";

    public void ConfigureServices(IServiceCollection services, QuasarPluginContext context)
    {
        services.AddQuasarOperation<NoInput, SampleServers>(
            Id,
            SampleOperations.Servers,
            [QuasarPolicyNames.CanView],
            (caller, _, _) => Task.FromResult(HasMonitor(caller.Services) ? Servers(caller.Services) : new SampleServers(false, [])),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Read, Description = "The servers Monitor knows, each with its latest sim speed." });

        services.AddQuasarOperation<SampleAsk, SampleReply>(
            Id,
            SampleOperations.Grids,
            [QuasarPolicyNames.CanView],
            (caller, ask, token) => HasMonitor(caller.Services) ? GridsAsync(caller.Services, ask.Server, token) : throw Missing(),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Read, Description = "What a server's grids cost over the last hour." });

        // This measures a live server, so it needs more than being allowed to look. The deadline leaves room for the run.
        services.AddQuasarOperation<SampleAsk, SampleReply>(
            Id,
            SampleOperations.Measure,
            [QuasarPolicyNames.CanControlServers],
            (caller, ask, token) => HasMonitor(caller.Services) ? MeasureAsync(caller, ask.Server, token) : throw Missing(),
            new QuasarOperationMetadata { Effect = QuasarOperationEffect.Change, Deadline = TimeSpan.FromSeconds(60), Description = "Measures a server's grids for 10 seconds." });
    }

    public void ConfigureEndpoints(IEndpointRouteBuilder endpoints, QuasarPluginContext context)
    {
    }

    public IEnumerable<Assembly> GetRazorAssemblies()
    {
        yield return typeof(SamplePage).Assembly;
    }

    public IEnumerable<QuasarNavItem> GetNavItems()
    {
        yield return new QuasarNavItem("Monitor API sample", "/monitor-api-sample", string.Empty, QuasarNavZones.Tools, 900, QuasarPolicyNames.CanView);
    }

    public IEnumerable<QuasarExtensionContribution> GetExtensions() => [];

    // By name only. It's null when Monitor is missing or disabled, because no folder Quasar looks in has the file.
    private static bool HasMonitor(IServiceProvider services) =>
        Type.GetType(ApiType, throwOnError: false) is { } api && services.GetService(api) != null;

    private static QuasarOperationException Missing() => new(404, "Monitor isn't installed.");

    // Kept apart, so the runtime only loads Monitor's types once it's known they're there.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SampleServers Servers(IServiceProvider services) => MonitorReads.Servers(services);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<SampleReply> GridsAsync(IServiceProvider services, string server, CancellationToken cancellationToken) =>
        MonitorReads.GridsAsync(services, server, cancellationToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task<SampleReply> MeasureAsync(QuasarOperationContext caller, string server, CancellationToken cancellationToken) =>
        MonitorReads.MeasureAsync(caller.Services, server, caller.User.Identity?.Name, cancellationToken);
}
```

</details>

`MonitorReads.cs` is everything that uses Monitor. It is only used after the check.

<details><summary>MonitorReads.cs</summary>

```csharp
using ApiConsumer.Browser;
using Microsoft.Extensions.DependencyInjection;
using SenX.Monitor.Api;

namespace ApiConsumer;

/// <summary>Everything that names a type of Monitor's. Only used once <see cref="ApiConsumerPlugin"/> has seen that Monitor is there.</summary>
internal static class MonitorReads
{
    public static SampleServers Servers(IServiceProvider services)
    {
        IMonitorApi monitor = services.GetRequiredService<IMonitorApi>();
        return new SampleServers(true, monitor.Servers().Select(server => new SampleServer(server.Id, server.Name, monitor.Latest(server.Id)?.Frame.SimSpeed)).ToList());
    }

    public static Task<SampleReply> GridsAsync(IServiceProvider services, string server, CancellationToken cancellationToken) =>
        AskAsync(
            services,
            new MonitorRequest
            {
                Server = server,
                Source = MonitorSource.History,
                Lists = [MonitorList.Grids],
                From = DateTime.UtcNow.AddHours(-1),
                To = DateTime.UtcNow,
            },
            cancellationToken);

    // The API can't see who's asking, so it's told. Quasar has already checked that they may.
    public static Task<SampleReply> MeasureAsync(IServiceProvider services, string server, string? reader, CancellationToken cancellationToken) =>
        AskAsync(
            services,
            new MonitorRequest
            {
                Server = server,
                Source = MonitorSource.Run,
                Lists = [MonitorList.Grids],
                Seconds = 10,
                RequestedBy = "Monitor API sample, for " + reader,
            },
            cancellationToken);

    private static async Task<SampleReply> AskAsync(IServiceProvider services, MonitorRequest request, CancellationToken cancellationToken)
    {
        MonitorReply reply = await services.GetRequiredService<IMonitorApi>().RequestAsync(request, cancellationToken);
        return new SampleReply(
            reply.State + ", " + reply.Accuracy + ". " + reply.Message,
            reply.Lists.SelectMany(list => list.Rows).Select(row => new SampleRow(row.Name, row.MainMs + row.WorkerMs)).ToList());
    }
}
```

</details>

### The page

<details><summary>ApiConsumer.Browser.csproj</summary>

```xml
<Project Sdk="Microsoft.NET.Sdk.Razor">

  <!-- The page, which runs in the reader's browser. Quasar sends the browser this one DLL, so it references neither the
       plugin nor Monitor: what it shows comes from the plugin's own operations. -->
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>ApiConsumer.Browser</AssemblyName>
    <RootNamespace>ApiConsumer.Browser</RootNamespace>
    <IsPackable>false</IsPackable>
    <QuasarUiAbstractionsProject Condition="'$(QuasarUiAbstractionsProject)' == ''">../../../quasar/Quasar.Ui.Abstractions/Quasar.Ui.Abstractions.csproj</QuasarUiAbstractionsProject>
  </PropertyGroup>

  <ItemGroup>
    <SupportedPlatform Include="browser" />
    <PackageReference Include="Microsoft.AspNetCore.Components.Web" Version="10.0.16" />
    <PackageReference Include="Microsoft.AspNetCore.Authorization" Version="10.0.16" />
  </ItemGroup>

  <!-- Quasar's own build passes the assembly. A local build uses a quasar checkout next to this repository. -->
  <ItemGroup Condition="'$(QuasarUiAbstractionsAssembly)' != '' and Exists('$(QuasarUiAbstractionsAssembly)')">
    <Reference Include="Quasar.Ui.Abstractions">
      <HintPath>$(QuasarUiAbstractionsAssembly)</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>

  <ItemGroup Condition="('$(QuasarUiAbstractionsAssembly)' == '' or !Exists('$(QuasarUiAbstractionsAssembly)')) and Exists('$(QuasarUiAbstractionsProject)')">
    <ProjectReference Include="$(QuasarUiAbstractionsProject)" Private="false" />
  </ItemGroup>

</Project>
```

</details>

`SampleData.cs` is what the page and the plugin send each other.

<details><summary>SampleData.cs</summary>

```csharp
namespace ApiConsumer.Browser;

/// <summary>What the page and the plugin send each other. Both sides use these, and neither has a type of Monitor's.</summary>
public static class SampleOperations
{
    public const string PluginId = "senx.monitor.sample";
    public const string Servers = "sample.servers";
    public const string Grids = "sample.grids";
    public const string Measure = "sample.measure";

    /// <summary>Quasar's policy for seeing a server's figures.</summary>
    public const string CanView = "CanView";
}

public sealed record NoInput;

/// <summary><paramref name="Installed"/> is false when Monitor is missing or disabled.</summary>
public sealed record SampleServers(bool Installed, IReadOnlyList<SampleServer> Servers);

/// <summary><paramref name="SimSpeed"/> is null until Monitor has collected something.</summary>
public sealed record SampleServer(string Id, string Name, double? SimSpeed);

public sealed record SampleAsk(string Server);

public sealed record SampleReply(string Summary, IReadOnlyList<SampleRow> Rows);

public sealed record SampleRow(string Name, double Ms);
```

</details>

<details><summary>SamplePage.razor</summary>

```razor
@page "/monitor-api-sample"
@using System.Globalization
@using Microsoft.AspNetCore.Authorization
@using Microsoft.AspNetCore.Components
@using Microsoft.AspNetCore.Components.Web
@using Microsoft.JSInterop
@using Quasar.Ui.Components
@attribute [Authorize(Policy = SampleOperations.CanView)]
@inject IJSRuntime JS

<h1>Monitor API sample</h1>

@if (_problem != null)
{
    <QuasarInlineNotice>@_problem</QuasarInlineNotice>
}

@if (_servers is { Installed: false })
{
    <p>Monitor isn't installed, so there's nothing to show.</p>
}
else if (_servers != null)
{
    <ul>
        @foreach (SampleServer server in _servers.Servers)
        {
            <li>
                @server.Name: sim @(server.SimSpeed?.ToString("0.00", CultureInfo.InvariantCulture) ?? "not collected yet")
                <QuasarButton Disabled="@_asking" OnClick="@(() => ReadAsync(SampleOperations.Grids, server.Id))">Grids, last hour</QuasarButton>
                <QuasarButton Disabled="@_asking" OnClick="@(() => ReadAsync(SampleOperations.Measure, server.Id))">Grids, measure now</QuasarButton>
            </li>
        }
    </ul>
}

@if (_reply is { } reply)
{
    <p>@reply.Summary</p>
    <ul>
        @foreach (SampleRow row in reply.Rows)
        {
            <li>@row.Name: @row.Ms.ToString("0.00", CultureInfo.InvariantCulture) ms/f</li>
        }
    </ul>
}

@code {
    private SampleServers? _servers;
    private SampleReply? _reply;
    private string? _problem;
    private bool _asking;

    protected override async Task OnInitializedAsync() =>
        _servers = await AskAsync<SampleServers>(SampleOperations.Servers, new NoInput());

    // The same reply shape from both, so showing it doesn't care which this was.
    private async Task ReadAsync(string operation, string server)
    {
        _asking = true;
        _reply = await AskAsync<SampleReply>(operation, new SampleAsk(server));
        _asking = false;
    }

    private async Task<T?> AskAsync<T>(string operation, object request) where T : class
    {
        _problem = null;

        try
        {
            return await JS.InvokeAsync<T>("quasarSdk.request", SampleOperations.PluginId, operation, request);
        }
        catch (Exception exception) when (exception is JSException or OperationCanceledException)
        {
            // Such as Quasar refusing a reader who may not control servers, or a browser that gave up waiting.
            _problem = "That didn't work. " + exception.Message.Split('\n')[0];
            return null;
        }
    }
}
```

</details>

## More

The full technical notes are in [docs/PublicApi.md](https://github.com/buttheadbob/Monitor/blob/main/docs/PublicApi.md) in the source.

---

**Next:** [Build from source](Build-from-source) · **See also:** [Commands](Commands), [Advanced](Advanced), [Glossary](Glossary)
