# Live test

Runs Monitor for real, in Docker: Quasar with a managed Magnetar server, Monitor built from this repository, a world made from the game's own
templates with grids and programmable blocks running scripts, and a browser that opens every page, clicks through the features, checks what they
show, scans each page for accessibility problems and takes screenshots.

It passes only when every step passes. Nothing opens on your desktop: Quasar is published on `127.0.0.1` only, and the browser runs inside Docker.
Torch is not part of it.

## What you need

- Docker with Compose, running.
- Python 3.11 or newer.
- About 12 GB of disk for the game's dedicated server (a one-off Steam download) and about 20 GB for the images, and 6 CPUs and 12 GB of memory for the container (change them with `MONITOR_LIVE_CPUS` and `MONITOR_LIVE_MEMORY`).

Nothing else is installed on your machine. The browser tour, Playwright and axe-core, runs in Microsoft's Playwright image.

## Run it

```
python livetest.py all          # or .\Run-LiveTest.ps1 on Windows, ./run-livetest.sh on Linux and macOS
```

The first run downloads the dedicated server, which takes a while. After that a run takes about 25 minutes, most of it the server starting, a few minutes for
it to settle, and a lag incident that the test provokes. The exit code is 0 only when every step passed.

Each step on its own:

| Command | What it does |
|---|---|
| `python livetest.py doctor` | Checks Docker, Compose and Python |
| `python livetest.py ds` | Downloads the game's dedicated server (about 8 GB) into the Docker volume `monitor-livetest-ds`, once. It never downloads into a volume with another name: one that doesn't hold the server fails the step |
| `python livetest.py world` | Builds the world from the game's Empty World and Moon Base templates into `work/world` |
| `python livetest.py seed` | Stops the container, then fills Quasar's data volume with the server, its config profile and the world, and the Magnetar libraries volume |
| `python livetest.py up` | Builds Monitor in the container and starts Quasar and the server |
| `python livetest.py wait` | Waits until Monitor lists the server, then lets it settle for 150 s (a run is refused while Monitor is still starting). Fails at once if the container isn't running |
| `python livetest.py tour [step]` | Runs the browser tour and the accessibility scan. A step name runs only the steps that start with it, commas give several, and a name that no step starts with fails the run |
| `python livetest.py verify` | Fails on requests that threw in Quasar, exceptions in the Magnetar or game log, a log that is missing, or Monitor not loaded |
| `python livetest.py down` | Stops it. The volumes stay |
| `python livetest.py clean [--all]` | Removes the data volumes, and with `--all` the dedicated server download in `monitor-livetest-ds` too. A volume you named with `--ds-volume` or `MONITOR_LIVE_DS_VOLUME` always stays, `monitor-livetest-ds` too |

Options: `--ds-volume NAME` uses a dedicated server volume you already have (not `monitor-livetest-data` or `monitor-livetest-magnetar`, which
the test removes), `--port N` changes the port (default 18080), `--browser chromium|firefox|webkit` picks the browser for the tour.
`MONITOR_LIVE_DS_VOLUME`, `MONITOR_LIVE_PORT` and `MONITOR_LIVE_BROWSER` in the environment set the same.

While it is up, Quasar is at `http://127.0.0.1:18080` and you can open it yourself. Monitor is under **Monitor** in the side menu.

## What it checks

The world has 39 grids and 28 programmable blocks. The grids are of each size and kind of owner, with subgrids on rotors, wheels, landing gear and
connectors, and a moon. The programmable blocks run scripts of known cost: light and slow loops, a script that spikes, one that allocates a large
array, one that faults, and one whose size tunes to a target run time. `runner/make_world.py` holds all of it.

The server also loads one Workshop mod, WeaponCore, which the server downloads when it starts (so the first start needs an internet connection), and
the probe plugin below, which can be made to cost time. Nothing spawns by itself: cargo ships, encounters, drones and bounties are off, because
the game adds NPC ships and stations to a world after about 40 minutes, and one of them stops the server starting again from its own save.

The tour checks, with a screenshot of each:

- **Runs:** starting a run, its report, a second run, comparing with one, and the delete question (a modal dialog with focus on a button that cancels, Cancel leaving the run, confirming deleting one).
- **Inside and Patches:** looking inside `MyPhysics.Simulate`, which runs on every frame, and then inside one of the calls it made. A result with no calls fails the step. Auditing patched methods, each of which must come back timed.
- **Chat commands:** `!monitor` commands typed on Quasar's Chat page, as the server console: help, status, sim, frames, net, top grids, census, diagnose, grids (refused while a run is going), physics, and an unknown command.
- **Player commands:** `!monitor mine` and `!monitor test` for a player in the game. The server has no game client, so the probe plugin (below) puts one player inside the server, gives that player three grids with programmable blocks, and runs the commands as that player. The step checks the grid list and its rank, the wait before asking again, the refusal of an admin command, `test` with no name and with a wrong name, and a real `test` run with its result.
- **Settings:** every settings section, the Discord webhook notes (empty, bad address, saved, removed), the Advanced measurements staying on after a reload (turned off first if they were on), and the lag settings.
- **Lag incident:** a frame p95 of 1 ms trips the lag watch, which opens an incident with its evidence, worst frames and an automatic run. Only an incident that wasn't there before counts. If one from an earlier run is still going, the limit is turned off first until that one ends.
- **Every tab** of the Monitor page, at 5 minutes, 1 hour and 6 hours, and the Compare tab. The Overview, Tree, Costs, Mods, Network and World tabs must each show real figures or table rows, and a tab that couldn't read its data, or still says Loading, fails.
- **The full board:** panels, heatmap hover, row focus and drag zoom, treemap hover, open and back, the ranges, and the all-servers board.
- **Accessibility:** axe-core on each tab and on both boards, limited to Monitor's own content. A serious or critical problem fails the run. Everything it finds is in `shots/axe-report.json`.
- **The browser console:** no errors or exceptions. Run by itself, this step opens every tab and the board first.

`verify` then reads the server side: no request to Quasar threw, the Magnetar and game logs hold no exceptions, Monitor was enabled and its
commands registered.

## Where things end up

- `shots/` has the screenshots, `tour-log.txt` (one line for each step, PASS or FAIL with the reason), and `axe-report.json`. A failing step also leaves a `FAILED-<step>.png`.
- `work/` has the generated world and seed files. Both folders are ignored by git.
- The screenshots are plain PNGs. Most of the wiki's pictures in `docs/wiki/images/` show this test's server. The ones captioned "made-up data" show `samples/PreviewHost`.

## How it works

`livetest.py` starts the package in `runner/`: `__main__.py` reads the command line, `steps.py` holds the steps, `docker.py` runs the programs and
`make_world.py` builds the world. Their tests are beside them, and need no Docker: run `pytest` in this folder.
The tour's own rules on which steps run and when a run has passed are tested with `node --test "tour/*.test.mjs"`.

`docker-compose.yml` starts Quasar from `ghcr.io/cometworks/quasar` (1.8.22 or newer, so pull `latest` first if you have an older one) with three volumes (the dedicated server, Quasar's data, and the Magnetar libraries)
and this repository mounted read-only. `docker/entrypoint.sh` copies the repository inside the container, builds Monitor's Quasar plugin and its
companion there, then starts Quasar. Quasar starts the Magnetar server, and Magnetar compiles Monitor's plugin from source as it loads.

The browser tour is in `tour/`. It runs in the Playwright image on Quasar's Docker network, so it needs no browser on your machine.
`tour/package-lock.json` pins its npm packages.

### The probe plugin

`probe/` is a Magnetar plugin for this test only, and it is never published. Magnetar compiles it from source next to Monitor. It adds `!probe player`
(makes a new identity and player with the game's own calls each time it runs, and gives that player grids), `!probe as <command>` (runs a command as that player through
Magnetar's command runner, and returns what came back at once) and `!probe replies` (what the player has been sent since, such as the result of a `test`). It also has `!probe burn MS`, which makes the plugin cost that many
milliseconds in every frame until `!probe burn 0`, so there is a plugin with a cost to find. The plugin shows as "Example plugin".
It exists because Monitor answers `mine` and `test` only for a player who is in the game, and a container has no game client.

### The steps that make the wiki's examples

Two steps are not part of the default run. Name them to run them, with `python livetest.py tour <step>`.

- `examples` runs the commands that the wiki's guides show, with each option on its own, and saves every reply as text in `shots/examples/`. A reply that is already saved is kept, so a run that stopped part way can be run again. When all of them are already there, the step says NOTHING NEW. Delete the folder to take them all again. `examples-burn` first makes the example plugin cost 2 ms in every frame, with the probe's `!probe burn 2`, so the plugin lists have something in them.
- `views` takes the screens the guides show: the Costs tab for every list, a mod opened on the Mods tab, the Tree, the Entities page, every settings section, and Look inside on the example plugin's method. `views-compare` takes the Compare tab between the last two minutes and the four before them, and checks that the figures show.

The replies in the wiki's guides come from these.

## Not covered

Posting to Discord, because there is no real webhook: only saving, refusing and removing one is checked. `mine` and `test` run for a player the probe
made inside the server, not for a connected game client, so the network side of a real player joining is not part of this test. The Universe view, because that needs a Quasar cluster. Torch.
