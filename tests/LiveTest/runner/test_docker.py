# Copyright (c) 2026 SentorX
"""Tests of how programs are run, with Python itself as the program."""

from __future__ import annotations

import os
import sys
from unittest import mock

from . import docker, expect

FAILED = docker.Result(3, "", "no such volume")


def test_a_program_s_output_and_code_come_back() -> None:
    """What it writes to each stream is kept apart."""
    code = "import sys; print('out'); print('err', file=sys.stderr); sys.exit(3)"
    result = docker.run([sys.executable, "-c", code])
    expect.equal(result, docker.Result(3, "out\n", "err\n"))
    expect.equal(result.text, "out\nerr\n")


def test_arguments_are_passed_as_they_are() -> None:
    """No shell reads them."""
    odd = "a b; $HOME && \"c\" 'd' *"
    code = "import sys; sys.stdout.write(sys.argv[1])"
    expect.equal(docker.run([sys.executable, "-c", code, odd]).output, odd)


def test_the_environment_can_be_given() -> None:
    """The program sees the setting."""
    code = "import os; print(os.environ['MONITOR_LIVE_PORT'])"
    environment = {**os.environ, "MONITOR_LIVE_PORT": "5"}
    expect.equal(docker.run([sys.executable, "-c", code], environment).output, "5\n")


def test_bytes_that_are_not_text_do_not_stop_it() -> None:
    """A log may hold anything."""
    code = "import sys; sys.stdout.buffer.write(bytes([97, 255]))"
    replaced = "a" + chr(0xFFFD)
    expect.equal(docker.run([sys.executable, "-c", code]).output, replaced)


def test_a_failed_docker_command_stops_the_test() -> None:
    """The message has the command and Docker's own reason."""
    with mock.patch.object(docker, "try_docker", return_value=FAILED):
        error = expect.raises(SystemExit, lambda: docker.docker("volume", "rm", "x"))
    expect.equal(str(error), "docker volume rm x failed: no such volume")


def test_a_missing_docker_is_said() -> None:
    """Instead of an error about a file."""
    with mock.patch("shutil.which", return_value=None):
        error = expect.raises(SystemExit, lambda: docker.try_docker("info"))
    expect.true("not installed" in str(error), "the reason should be given")


def test_a_container_script_is_one_argument() -> None:
    """Bash gets the script whole, and every folder has its own -v."""
    arguments = docker.in_container("image", "a && b", ["x:/x", "y:/y"])
    expect.equal(arguments[4:8], ["-v", "x:/x", "-v", "y:/y"])
    expect.equal(arguments[8:], ["image", "-c", "a && b"])
