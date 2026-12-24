# Copyright (c) 2026 SentorX
"""The steps of the live test."""

from __future__ import annotations

import http.client
import json
import os
import platform
import re
import shlex
import shutil
import time
from dataclasses import dataclass
from pathlib import Path

from . import make_world
from .docker import (
    docker,
    fail,
    in_container,
    own,
    say,
    try_compose,
    try_docker,
    volume_exists,
)

HERE = Path(__file__).resolve().parent.parent
REPO = HERE.parent.parent
WORK = HERE / "work"
SHOTS = HERE / "shots"

# Workshop mods for the server to download. A profile lists only Workshop mods.
# WeaponCore is a large script mod, so the mod lists, the Mods tab and Look inside have
# a real mod to show.
MODS = [{"workshopId": 3154371364, "displayName": "WeaponCore", "isDependency": False}]

NEEDS_PYTHON = (3, 11)
NETWORK = "monitor-livetest_default"
DS_APP = "298740"
DS_VOLUME = "monitor-livetest-ds"
DATA_VOLUME = "monitor-livetest-data"
MAGNETAR_VOLUME = "monitor-livetest-magnetar"
BROWSERS = ("chromium", "firefox", "webkit")
CONTAINER = "monitor-livetest"
SERVER = "monitorlive"
SETTLE_SECONDS = 150
LISTED_WITHIN_SECONDS = 1800

QUASAR_IMAGE = os.environ.get("QUASAR_IMAGE", "ghcr.io/cometworks/quasar:latest")
MAGNETAR_IMAGE = os.environ.get("MAGNETAR_IMAGE", "ghcr.io/cometworks/magnetar:latest")
STEAMCMD_IMAGE = os.environ.get("STEAMCMD_IMAGE", "steamcmd/steamcmd:latest")
PLAYWRIGHT_IMAGE = os.environ.get(
    "PLAYWRIGHT_IMAGE", "mcr.microsoft.com/playwright:v1.65.1-noble"
)

# What the log search prints when a log is missing or can't be read.
NO_INFO_LOG = "NO_INFO_LOG"
NO_GAME_LOG = "NO_GAME_LOG"

# What the server's log is searched for, the word the search prints when it is missing,
# and the problem that is.
LOG_CHECKS = (
    (
        "Enabled Plugins:.*Monitor (f58cf508",
        "NOT_ENABLED",
        "the Magnetar server did not enable Monitor",
    ),
    (
        "Registered 1 command module(s) from Monitor",
        "NO_COMMANDS",
        "Monitor registered no commands on the Magnetar server",
    ),
    (
        "Enabled Plugins:.*Example plugin",
        "NO_PROBE",
        "the test's probe plugin did not load, and the player commands need it",
    ),
    (
        "Registered 1 command module(s) from Example plugin",
        "NO_COMMANDS_OF_PROBE",
        "the test's probe plugin registered no commands",
    ),
)


@dataclass(frozen=True)
class Options:
    """What the command line can change.

    A volume can be named that has the default's name, and is the user's own then too.
    """

    ds_volume: str = DS_VOLUME
    ds_named: bool = False
    browser: str = "chromium"
    port: int = 18080


# ---- Getting ready


def missing_tools() -> list[str]:
    """Return what this machine lacks for the test."""
    problems = []
    major, minor, _ = platform.python_version_tuple()
    if (int(major), int(minor)) < NEEDS_PYTHON:
        problems.append("Python 3.11 or newer is needed.")
    if not shutil.which("docker"):
        problems.append("Docker is not installed or not on the PATH.")
    elif try_docker("compose", "version").code:
        problems.append('Docker Compose (the "docker compose" command) is missing.')
    elif try_docker("info").code:
        problems.append("Docker is installed but not running.")
    return problems


def report(problems: list[str]) -> None:
    """Say each problem, and stop the test if there are any."""
    for problem in problems:
        say(f"PROBLEM: {problem}")
    if problems:
        raise SystemExit(1)


def doctor() -> None:
    """Check the tools the test needs."""
    report(missing_tools())
    say("tools are fine")


def ds_ready(options: Options) -> bool:
    """Tell whether the dedicated server is downloaded.

    A look that fails stops the test, or it would read as a server that isn't there.
    """
    if not volume_exists(options.ds_volume):
        return False
    worlds = "/ds/Content/CustomWorlds"
    script = (
        f'if test -d "{worlds}/Empty World" && test -d "{worlds}/Moon Base"; '
        "then echo READY; else echo MISSING; fi"
    )
    mounts = [f"{options.ds_volume}:/ds:ro"]
    look = try_docker(*in_container(QUASAR_IMAGE, script, mounts))
    words = look.output.split()
    if look.code or ("READY" in words) == ("MISSING" in words):
        fail(f"volume {options.ds_volume} could not be looked at: {look.why}")
    return "READY" in words


def ds(options: Options) -> None:
    """Download the dedicated server, once."""
    volume = options.ds_volume
    if ds_ready(options):
        say(f"the dedicated server is in volume {volume}")
        return
    if volume != DS_VOLUME:
        fail(
            f"volume {volume} does not hold the game's dedicated server, and the test"
            f" downloads only into its own volume, {DS_VOLUME}. Name a volume that has"
            " it, or leave --ds-volume and MONITOR_LIVE_DS_VOLUME out."
        )
    say(f"downloading the game's dedicated server (app {DS_APP}) into volume {volume}.")
    say("This is about 8 GB and takes a while.")
    docker("volume", "create", volume)
    # The server is a Windows depot, so the platform is forced. Anonymous login is
    # allowed for it.
    steam = "+@sSteamCmdForcePlatformType windows +force_install_dir /ds"
    update = f"+login anonymous +app_update {DS_APP} validate +quit"
    mount = f"{volume}:/ds"
    download = ("run", "--rm", "-v", mount, STEAMCMD_IMAGE)
    commands = (*steam.split(), *update.split())
    result = try_docker(*download, *commands, capture=False)
    if result.code or not ds_ready(options):
        fail(
            "the download did not finish."
            ' Run "python livetest.py ds" again to resume it.'
        )
    say("the dedicated server is downloaded")


def empty_folder(path: Path) -> None:
    """Make a folder that holds nothing, whatever a container left in it."""
    own(path, QUASAR_IMAGE)
    shutil.rmtree(path, ignore_errors=True)
    path.mkdir(parents=True, exist_ok=True)


def world(options: Options) -> None:
    """Build the world from the game's own templates."""
    if not ds_ready(options):
        fail(
            "the dedicated server is not downloaded yet:"
            ' run "python livetest.py ds" first.'
        )
    templates = WORK / "templates"
    empty_folder(templates)
    empty = '"/ds/Content/CustomWorlds/Empty World/"'
    moon = '"/ds/Content/CustomWorlds/Moon Base/PC/"'
    # Only the Moon Base has terrain, so the Empty World's is copied if there is any.
    copy = (
        "set -e; mkdir -p /out; "
        f"cp {empty}SANDBOX_0_0_0_.sbs {empty}Sandbox*.sbc /out/; "
        f"cp {moon}SANDBOX_0_0_0_.sbs /out/moon.sbs; "
        "shopt -s nullglob; "
        f'for terrain in {empty}*.vx2 {moon}*.vx2; do cp "$terrain" /out/; done'
    )
    mounts = [f"{options.ds_volume}:/ds:ro", f"{templates}:/out"]
    result = try_docker(*in_container(QUASAR_IMAGE, copy, mounts))
    if result.code:
        fail(f"the game's templates could not be copied: {result.why}")
    own(templates, QUASAR_IMAGE)
    if not any(templates.glob("Moon-*.vx2")):
        fail("the game's Moon Base template has no terrain for its moon (Moon-*.vx2)")
    out = WORK / "world"
    shutil.rmtree(out, ignore_errors=True)
    try:
        grids, blocks = make_world.build(templates, templates / "moon.sbs", out)
    except (OSError, ValueError) as error:
        fail(f"building the world failed: {error}")
    say(f"world written to {out}: {grids} grids, {blocks} programmable blocks")


def manifest_id(manifest: Path) -> str:
    """Return the id in a plugin's manifest."""
    text = manifest.read_text(encoding="utf-8-sig")
    match = re.search(r"<Id>\s*([^<\s]+)\s*</Id>", text)
    if match is None:
        fail(f"{manifest} has no <Id>")
    return match.group(1)


def seed_files(plugin_id: str, probe_id: str) -> dict[str, object]:
    """Return what Quasar's pages would write if you set the server up by hand.

    The probe is a plugin of the test only: the server has no game client, so it makes
    one player inside the server for the player commands.
    """
    monitor_folder = {
        "name": "Monitor",
        "folderPath": "/plugins/Monitor",
        "dataFile": "Monitor.xml",
        "pluginId": plugin_id,
        "debugBuild": False,
    }
    probe_folder = {
        "name": "Example plugin",
        "folderPath": "/plugins/Monitor/tests/LiveTest/probe",
        "dataFile": "LiveProbe.xml",
        "pluginId": probe_id,
        "debugBuild": False,
    }
    # Nothing may spawn by itself: after about 40 minutes the game adds NPC ships and
    # stations to a world, which changes what the test reads, and one of them holds an
    # oxygen generator that stops the server starting again from its own save. Global
    # encounters (grids named GE_...) have a setting of their own, a cap of 0. Oxygen is
    # on, so a generator in the save cannot block a start whatever else spawns.
    session = {
        "onlineMode": 3,
        "cargoShipsEnabled": False,
        "enableEncounters": False,
        "enablePlanetaryEncounters": False,
        "enableDrones": False,
        "enableBountyContracts": False,
        "globalEncounterCap": 0,
        "enableOxygen": True,
    }
    profile = {
        "configProfileId": SERVER,
        "name": "MonitorLive",
        "sessionSettings": session,
        "plugins": [
            {"pluginId": plugin_id, "displayName": "Monitor"},
            {"pluginId": probe_id, "displayName": "Example plugin"},
        ],
        "mods": MODS,
        "offeredDefaultPlugins": [],
    }
    server = {
        "uniqueName": SERVER,
        "displayName": "MonitorLive",
        "inGameServerName": "Monitor live test",
        "inGameWorldName": "MonitorLive",
        "goalState": 1,
        "autoStart": True,
        "configProfileId": SERVER,
        "worldSaveName": "World",
        "worldTemplateId": "",
        "serverPort": 27016,
    }
    return {
        "dev-folders.json": [monitor_folder, probe_folder],
        f"ConfigProfiles/{SERVER}/profile.json": profile,
        f"Magnetars/{SERVER}/server.json": server,
    }


def seed(options: Options) -> None:
    """Fill Quasar's data volume with the server, its profile and the world.

    The test is stopped first: Docker keeps a volume that a container still has.
    """
    world_dir = WORK / "world"
    if not world_dir.is_dir():
        fail('there is no world yet: run "python livetest.py world" first.')
    plugin_id = manifest_id(REPO / "Monitor.xml")
    probe_id = manifest_id(HERE / "probe" / "LiveProbe.xml")
    seed_dir = WORK / "seed"
    shutil.rmtree(seed_dir, ignore_errors=True)
    for name, value in seed_files(plugin_id, probe_id).items():
        path = seed_dir / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(value, indent=1), encoding="utf-8", newline="\n")
    saves = seed_dir / "Magnetars" / SERVER / "DedicatedServer" / "Saves"
    shutil.copytree(world_dir, saves / "World")

    stop(options)
    for name in (DATA_VOLUME, MAGNETAR_VOLUME):
        remove_volume(name)
        docker("volume", "create", name)
    mounts = [f"{DATA_VOLUME}:/data", f"{seed_dir}:/seed:ro"]
    docker(*in_container(QUASAR_IMAGE, "cp -r /seed/. /data/", mounts))

    # The Magnetar libraries the companion is built against, taken from Magnetar's own
    # image.
    libraries = WORK / "magnetar"
    empty_folder(libraries)
    holder = "monitor-livetest-sdk"
    try_docker("rm", "-f", "-v", holder)
    docker("create", "--name", holder, MAGNETAR_IMAGE)
    docker("cp", f"{holder}:/opt/magnetar/Libraries", str(libraries))
    own(libraries, QUASAR_IMAGE)
    docker("rm", "-v", holder)
    mounts = [f"{MAGNETAR_VOLUME}:/magnetar", f"{libraries}:/from:ro"]
    docker(*in_container(QUASAR_IMAGE, "cp -r /from/. /magnetar/", mounts))
    say("Quasar's data volume holds the server, its profile and the world")


# ---- Running it


def compose_settings(options: Options) -> dict[str, str]:
    """Return what docker-compose.yml reads from the environment."""
    return {
        "MONITOR_LIVE_DS_VOLUME": options.ds_volume,
        "MONITOR_LIVE_PORT": str(options.port),
        "QUASAR_IMAGE": QUASAR_IMAGE,
    }


def up(options: Options) -> None:
    """Build Monitor in the container, and start Quasar and the server."""
    for name in (DATA_VOLUME, MAGNETAR_VOLUME, options.ds_volume):
        if not volume_exists(name):
            fail(f"volume {name} is missing: run ds, world and seed first.")
    # A Windows checkout may have turned the script's line endings into CRLF, which bash
    # in the container cannot run. It is copied with LF.
    entry = WORK / "entry"
    entry.mkdir(parents=True, exist_ok=True)
    script = (HERE / "docker" / "entrypoint.sh").read_bytes()
    (entry / "entrypoint.sh").write_bytes(script.replace(b"\r\n", b"\n"))
    file = HERE / "docker-compose.yml"
    settings = compose_settings(options)
    result = try_compose(file, settings, "up", "-d", "--force-recreate")
    if result.code:
        why = (result.errors or result.output).strip()[-600:]
        fail(f"docker compose up failed: {why}")
    say(f"Quasar is starting at http://127.0.0.1:{options.port}")
    say("Monitor builds first, then the server loads the world")


def lists_a_server(port: int) -> bool:
    """Tell whether Monitor's board has a server on it yet."""
    connection = http.client.HTTPConnection("127.0.0.1", port, timeout=10)
    try:
        connection.request("GET", "/api/monitor/board?minutes=5")
        response = connection.getresponse()
        board: object = json.loads(response.read())
    except (OSError, http.client.HTTPException, ValueError):
        return False
    finally:
        connection.close()
    return isinstance(board, dict) and bool(board.get("servers"))


def check_running() -> None:
    """Stop the test if its container is not running."""
    form = "{{.State.Running}}"
    look = try_docker("container", "inspect", "-f", form, CONTAINER)
    if look.output.strip() != "true":
        fail(f"container {CONTAINER} is not running. See: docker logs {CONTAINER}")


def wait(options: Options) -> None:
    """Wait until Monitor lists the server and has settled."""
    say("waiting for Monitor to list the server")
    until = time.monotonic() + LISTED_WITHIN_SECONDS
    while time.monotonic() < until:
        text = try_docker("logs", CONTAINER).text
        if "error CS" in text or "Build FAILED" in text:
            fail(
                f"Monitor did not build in the container. See: docker logs {CONTAINER}"
            )
        check_running()
        if lists_a_server(options.port):
            say(f"listed. Letting the server settle for {SETTLE_SECONDS} s,")
            say("because a run is refused while Monitor is still starting.")
            time.sleep(SETTLE_SECONDS)
            check_running()
            say("ready")
            return
        time.sleep(10)
    fail(f"the server was not listed in time. See: docker logs {CONTAINER}")


def written_at(path: Path) -> int | None:
    """Return when a file was last written, or None if it is not there."""
    return path.stat().st_mtime_ns if path.exists() else None


def tour(options: Options, step: str = "") -> None:
    """Open every page in a browser, take screenshots and scan with axe-core."""
    SHOTS.mkdir(parents=True, exist_ok=True)
    say(f"running the tour in {options.browser} (Playwright, in Docker)")
    say(f"with the accessibility scan (axe-core); screenshots go to {SHOTS}")
    form = "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}"
    address = docker("inspect", "-f", form, CONTAINER).output.strip()
    if not address:
        fail(
            f'container {CONTAINER} is not running: run "python livetest.py up" first.'
        )
    only = shlex.quote(step) if step else ""
    script = (
        "set -e; mkdir -p /run/tour && cd /run/tour"
        " && cp /tour/package.json /tour/package-lock.json ."
        " && npm ci --no-audit --no-fund --loglevel=error"
        f" && cp /tour/*.mjs . && node tour.mjs /shots {only}"
    )
    place = ("--rm", "--ipc=host", "--network", NETWORK)
    browser = f"MONITOR_LIVE_BROWSER={options.browser}"
    says = ("-e", f"BASE=http://{address}:8080", "-e", browser)
    folders = ("-v", f"{HERE / 'tour'}:/tour:ro", "-v", f"{SHOTS}:/shots")
    start = ("bash", "-c", script)
    log = SHOTS / "tour-log.txt"
    before = written_at(log)
    code = try_docker(
        "run", *place, *says, *folders, PLAYWRIGHT_IMAGE, *start, capture=False
    ).code
    own(SHOTS, QUASAR_IMAGE)
    logged = written_at(log) not in (None, before)
    if logged:
        say(f"what each step did: {log}")
        say(f"accessibility findings: {SHOTS / 'axe-report.json'}")
    elif before is not None:
        say(f"this run wrote no log. {log} is from an earlier one")
    if code:
        fail(f"the tour failed (exit code {code})")
    if not logged:
        fail("the tour ended without writing its log")


# ---- What the server side says


def unhandled(text: str) -> list[str]:
    """List the requests that threw something Quasar didn't expect.

    That is an error inside one of Monitor's operations, say. Monitor's pages run in the
    browser, so an error in a page itself is in the browser's console, which the tour
    checks. ASP.NET Core begins each of its lines about a request that threw with these
    words, whether it or Quasar's error page answered. The exception comes after them.
    """
    lines = text.splitlines()
    return [
        " ".join(part.strip() for part in lines[at : at + 2])[:400]
        for at, line in enumerate(lines)
        if "An unhandled exception" in line
    ]


def log_script() -> str:
    """Return the bash script that searches the server's logs."""
    searches = "".join(
        f'grep -q {shlex.quote(text)} "$info" || echo {word}; '
        for text, word, _ in LOG_CHECKS
    )
    return (
        f'd=/data/Magnetars/{SERVER}; info="$d/Magnetar/info.log"; '
        f'if [ -r "$info" ]; then {searches}else echo {NO_INFO_LOG}; fi; '
        'games=("$d"/DedicatedServer/SpaceEngineersDedicated*.log); '
        f'for log in "${{games[@]}}"; do [ -r "$log" ] || echo {NO_GAME_LOG}; done; '
        'n=$(cat "$info" "${games[@]}" 2>/dev/null | grep -ci exception); '
        "echo EXCEPTIONS=$n"
    )


def log_problems(output: str) -> list[str]:
    """Return the problems in what log_script wrote."""
    lines = output.split()
    problems = [problem for _, word, problem in LOG_CHECKS if word in lines]
    if NO_INFO_LOG in lines:
        problems.append("the Magnetar log is missing or could not be read")
    if NO_GAME_LOG in lines:
        problems.append("the game log is missing or could not be read")
    if not lines:
        problems.append("the search of the server's logs said nothing")
    elif "EXCEPTIONS=0" not in lines:
        problems.append(f"the Magnetar or game log holds exceptions: {lines[-1]}")
    return problems


def verify() -> None:
    """Fail if the server side shows a problem."""
    logs = docker("logs", CONTAINER)
    found = docker("exec", CONTAINER, "bash", "-c", log_script())
    problems = [f"a request to Quasar threw: {line}" for line in unhandled(logs.text)]
    report(problems + log_problems(found.output))
    say("the server side is clean: no request to Quasar threw,")
    say("no exceptions in the Magnetar and game logs,")
    say("Monitor loaded and its commands registered")


# ---- Stopping


def stop(options: Options) -> None:
    """Bring the container down, and stop the test if that fails."""
    file = HERE / "docker-compose.yml"
    result = try_compose(file, compose_settings(options), "down")
    if result.code:
        fail(f"docker compose down failed: {result.why}")


def remove_volume(name: str) -> None:
    """Remove a volume if it is there, and stop the test if it stays."""
    result = try_docker("volume", "rm", "-f", name)
    if result.code or volume_exists(name):
        why = result.why or "Docker still has it"
        fail(f"volume {name} could not be removed: {why}")


def down(options: Options) -> None:
    """Stop it. The volumes stay."""
    stop(options)
    say("stopped. The volumes are kept.")


def clean(options: Options, *, everything: bool) -> None:
    """Remove the data volumes, and with everything the test's own download too.

    A dedicated server volume that the user named is theirs, and always stays.
    """
    stop(options)
    names = [DATA_VOLUME, MAGNETAR_VOLUME]
    theirs = options.ds_named or options.ds_volume != DS_VOLUME
    if everything and not (theirs and options.ds_volume == DS_VOLUME):
        names.append(DS_VOLUME)
    for name in names:
        remove_volume(name)
    say(f"removed the volumes {', '.join(names)}")
    if everything and theirs:
        say(f"volume {options.ds_volume} is your own, so it stays")
    for folder in (WORK, SHOTS):
        if not own(folder, QUASAR_IMAGE):
            fail(f"{folder} could not be given back to you, so it is not cleaned")
    shutil.rmtree(WORK, ignore_errors=True)
    if WORK.exists():
        fail(f"{WORK} could not be deleted")
    say(f"removed {WORK}")
