# Copyright (c) 2026 SentorX
"""Runs programs, and Docker above all, for the live test."""

from __future__ import annotations

import asyncio
import os
import shutil
import sys
from asyncio.subprocess import PIPE
from typing import TYPE_CHECKING, NamedTuple, NoReturn

if TYPE_CHECKING:
    from collections.abc import Mapping, Sequence
    from pathlib import Path


class Result(NamedTuple):
    """What a program left: its exit code and what it wrote."""

    code: int
    output: str
    errors: str

    @property
    def text(self) -> str:
        """Everything the program wrote."""
        return self.output + self.errors

    @property
    def why(self) -> str:
        """The end of what the program said, for the message about its failure."""
        return (self.errors or self.output).strip()[-400:]


def say(text: str) -> None:
    """Tell the person running the test something."""
    sys.stdout.write(f"[livetest] {text}\n")
    sys.stdout.flush()


def fail(text: str) -> NoReturn:
    """Stop the test with a message, and exit code 1."""
    sys.exit(text)


async def _run(
    command: Sequence[str], env: Mapping[str, str] | None, *, capture: bool
) -> Result:
    pipe = PIPE if capture else None
    process = await asyncio.create_subprocess_exec(
        *command, stdout=pipe, stderr=pipe, env=env
    )
    output, errors = await process.communicate()
    return Result(
        process.returncode or 0,
        (output or b"").decode("utf-8", "replace").replace("\r\n", "\n"),
        (errors or b"").decode("utf-8", "replace").replace("\r\n", "\n"),
    )


def run(
    command: Sequence[str],
    env: Mapping[str, str] | None = None,
    *,
    capture: bool = True,
) -> Result:
    """Run a program to its end, with no shell in between.

    Without capture it writes straight to the console, for a step that takes a while.
    """
    return asyncio.run(_run(command, env, capture=capture))


def try_docker(*arguments: str, capture: bool = True) -> Result:
    """Run a docker command whose failure the caller looks at."""
    program = shutil.which("docker")
    if program is None:
        fail("Docker is not installed or not on the PATH.")
    return run([program, *arguments], capture=capture)


def docker(*arguments: str) -> Result:
    """Run a docker command, and stop the test if it fails."""
    result = try_docker(*arguments)
    if result.code:
        what = " ".join(arguments[:3])
        fail(f"docker {what} failed: {result.why}")
    return result


def try_compose(file: Path, settings: Mapping[str, str], *arguments: str) -> Result:
    """Run a docker compose command whose failure the caller looks at."""
    program = shutil.which("docker")
    if program is None:
        fail("Docker is not installed or not on the PATH.")
    command = [program, "compose", "-f", str(file), *arguments]
    return run(command, {**os.environ, **settings})


def volume_exists(name: str) -> bool:
    """Tell whether Docker has a volume, and stop the test if Docker can't say."""
    return name in docker("volume", "ls", "-q").output.split()


def in_container(image: str, script: str, mounts: Sequence[str]) -> list[str]:
    """Return the docker arguments that run a bash script in a new container."""
    volumes = [part for mount in mounts for part in ("-v", mount)]
    return ["run", "--rm", "--entrypoint", "bash", *volumes, image, "-c", script]


def own(path: Path, image: str) -> bool:
    """Give a folder that a container wrote into back to the user running this.

    It can then be deleted. Only needed where files have owners. False if it failed.
    """
    if sys.platform != "win32" and os.getuid() != 0 and path.exists():
        mount = f"{path}:/own"
        who = f"{os.getuid()}:{os.getgid()}"
        entry = ("--entrypoint", "chown")
        command = ("run", "--rm", *entry, "-v", mount, image, "-R", who, "/own")
        return try_docker(*command).code == 0
    return True
