# Phase 0: foundations

Phase 0 built the measuring primitives and chose how Monitor patches the game, without a game server. Its gate was zero allocations on the hot path, and primitives cheap enough for the frame budget.

The figures this phase was judged on came from benchmark runs, and they depend on the machine, so they aren't kept here. The benchmarks are in the repository, so anyone can run them and get figures for their own machine.

## The benchmarks

`bench/SenX.Monitor.Benchmarks` uses BenchmarkDotNet 0.15.8, and targets .NET 10 and .NET Framework 4.8 on Windows, and .NET 10 elsewhere. `Program.cs` says how to run it:

```bash
# Windows, both runtimes
dotnet run -c Release -f net10.0 --project bench/SenX.Monitor.Benchmarks -- --filter "*" --runtimes net48 net10.0 --memory
# Linux
dotnet run -c Release -f net10.0 --project bench/SenX.Monitor.Benchmarks -- --filter "*" --memory
```

| Class | What it measures |
|---|---|
| `PatchStyleBenchmarks` | Each way of patching a call, through real Harmony output, so inlining behaves as it will in the game: an unpatched loop, a caller rebuilt by Harmony with no change, a call site with its gate closed, sampled 1 in 1024 and 1 in 8, timing every call (with and without a chained clock) and as a tree scope, and method entry patches with a static scope id or an `__originalMethod` lookup. `--memory` reports what each allocates per call. |
| `PrimitiveBenchmarks` | The primitives on the hot path: clock read, `DateTime.UtcNow` for comparison, gate read, sampler test and advance, thread block lookup, tree counter add, recording an entity in a loaded table, recording a key, delegate key, histogram record, and ring reserve and commit. |
| `CensusBenchmarks` | Adding a grid's block types to a census pass, against a grid without types. |

## Gate

| Requirement | Target | How it's checked |
|---|---|---|
| Hot path allocation | 0 | `--memory` on the benchmarks above, and `AllocationTests` in `tests/SenX.Monitor.Core.Tests` |
| Closed gate cost | 2 ns or less per wrapped call | `PatchStyleBenchmarks`, "Call site, gate closed" |
| Tree cost | 20 µs or less per frame | `PatchStyleBenchmarks`, "Call site, tree scope", gives one scope's cost, to multiply by the scopes in a frame |
| Detail memory | 96 MB or less, and about 7 MB more with Who allocates on | `PrimitiveTests.Default_layout_fits_the_memory_budget`, for the default layout with 32 workers, which leaves out the Who allocates table |
| Tests | Pass | The test projects, on both runtimes |

## What this decided

- **Call site patches,** not method entry patches. A call site has a gate that can be closed, it is safer with inlining, and fewer methods are patched.
- **No `__originalMethod` plus a dictionary.** That style looks up its scope on every call and allocates.
- **Chained timestamps** for sites that time every call: one clock read ends one call and starts the next. Phase 1 decides whether the accuracy holds.

## In the source

- **Access to internals.** The hook reaches the game's internals through `IgnoresAccessChecksTo`, defined in source in `src/SenX.Monitor.Magnetar/IgnoresAccessChecksTo.cs`.
- **Krafs.Publicizer 2.3.2.** Its setting for skipping its attribute source removes the wrong path, so the project uses `ExcludeAssets="contentFiles"` (`src/SenX.Monitor.Magnetar/SenX.Monitor.Magnetar.csproj`).

## Not covered

- These are microbenchmarks with one predictable call target. Real entity updates are polymorphic and colder.
- Real call volume decides how much full timing a server can afford. Phase 1 looks at it.
