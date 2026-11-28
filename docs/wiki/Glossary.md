# Glossary

| Word | Meaning |
|---|---|
| All other, All other types | The time of every row a background total left out of a list, kept as one more row so the list adds up to its real total. Only the Costs tab's top chart shows it. |
| Alone | (`physics` only) How long one physics cluster takes when it steps alone, with all physics threads for itself. Use it to rank clusters. |
| Armor and other simple blocks | Blocks with no logic, such as armor. The game doesn't count these by type, so Monitor counts them as every block that isn't in a type. |
| Audit | A measurement on the Patches tab that splits a patched method's time into plugin prefixes, the original method and plugin postfixes. |
| Background total | Every 30 seconds, Monitor adds up what it measured in the background. These numbers cost almost nothing. They are good for trends. |
| Baseline | What is normal for a server at each hour of the day. Quasar learns it from history. |
| Block type | The game's kind of block, such as "Assembler". Every size and mod of that kind counts as one type. |
| Calls/f | Calls per frame. |
| Census | Monitor's count of players, factions, grids, blocks by type, PCU and more. A pass runs every 30 seconds. `!monitor census` shows the latest one. |
| Class name | The game's code name for a kind of block or object, such as MyShipDrill. Block types in runs, and `--block`, use it. |
| Cluster (physics) | A group of physics objects close together. The physics engine steps each cluster as one unit. |
| Cluster (Quasar) | A group of servers that Quasar runs together, each one a node. Monitor shows each node as its own server. |
| Concealed grid | A grid that a concealment plugin has stopped. It costs almost nothing. |
| Cooldown | The least time between two lag trips, spikes included, whether or not a run follows. 5 minutes by default. |
| Debug logs | A setting that makes Monitor write its info and warning lines to the logs. Off by default. Then only errors and the notes an admin must always see, such as who started a run, are written. |
| Detail | How much Monitor measures in the background: `grouped`, `everything` or `off`. |
| Drifted | A game update changed the code Monitor patches. Monitor still times it, but some calls may be missed there. `!monitor health` lists them. |
| Drill | Looking inside one method by timing everything it calls. `!monitor drill`, or the Inside tab. |
| EOS | Epic Online Services, a network layer some players connect through. It doesn't report queued data, so those players show a queue of 0. |
| Evidence | What Monitor keeps on a lag trip: the slowest frames just before, the slowest single calls, and a run. |
| Fingerprint | A short hash of a game method's code. When a game update changes the method, its fingerprint changes, and Monitor marks the patch site as drifted. |
| Frame | One step of the game. The server tries to run 60 frames each second. |
| Frame (column) | Main time as a share of the average frame. |
| Frame budget | The time one frame may take: 16.67 ms. If frames take longer, the game slows down. |
| Game thread | The one thread that runs each frame. Also called the main thread. If it is slow, the frame is slow. |
| GC | Garbage collection: the .NET runtime freeing unused memory. A gen 2 collection can pause the server. |
| GC mode | The server's .NET garbage collection setting: Server or Workstation, then the latency mode, such as SustainedLowLatency. It shows how the runtime trades pauses against memory and CPU, which matters when garbage collection pauses show up as lag. |
| Gen 0/1/2 | How many garbage collections of each generation ran. Gen 0 and gen 1 are small and quick. Gen 2 is the full one, and it can pause the server. |
| Grace window | The seconds after a player spawns during which a spike is a join hitch, not lag. 15 seconds by default. |
| Incident | A record of one lag event in Quasar, from its start to its end, with the evidence. |
| Join hitch | One long frame just after a player's character spawns, while the game loads asteroid voxel files. Not counted as lag. |
| Lag | The game runs slower than normal. Sim speed falls below 1.00. |
| Lag trip | Monitor decides that the server is lagging. A trip can start a run and send alerts. After one, sim speed has to recover before there can be another. |
| Left alone | Monitor found this call but didn't patch it, because the code around it wasn't in a shape it could rewrite safely. Nothing is measured there. |
| Main | Time on the game thread, in ms per frame. The time that can slow a frame. |
| Main waiting | In a run: how long the game thread waited for worker threads, per frame. |
| Main, Worker, Mixed | Where the time of something went: on the game thread, on worker threads, or on both. |
| Marker | A dashed line on a chart that marks an event, such as a save, a restart or a lag trip. |
| ms | Millisecond: one thousandth of a second. |
| ms/f | Milliseconds per frame. The average time something takes in each frame. |
| On | The chat column for the thread label: `M`, `W`, `M+W` or `-`. |
| p50, p95, p99 | Frame time percentiles. p95 is the time that 95% of frames stay under. |
| Parallel work | In a run: time on worker threads in the game's parallel updates, added up over all workers, per frame. Not frame time. |
| Patch site | One call target inside one game method that Monitor's patch times. A site can cover the same call more than once in that method. |
| Patch, prefix, postfix, transpiler | Ways a plugin changes a game method while the server runs. A prefix is the plugin's code that runs before the method, a postfix runs after it, and a transpiler rewrites the method's own code. |
| PatchCheck | A separate tool that checks Monitor's patch sites against a game build, without running a server. Only developers need it. |
| PCU | Performance cost units: the game's own measure of how heavy blocks are. |
| Peak | The slowest single call in a row, in ms. |
| Queue | (`net` only) Data waiting to be sent to a player. If it keeps growing, that player cannot receive data fast enough. |
| Rank | (`mine` only) Where a grid stands among all grids, for example 12/340, which means 11 of 340 grids cost more. |
| Recovered above | The sim speed the server has to get back above after a lag trip, before Monitor can trip again. 0.95 by default. An incident closes on it too. |
| RPC | A network message that asks the server (or a client) to run a method. |
| Run | Monitor times every call on the server for a few seconds. The most exact answer. |
| Sample | A background total that Monitor keeps for the API: every 2 minutes, or every minute during low sim speed. |
| SeenShare | (API) The share of background totals a row appeared in. |
| Self | (Tree tab) Time in a part that the parts inside it do not explain. |
| Session component | Code that runs once per frame for the whole world. Many mods use these. |
| Sim speed | How fast the game runs, compared with normal. 1.00 is full speed. 0.50 is half speed. |
| Spike | One frame that takes a very long time, for example one second. |
| Station | A grid that can't move. Every other grid is a ship or another moving grid. |
| Thread change | Something's time moved between the game thread and worker threads and stayed there for two background totals. |
| Timing cost | In a run: how much Monitor's timing added to each frame. |
| Webhook | An address that lets Monitor post messages to a Discord channel without a bot. |
| Work | Time on worker threads, in ms per frame, added up over all workers. It can be more than a whole frame. |
| Worker thread | A helper thread. The game gives some work to worker threads so that it runs at the same time on other CPU cores. |
