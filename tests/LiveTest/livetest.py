#!/usr/bin/env python3
"""Runs Monitor for real: Quasar with a managed Magnetar server in Docker, a world with programmable blocks running scripts, and a
headless browser that opens every page and takes screenshots. Nothing opens on your desktop, and Quasar listens on 127.0.0.1 only.

    python livetest.py doctor        checks the tools this needs
    python livetest.py ds            downloads the game's dedicated server into a Docker volume, once (about 8 GB)
    python livetest.py world         builds the world from the game's own Empty World and Moon Base templates
    python livetest.py seed          fills Quasar's data volume with the server, its config profile and the world
    python livetest.py up            builds Monitor in the container and starts Quasar and the server
    python livetest.py wait          waits until Monitor lists the server and has settled
    python livetest.py tour [step]   opens every page and takes screenshots into shots/ and scans every page with axe-core (a step name runs only the steps that start with it; commas give several)
    python livetest.py verify        fails if the server side shows a problem: Quasar circuit errors, Magnetar exceptions, Monitor not loaded
    python livetest.py down          stops it; the volumes stay
    python livetest.py clean [--all] removes the data and Magnetar volumes, and the dedicated server too with --all
    python livetest.py all           doctor, ds, world, seed, up, wait, tour, verify (exit code 0 only when everything passed)

Options: --ds-volume NAME uses a dedicated server volume you already have, --port N changes the port (default 18080),
--browser chromium|firefox|webkit picks the browser for the tour (default chromium).
Needs Docker with Compose and Python 3.9 or newer. The browser tour runs in Docker, so nothing else is installed.
"""
import json
import os
import shutil
import subprocess
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))

# Workshop mods for the server to download. A profile lists only Workshop mods. WeaponCore is a large script mod, so the mod lists, the Mods tab
# and Look inside have a real mod to show.
MODS = [{'workshopId': 3154371364, 'displayName': 'WeaponCore', 'isDependency': False}]
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
WORK = os.path.join(HERE, 'work')
SHOTS = os.path.join(HERE, 'shots')

QUASAR_IMAGE = os.environ.get('QUASAR_IMAGE', 'ghcr.io/cometworks/quasar:latest')
MAGNETAR_IMAGE = os.environ.get('MAGNETAR_IMAGE', 'ghcr.io/cometworks/magnetar:latest')
STEAMCMD_IMAGE = os.environ.get('STEAMCMD_IMAGE', 'steamcmd/steamcmd:latest')
PLAYWRIGHT_IMAGE = os.environ.get('PLAYWRIGHT_IMAGE', 'mcr.microsoft.com/playwright:v1.65.1-noble')
NETWORK = 'monitor-livetest_default'
DS_APP = '298740'
DATA_VOLUME = 'monitor-livetest-data'
MAGNETAR_VOLUME = 'monitor-livetest-magnetar'
CONTAINER = 'monitor-livetest'
SERVER = 'monitorlive'
SETTLE_SECONDS = 150

options = {'ds_volume': os.environ.get('MONITOR_LIVE_DS_VOLUME', 'monitor-livetest-ds'), 'browser': os.environ.get('BROWSER', 'chromium'),
           'port': int(os.environ.get('MONITOR_LIVE_PORT', '18080'))}


def say(text):
    print(f'[livetest] {text}', flush=True)


def docker(*args, check=True, capture=True):
    result = subprocess.run(['docker', *args], capture_output=capture, text=True, encoding='utf-8', errors='replace')
    if check and result.returncode:
        sys.exit(f'docker {" ".join(args[:3])} failed: {(result.stderr or result.stdout or "").strip()[-400:]}')
    return result


def compose(*args, check=True):
    env = dict(os.environ, MONITOR_LIVE_DS_VOLUME=options['ds_volume'], MONITOR_LIVE_PORT=str(options['port']), QUASAR_IMAGE=QUASAR_IMAGE)
    result = subprocess.run(['docker', 'compose', '-f', os.path.join(HERE, 'docker-compose.yml'), *args], env=env, capture_output=True, text=True,
                            encoding='utf-8', errors='replace')
    if check and result.returncode:
        sys.exit(f'docker compose {" ".join(args)} failed: {(result.stderr or result.stdout).strip()[-600:]}')
    return result


def volume_exists(name):
    return docker('volume', 'inspect', name, check=False).returncode == 0


def run_in(image, script, mounts, check=True):
    cmd = ['run', '--rm', '--entrypoint', 'bash']
    for mount in mounts:
        cmd += ['-v', mount]
    return docker(*cmd, image, '-c', script, check=check)


# ---- Steps

def own(path):
    """Gives a folder that a container wrote into back to the user running this, so it can be deleted. Only where files have owners."""
    if not hasattr(os, 'getuid') or os.getuid() == 0 or not os.path.exists(path):
        return
    docker('run', '--rm', '--entrypoint', 'chown', '-v', f'{path}:/own', QUASAR_IMAGE, '-R', f'{os.getuid()}:{os.getgid()}', '/own', check=False)



def doctor():
    problems = []
    if sys.version_info < (3, 9):
        problems.append('Python 3.9 or newer is needed.')
    if not shutil.which('docker'):
        problems.append('Docker is not installed or not on the PATH.')
    elif docker('compose', 'version', check=False).returncode:
        problems.append('Docker Compose (the "docker compose" command) is missing.')
    elif docker('info', check=False).returncode:
        problems.append('Docker is installed but not running.')
    for problem in problems:
        say('PROBLEM: ' + problem)
    if problems:
        sys.exit(1)
    say('tools are fine')


def ds_ready():
    if not volume_exists(options['ds_volume']):
        return False
    probe = run_in(QUASAR_IMAGE, 'test -d "/ds/Content/CustomWorlds/Empty World" && test -d "/ds/Content/CustomWorlds/Moon Base"',
                   [f'{options["ds_volume"]}:/ds:ro'], check=False)
    return probe.returncode == 0


def ds():
    if ds_ready():
        say(f'the dedicated server is in volume {options["ds_volume"]}')
        return
    say(f'downloading the game\'s dedicated server (app {DS_APP}) into volume {options["ds_volume"]}. This is about 8 GB and takes a while.')
    docker('volume', 'create', options['ds_volume'])
    # The server is a Windows depot, so the platform is forced. Anonymous login is allowed for it.
    result = subprocess.run(['docker', 'run', '--rm', '-v', f'{options["ds_volume"]}:/ds', STEAMCMD_IMAGE,
                             '+@sSteamCmdForcePlatformType', 'windows', '+force_install_dir', '/ds', '+login', 'anonymous',
                             '+app_update', DS_APP, 'validate', '+quit'])
    if result.returncode or not ds_ready():
        sys.exit('the download did not finish. Run "python livetest.py ds" again to resume it.')
    say('the dedicated server is downloaded')


def world():
    if not ds_ready():
        sys.exit('the dedicated server is not downloaded yet: run "python livetest.py ds" first.')
    templates = os.path.join(WORK, 'templates')
    own(templates)
    shutil.rmtree(templates, ignore_errors=True)
    os.makedirs(templates, exist_ok=True)
    copy = ('mkdir -p /out && cp "/ds/Content/CustomWorlds/Empty World/"SANDBOX_0_0_0_.sbs "/ds/Content/CustomWorlds/Empty World/"Sandbox*.sbc /out/ && '
            'cp "/ds/Content/CustomWorlds/Empty World/"*.vx2 /out/ 2>/dev/null; '
            'cp "/ds/Content/CustomWorlds/Moon Base/PC/SANDBOX_0_0_0_.sbs" /out/moon.sbs && '
            'cp "/ds/Content/CustomWorlds/Moon Base/PC/"*.vx2 /out/ 2>/dev/null; ls /out >/dev/null')
    run_in(QUASAR_IMAGE, copy, [f'{options["ds_volume"]}:/ds:ro', f'{templates}:/out'])
    own(templates)
    out = os.path.join(WORK, 'world')
    shutil.rmtree(out, ignore_errors=True)
    done = subprocess.run([sys.executable, os.path.join(HERE, 'world', 'make_world.py'), templates, os.path.join(templates, 'moon.sbs'), out],
                          capture_output=True, text=True)
    if done.returncode:
        sys.exit('building the world failed: ' + (done.stderr or done.stdout)[-600:])
    say(done.stdout.strip())


def seed():
    world_dir = os.path.join(WORK, 'world')
    if not os.path.isdir(world_dir):
        sys.exit('there is no world yet: run "python livetest.py world" first.')
    plugin_id = ET.parse(os.path.join(REPO, 'Monitor.xml')).getroot().findtext('Id').strip()
    seed_dir = os.path.join(WORK, 'seed')
    shutil.rmtree(seed_dir, ignore_errors=True)

    def write(path, value):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'w', encoding='utf-8', newline='\n') as f:
            json.dump(value, f, indent=1)

    # What the Quasar pages would write if you set the server up by hand.
    # The probe is a plugin of the test only: the server has no game client, so it makes one player inside the server for the player commands.
    probe_id = ET.parse(os.path.join(HERE, 'probe', 'LiveProbe.xml')).getroot().findtext('Id').strip()
    write(os.path.join(seed_dir, 'dev-folders.json'), [
        {'name': 'Monitor', 'folderPath': '/plugins/Monitor', 'dataFile': 'Monitor.xml', 'pluginId': plugin_id, 'debugBuild': False},
        {'name': 'Example plugin', 'folderPath': '/plugins/Monitor/tests/LiveTest/probe', 'dataFile': 'LiveProbe.xml', 'pluginId': probe_id, 'debugBuild': False}])
    # Nothing may spawn by itself: after about 40 minutes the game adds NPC ships and stations to a world, which changes what the test reads,
    # and one of them holds an oxygen generator that stops the server starting again from its own save. Global encounters (grids named GE_...) have a
    # setting of their own, a cap of 0, and oxygen is on, so a generator in the save cannot block a start whatever else spawns.
    write(os.path.join(seed_dir, 'ConfigProfiles', SERVER, 'profile.json'), {
        'configProfileId': SERVER, 'name': 'MonitorLive',
        'sessionSettings': {'onlineMode': 3, 'cargoShipsEnabled': False, 'enableEncounters': False, 'enablePlanetaryEncounters': False,
                            'enableDrones': False, 'enableBountyContracts': False, 'globalEncounterCap': 0, 'enableOxygen': True},
        'plugins': [{'pluginId': plugin_id, 'displayName': 'Monitor'}, {'pluginId': probe_id, 'displayName': 'Example plugin'}], 'mods': MODS, 'offeredDefaultPlugins': []})
    write(os.path.join(seed_dir, 'Magnetars', SERVER, 'server.json'), {
        'uniqueName': SERVER, 'displayName': 'MonitorLive', 'inGameServerName': 'Monitor live test', 'inGameWorldName': 'MonitorLive',
        'goalState': 1, 'autoStart': True, 'configProfileId': SERVER, 'worldSaveName': 'World', 'worldTemplateId': '', 'serverPort': 27016})
    shutil.copytree(world_dir, os.path.join(seed_dir, 'Magnetars', SERVER, 'DedicatedServer', 'Saves', 'World'))

    for name in (DATA_VOLUME, MAGNETAR_VOLUME):
        docker('volume', 'rm', '-f', name, check=False)
        docker('volume', 'create', name)
    run_in(QUASAR_IMAGE, 'cp -r /seed/. /data/', [f'{DATA_VOLUME}:/data', f'{seed_dir}:/seed:ro'])

    # The Magnetar libraries the companion is built against, taken from Magnetar's own image.
    libraries = os.path.join(WORK, 'magnetar')
    own(libraries)
    shutil.rmtree(libraries, ignore_errors=True)
    os.makedirs(libraries, exist_ok=True)
    holder = 'monitor-livetest-sdk'
    docker('rm', '-f', '-v', holder, check=False)
    docker('create', '--name', holder, MAGNETAR_IMAGE)
    docker('cp', f'{holder}:/opt/magnetar/Libraries', libraries)
    own(libraries)
    docker('rm', '-v', holder)
    run_in(QUASAR_IMAGE, 'cp -r /from/. /magnetar/', [f'{MAGNETAR_VOLUME}:/magnetar', f'{libraries}:/from:ro'])
    say('Quasar\'s data volume holds the server, its profile and the world')


def up():
    for name in (DATA_VOLUME, MAGNETAR_VOLUME, options['ds_volume']):
        if not volume_exists(name):
            sys.exit(f'volume {name} is missing: run ds, world and seed first.')
    # A Windows checkout may have turned the script's line endings into CRLF, which bash in the container cannot run. It is copied with LF.
    entry = os.path.join(WORK, 'entry')
    os.makedirs(entry, exist_ok=True)
    with open(os.path.join(HERE, 'docker', 'entrypoint.sh'), 'rb') as source:
        script = source.read().replace(b'\r\n', b'\n')
    with open(os.path.join(entry, 'entrypoint.sh'), 'wb') as target:
        target.write(script)
    compose('up', '-d', '--force-recreate')
    say(f'Quasar is starting at http://127.0.0.1:{options["port"]} (Monitor builds first, then the server loads the world)')


def board():
    try:
        with urllib.request.urlopen(f'http://127.0.0.1:{options["port"]}/api/monitor/board?minutes=5', timeout=10) as response:
            return json.load(response)
    except Exception:
        return None


def wait(timeout=1800):
    say('waiting for Monitor to list the server')
    started = time.time()
    while time.time() - started < timeout:
        logs = docker('logs', CONTAINER, check=False)
        text = (logs.stdout or '') + (logs.stderr or '')
        if 'error CS' in text or 'Build FAILED' in text:
            sys.exit('Monitor did not build in the container. See: docker logs ' + CONTAINER)
        data = board()
        if data and data.get('servers'):
            say(f'listed. Letting the server settle for {SETTLE_SECONDS} s, because a run is refused while Monitor is still starting.')
            time.sleep(SETTLE_SECONDS)
            say('ready')
            return
        time.sleep(10)
    sys.exit('the server was not listed in time. See: docker logs ' + CONTAINER)


def tour(step=''):
    os.makedirs(SHOTS, exist_ok=True)
    browser = options['browser']
    say(f'running the tour in {browser} (Playwright, in Docker) and the accessibility scan (axe-core); screenshots go to {SHOTS}')
    address = docker('inspect', '-f', '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}', CONTAINER).stdout.strip()
    if not address:
        sys.exit(f'container {CONTAINER} is not running: run "python livetest.py up" first.')
    script = ('set -e; mkdir -p /run/tour && cd /run/tour && cp /tour/package.json /tour/package-lock.json . && npm ci --no-audit --no-fund --loglevel=error '
              f'&& cp /tour/*.mjs . && node tour.mjs /shots {step}')
    code = subprocess.run(['docker', 'run', '--rm', '--ipc=host', '--network', NETWORK, '-e', f'BASE=http://{address}:8080', '-e', f'BROWSER={browser}',
                           '-v', f'{os.path.join(HERE, "tour")}:/tour:ro', '-v', f'{SHOTS}:/shots', PLAYWRIGHT_IMAGE, 'bash', '-c', script]).returncode
    own(SHOTS)
    log = os.path.join(SHOTS, 'tour-log.txt')
    if os.path.exists(log):
        say('what each step did: ' + log + ' (accessibility findings: ' + os.path.join(SHOTS, 'axe-report.json') + ')')
    if code:
        sys.exit(f'the tour failed (exit code {code})')


def verify():
    problems = []
    logs = docker('logs', CONTAINER, check=False)
    text = (logs.stdout or '') + (logs.stderr or '')
    for bad in ('Unhandled exception in circuit', 'Unhandled exception rendering component', 'Cannot provide a value for property'):
        if bad in text:
            problems.append(f'Quasar logged "{bad}"')
    script = (f'd=/data/Magnetars/{SERVER}; info="$d/Magnetar/info.log"; '
              'grep -q "Enabled Plugins:.*Monitor (f58cf508" "$info" || echo NOT_ENABLED; '
              'grep -q "Registered 1 command module(s) from Monitor" "$info" || echo NO_COMMANDS; '
              'grep -q "Enabled Plugins:.*Example plugin" "$info" || echo NO_PROBE; '
              'grep -q "Registered 1 command module(s) from Example plugin" "$info" || echo NO_PROBE_COMMANDS; '
              'n=$(cat "$info" "$d"/DedicatedServer/SpaceEngineersDedicated_*.log 2>/dev/null | grep -ci exception); echo EXCEPTIONS=$n')
    probe = docker('exec', CONTAINER, 'bash', '-c', script, check=False)
    out = (probe.stdout or '')
    if 'NOT_ENABLED' in out:
        problems.append('the Magnetar server did not enable Monitor')
    if 'NO_COMMANDS' in out:
        problems.append('Monitor registered no commands on the Magnetar server')
    if 'NO_PROBE' in out:
        problems.append("the test's probe plugin was not enabled or did not compile (the player commands cannot be tested without it)")
    if 'EXCEPTIONS=0' not in out:
        problems.append('the Magnetar or game log holds exceptions: ' + out.strip().splitlines()[-1] if out.strip() else 'the Magnetar log could not be read')
    for problem in problems:
        say('PROBLEM: ' + problem)
    if problems:
        sys.exit(1)
    say('the server side is clean: no circuit errors, no exceptions, Monitor loaded and its commands registered')


def down():
    compose('down', check=False)
    say('stopped. The volumes are kept.')


def clean(everything):
    down()
    for name in (DATA_VOLUME, MAGNETAR_VOLUME) + ((options['ds_volume'],) if everything else ()):
        docker('volume', 'rm', '-f', name, check=False)
    own(WORK)
    own(SHOTS)
    shutil.rmtree(WORK, ignore_errors=True)
    say('removed' + (' including the dedicated server download' if everything else ''))


def main(argv):
    args = list(argv)
    while '--ds-volume' in args:
        at = args.index('--ds-volume')
        options['ds_volume'] = args[at + 1]
        del args[at:at + 2]
    while '--browser' in args:
        at = args.index('--browser')
        options['browser'] = args[at + 1]
        del args[at:at + 2]
    while '--port' in args:
        at = args.index('--port')
        options['port'] = int(args[at + 1])
        del args[at:at + 2]
    command = args[0] if args else ''
    rest = args[1:]
    if command == 'doctor':
        doctor()
    elif command == 'ds':
        doctor(); ds()
    elif command == 'world':
        world()
    elif command == 'seed':
        seed()
    elif command == 'up':
        up()
    elif command == 'wait':
        wait()
    elif command == 'tour':
        tour(rest[0] if rest else '')
    elif command == 'verify':
        verify()
    elif command == 'down':
        down()
    elif command == 'clean':
        clean('--all' in rest)
    elif command == 'all':
        doctor(); ds(); world(); seed(); up(); wait(); tour(); verify()
    else:
        print(__doc__)
        return 0 if command in ('', '-h', '--help', 'help') else 1
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
