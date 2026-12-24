# Copyright (c) 2026 SentorX
"""Run Monitor for real.

Quasar with a managed Magnetar server in Docker, a world with programmable blocks
running scripts, and a headless browser that opens every page and takes screenshots.
Nothing opens on your desktop, and Quasar listens on 127.0.0.1 only.

    doctor        checks the tools this needs
    ds            downloads the game's dedicated server into the test's own Docker
                  volume, once (about 8 GB; never into one named with --ds-volume)
    world         builds the world from the game's Empty World and Moon Base templates
    seed          fills Quasar's data volume with the server, its config profile and
                  the world
    up            builds Monitor in the container and starts Quasar and the server
    wait          waits until Monitor lists the server and has settled
    tour [step]   opens every page, takes screenshots into shots/ and scans every page
                  with axe-core (a step name runs only the steps that start with it;
                  commas give several)
    verify        fails if the server side shows a problem: requests that threw in
                  Quasar, Magnetar exceptions, Monitor not loaded
    down          stops it; the volumes stay
    clean [--all] removes the data and Magnetar volumes, and with --all the dedicated
                  server that ds downloaded (never a volume named with --ds-volume)
    all           doctor, ds, world, seed, up, wait, tour, verify (exit code 0 only when
                  everything passed)

Needs Docker with Compose and Python 3.11 or newer. The browser tour runs in Docker, so
nothing else is installed.
"""

from __future__ import annotations

import argparse
import os
import sys
from typing import TYPE_CHECKING

from . import steps

if TYPE_CHECKING:
    from collections.abc import Callable, Sequence


def parser() -> argparse.ArgumentParser:
    """Return what reads the command line."""
    result = argparse.ArgumentParser(
        prog="livetest.py",
        description=__doc__,
        formatter_class=argparse.RawDescriptionHelpFormatter,
        allow_abbrev=False,
    )
    environment = os.environ
    result.add_argument("command", nargs="?", default="help", help="a step from above")
    result.add_argument("step", nargs="?", default="", help="for tour")
    result.add_argument("--all", action="store_true", help="for clean")
    result.add_argument(
        "--ds-volume",
        default=environment.get("MONITOR_LIVE_DS_VOLUME"),
        help="a dedicated server volume you already have",
    )
    result.add_argument(
        "--port",
        type=int,
        default=environment.get("MONITOR_LIVE_PORT", str(steps.Options.port)),
        help="the port Quasar is published on, on 127.0.0.1",
    )
    result.add_argument(
        "--browser",
        choices=steps.BROWSERS,
        default=environment.get("MONITOR_LIVE_BROWSER") or steps.Options.browser,
        help="the browser for the tour",
    )
    return result


def read_options(
    reader: argparse.ArgumentParser, given: argparse.Namespace
) -> steps.Options:
    """Return the options, or stop with what is wrong with them."""
    # argparse checks what is typed against the choices, and not a default.
    if given.browser not in steps.BROWSERS:
        names = ", ".join(steps.BROWSERS)
        reader.error(f"MONITOR_LIVE_BROWSER is '{given.browser}', not one of {names}")
    if given.ds_volume in (steps.DATA_VOLUME, steps.MAGNETAR_VOLUME):
        reader.error(
            f"volume {given.ds_volume} is the test's own, and seed and clean remove it,"
            " so it can't hold the dedicated server"
        )
    return steps.Options(
        ds_volume=given.ds_volume or steps.DS_VOLUME,
        ds_named=bool(given.ds_volume),
        browser=given.browser,
        port=given.port,
    )


def main(arguments: Sequence[str]) -> int:
    """Run the step the command line names."""
    reader = parser()
    given = reader.parse_intermixed_args(arguments)
    options = read_options(reader, given)
    commands: dict[str, tuple[Callable[[], None], ...]] = {
        "help": (reader.print_help,),
        "doctor": (steps.doctor,),
        "ds": (steps.doctor, lambda: steps.ds(options)),
        "world": (lambda: steps.world(options),),
        "seed": (lambda: steps.seed(options),),
        "up": (lambda: steps.up(options),),
        "wait": (lambda: steps.wait(options),),
        "tour": (lambda: steps.tour(options, given.step),),
        "verify": (steps.verify,),
        "down": (lambda: steps.down(options),),
        "clean": (lambda: steps.clean(options, everything=given.all),),
    }
    whole = ("ds", "world", "seed", "up", "wait", "tour", "verify")
    commands["all"] = tuple(step for name in whole for step in commands[name])
    if given.command not in commands:
        reader.error(f"there is no step called {given.command}")
    for step in commands[given.command]:
        step()
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
