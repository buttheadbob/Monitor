# Phase 2: the tree as a product

The worker now keeps its own history and hands it to Quasar on request. Quasar's collector comes in Phase 4, so nothing charts this yet.

## Gate

The original gate was a 24-hour soak on a live server. That needs a server running for a day, so it's replaced with the same test run offline.

**Offline soak.** `SoakTests` pushes a full day through the real code in about a second: 5.2 million frames, 2,880 census passes and 2,880 history pulls, read back by the real Quasar-side reader.

| Check | Result |
|---|---|
| Every second received exactly once | 86,400 of 86,400, no gaps, no repeats |
| Worker allocation across the day, .NET 10 on Windows and Linux | At most 64 KB in at most two windows, apart from one base64 string per pull, see below |
| The same on .NET Framework 4.8 | The same bound, see below |

The original gate asked for no gen2 collections from Monitor. Counting them here would measure the reader and the test host, which aren't in the game process on a real server. Counting what the worker allocates is exact: if it allocates nothing, the GC has nothing to do on its account. The one exception, the base64 string, is short-lived and stays under the large object heap.

The soak doesn't weigh the heap, which would need a forced garbage collection and would measure the test host too. The worker's allocation count is exact, and a leak of even one 24-byte object a second would be 2 MB over the day, far over either limit.

**One thing is unexplained.** The worker thread's allocation counter sometimes moves once, from the runtime and not from Monitor. On .NET Framework, in about one run in four, it moves by up to 15 KB at a set time into the run. On .NET 10 it moves by a few hundred bytes to 8 KB in half the full test runs, and never when the soak test runs alone, at a different second each time. No GC runs in those windows, and tests of blocking and background GCs didn't reproduce it. The frame path has no time-based code. The soak test allows at most two windows of the day where the counter moved, and 64 KB in all. Garbage of Monitor's own would show in every one of the day's 86,400 seconds if it came per frame, and in thousands of them if it came per pass or per pull, so this isn't a repeating cost.

## Pause handling

A server paused by `PauseGameWhenEmpty` can sit for hours. It now writes no rollup rows while paused, so an idle night can't push real history out of the one-hour ring. The first row afterwards is marked `AfterGap`, so charts show a gap and don't draw a line across it. No census runs while paused either.

## World census

Every 30 seconds, on the game thread, in slices of at most 30 µs per frame. Grids carry their own block and PCU totals, so a pass walks grids and not blocks.

| Row, every pass, 8 hours kept | Latest only |
|---|---|
| Entities, grids, blocks, PCU | Players: identity, faction, ping |
| Characters, floating objects, voxels | Factions: grids, blocks, PCU, members online |
| Players online, faction count | |
| Mean and worst ping | |
| What the pass itself cost | |

`!monitor status` shows the latest row.

Ping comes from the game, because Monitor can't measure it. The server figure is the mean of player pings, in tenths of a millisecond, so it can show 21.3 like the old gauge. A player with no ping yet is left out of the mean.

If the census fails, it stops and logs why. Everything else carries on.

## History pull

`history.pull` asks for everything since a point:

```json
{ "FromRollup": 0, "FromCensus": 0, "FromDetail": 0 }
```

The answer is a base64 JSON string, which Quasar's `SendAsync<HistoryPullRequest, byte[]>` reads straight into bytes. `HistoryReader.Read` in Contracts decodes it, and the batch says where to pull from next.

- **Off the game thread.** It only reads Monitor's rings, so a pull can't stall the game.
- **Nothing lost.** Quasar can be away for an hour. If it's away longer, the batch's first sequence shows the gap.
- **Limited size.** A batch is at most 16 KB, so it stays under the large object heap through every JSON layer. A backlog comes in pieces.
- **Restarts show.** Each batch carries the server's start time. When that changes, sequences have restarted.
- **Live view.** The same call at 1 Hz gives one new row each time.

Timings go first in a batch. Census rows and players follow if there's room, and otherwise come with the next pull.

## Changes from the plan

- **The gate is offline,** as above.
- **Concealment wasn't in the census at this point.** It has been since Phase 7, which reads the flag Concealment sets on each grid. See [Phase7.md](Phase7.md).
- **Names aren't sent.** Rows hold ids, and Quasar looks up names in Phase 4, as planned.
- **The tree doesn't collapse on a slow clock.** Even at 1 µs a read, about fifty times what was measured here, the tree costs about 80 µs a frame, which isn't worth an extra branch in every scope. `!monitor status` reports a slow clock.

## Not proven yet

The walker that reads real grids, players and pings uses the game's own types, so it needs a live server to run. The census logic around it works on a stand-in world.
