# Copyright (c) 2026 SentorX
"""Tests of the live test's steps, with no Docker."""

from __future__ import annotations

import json
import os
import shlex
import shutil
import socket
import sys
import threading
from contextlib import contextmanager
from pathlib import Path
from typing import TYPE_CHECKING
from unittest import mock

import pytest

from . import docker, expect, make_world, steps

if TYPE_CHECKING:
    from collections.abc import Iterator

OK = docker.Result(0, "", "")
BAD = docker.Result(1, "", "no")


@contextmanager
def serving(body: bytes) -> Iterator[int]:
    """Answer one request on a port of this machine with the body."""
    with socket.create_server(("127.0.0.1", 0)) as listener:

        def answer() -> None:
            connection, _ = listener.accept()
            with connection:
                connection.recv(65536)
                connection.sendall(b"HTTP/1.0 200 OK\r\n\r\n" + body)

        thread = threading.Thread(target=answer)
        thread.start()
        yield listener.getsockname()[1]
        thread.join()


def test_a_request_that_threw_is_listed_with_its_exception() -> None:
    """The exception is on the line after ASP.NET Core's own."""
    first = "An unhandled exception has occurred while executing the request."
    second = "System.InvalidOperationException: no"
    log = f"info: started\n  {first}\n  {second}\n  at Somewhere\n"
    expect.equal(steps.unhandled(log), [f"{first} {second}"])
    expect.equal(steps.unhandled("info: started\n"), [])


def test_clean_logs_have_no_problems() -> None:
    """The search printed only its count."""
    expect.equal(steps.log_problems("EXCEPTIONS=0\n"), [])


def test_each_missing_line_is_its_own_problem() -> None:
    """The probe's missing commands are not read as Monitor's."""
    for _, word, problem in steps.LOG_CHECKS:
        expect.equal(steps.log_problems(f"{word}\nEXCEPTIONS=0\n"), [problem])


def test_exceptions_and_an_unread_log_are_problems() -> None:
    """Any count but 0 is a problem, and so is no answer."""
    many = "the Magnetar or game log holds exceptions: EXCEPTIONS=10"
    expect.equal(steps.log_problems("EXCEPTIONS=10\n"), [many])
    nothing = "the search of the server's logs said nothing"
    expect.equal(steps.log_problems(""), [nothing])


def test_the_log_search_looks_for_every_line() -> None:
    """Each word the search can print is in it, with what it looks for."""
    script = steps.log_script()
    for text, word, _ in steps.LOG_CHECKS:
        expect.true(f"'{text}'" in script, f"{text} should be searched for")
        expect.true(f"|| echo {word};" in script, f"{word} should be printed")


def test_a_missing_log_is_a_problem() -> None:
    """No exceptions were counted in a log that nobody read."""
    for word, name in ((steps.NO_INFO_LOG, "Magnetar"), (steps.NO_GAME_LOG, "game")):
        problem = f"the {name} log is missing or could not be read"
        expect.equal(steps.log_problems(f"{word}\nEXCEPTIONS=0\n"), [problem])


def find_bash() -> str:
    """Return a bash that knows this machine's paths, or skip the test.

    On Windows that is the one Git comes with: the one on the PATH can be WSL's.
    """
    if sys.platform == "win32":
        places = Path(shutil.which("git") or "").parents
        found = [place / "bin" / "bash.exe" for place in places]
        bash = next((str(path) for path in found if path.is_file()), None)
    else:
        bash = shutil.which("bash")
    if bash is None:
        pytest.skip("bash is not installed")
    return bash


def searched(folder: Path) -> list[str]:
    """Run the log search on a server's folder, and return its problems."""
    server = f"/data/Magnetars/{steps.SERVER}"
    script = steps.log_script().replace(server, shlex.quote(folder.as_posix()))
    return steps.log_problems(docker.run([find_bash(), "-c", script]).output)


def test_the_log_search_reads_real_files(tmp_path: Path) -> None:
    """Each log is asked for, and exceptions are counted in both."""
    game = tmp_path / "DedicatedServer" / "SpaceEngineersDedicated_1.log"
    info = tmp_path / "Magnetar" / "info.log"
    game.parent.mkdir()
    info.parent.mkdir()
    problems = searched(tmp_path)
    expect.true("the Magnetar log is missing" in problems[0], "no Magnetar log")
    expect.true("the game log is missing" in problems[1], "no game log")
    good = "\n".join(text.replace(".*", " ") for text, _, _ in steps.LOG_CHECKS)
    info.write_text(good, encoding="utf-8")
    expect.true("the game log is missing" in searched(tmp_path)[0], "no game log")
    game.write_text("all is well\n", encoding="utf-8")
    expect.equal(searched(tmp_path), [])
    game.write_text("System.Exception: no\n", encoding="utf-8")
    expect.true("EXCEPTIONS=1" in searched(tmp_path)[0], "the exception is counted")


def test_a_search_that_failed_is_not_a_clean_server() -> None:
    """Docker's reason ends the test, whichever command it was."""
    for answers in ((BAD,), (OK, BAD)):
        with mock.patch.object(docker, "try_docker", side_effect=answers):
            error = expect.raises(SystemExit, steps.verify)
        expect.true("failed: no" in str(error), "the reason should be given")


def test_a_volume_is_there_only_when_docker_lists_it() -> None:
    """A Docker that fails is not a volume that is missing."""
    listed = docker.Result(0, "one\ntwo\n", "")
    with mock.patch.object(docker, "try_docker", return_value=listed):
        expect.true(docker.volume_exists("two"), "it is listed")
        expect.true(not docker.volume_exists("tw"), "that is only part of a name")
    with mock.patch.object(docker, "try_docker", return_value=BAD):
        error = expect.raises(SystemExit, lambda: docker.volume_exists("two"))
    expect.true("no" in str(error), "the reason should be given")


def test_a_look_that_failed_is_not_a_missing_download() -> None:
    """Only the script's own words say whether the server is there."""
    ready = docker.Result(0, "READY\n", "")
    missing = docker.Result(0, "MISSING\n", "")
    with mock.patch.object(steps, "volume_exists", return_value=True):
        for answer, there in ((ready, True), (missing, False)):
            with mock.patch.object(steps, "try_docker", return_value=answer):
                expect.equal(steps.ds_ready(steps.Options()), there)
        for answer in (BAD, OK):
            with (
                mock.patch.object(steps, "try_docker", return_value=answer),
                mock.patch.object(steps, "docker") as changed,
            ):
                error = expect.raises(SystemExit, lambda: steps.ds(steps.Options()))
            expect.true("could not be looked at" in str(error), "it should be said")
            expect.equal(changed.call_count, 0)


def test_nothing_is_downloaded_into_another_volume() -> None:
    """It is not even made."""
    with (
        mock.patch.object(steps, "ds_ready", return_value=False),
        mock.patch.object(steps, "try_docker") as tried,
        mock.patch.object(steps, "docker") as changed,
    ):
        options = steps.Options(ds_volume="game", ds_named=True)
        error = expect.raises(SystemExit, lambda: steps.ds(options))
    expect.true("volume game does not hold" in str(error), "it should be named")
    expect.equal((tried.call_count, changed.call_count), (0, 0))


def test_a_template_with_no_terrain_is_said(tmp_path: Path) -> None:
    """So is a copy that failed, and neither builds a world."""
    for answer, why in ((OK, "no terrain"), (BAD, "could not be copied: no")):
        with (
            mock.patch.object(steps, "WORK", tmp_path),
            mock.patch.object(steps, "ds_ready", return_value=True),
            mock.patch.object(steps, "own", return_value=True),
            mock.patch.object(steps, "try_docker", return_value=answer),
            mock.patch.object(make_world, "build") as build,
        ):
            error = expect.raises(SystemExit, lambda: steps.world(steps.Options()))
        expect.true(why in str(error), f"it should say {why}")
        expect.equal(build.call_count, 0)


def toured(folder: Path, code: int, *, writes: bool) -> str:
    """Run the tour with a browser that is not there, and return how it failed."""
    log = folder / "tour-log.txt"

    def browse(*_: object, **__: object) -> docker.Result:
        if writes:
            log.write_text("new", encoding="utf-8")
        return docker.Result(code, "", "")

    with (
        mock.patch.object(steps, "SHOTS", folder),
        mock.patch.object(steps, "own", return_value=True),
        mock.patch.object(steps, "docker", return_value=docker.Result(0, "a", "")),
        mock.patch.object(steps, "try_docker", side_effect=browse),
    ):
        try:
            steps.tour(steps.Options())
        except SystemExit as error:
            return str(error)
    return ""


def test_an_old_log_is_not_this_run_s(
    tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    """A tour that stopped before its first step leaves the last run's log."""
    log = tmp_path / "tour-log.txt"
    log.write_text("old", encoding="utf-8")
    os.utime(log, (1, 1))
    expect.equal(toured(tmp_path, 1, writes=False), "the tour failed (exit code 1)")
    said = capsys.readouterr().out
    expect.true("is from an earlier one" in said, "the old log should be told apart")
    expect.true("what each step did" not in said, "it is not this run's")
    without = "the tour ended without writing its log"
    expect.equal(toured(tmp_path, 0, writes=False), without)
    expect.equal(toured(tmp_path, 0, writes=True), "")
    expect.true("what each step did" in capsys.readouterr().out, "it is this run's")


def test_the_seed_holds_both_plugins() -> None:
    """The profile and the dev folders name the same two plugins."""
    files = steps.seed_files("one", "two")
    text = json.dumps(files)
    expect.equal(text.count('"pluginId": "one"'), 2)
    expect.equal(text.count('"pluginId": "two"'), 2)
    names = [
        "ConfigProfiles/monitorlive/profile.json",
        "Magnetars/monitorlive/server.json",
        "dev-folders.json",
    ]
    expect.equal(sorted(files), names)


def test_a_manifest_s_id_is_read(tmp_path: Path) -> None:
    """The log check names Monitor's id, so the manifest must have it."""
    monitor = steps.manifest_id(steps.REPO / "Monitor.xml")
    probe = steps.manifest_id(steps.HERE / "probe" / "LiveProbe.xml")
    expect.true(monitor.startswith("f58cf508"), "Monitor's id should be this one")
    expect.true(monitor != probe, "the plugins should differ")
    empty = tmp_path / "Empty.xml"
    empty.write_text("<PluginData />", encoding="utf-8")
    expect.raises(SystemExit, lambda: steps.manifest_id(empty))


def test_the_board_is_ready_once_it_has_a_server() -> None:
    """An empty board, something else and no answer are all not ready."""
    answers = ((b'{"servers": [{}]}', True), (b'{"servers": []}', False), (b"<", False))
    for body, ready in answers:
        with serving(body) as port:
            expect.equal(steps.lists_a_server(port), ready)
        expect.true(not steps.lists_a_server(port), "nothing answers any more")


def test_only_the_first_missing_tool_is_said() -> None:
    """Compose is asked for before the daemon, which it does not need."""
    with (
        mock.patch("shutil.which", return_value="docker"),
        mock.patch.object(steps, "try_docker", side_effect=[OK, BAD]),
    ):
        expect.equal(steps.missing_tools(), ["Docker is installed but not running."])
    missing = "Docker is not installed or not on the PATH."
    with mock.patch("shutil.which", return_value=None):
        expect.equal(steps.missing_tools(), [missing])


def test_problems_stop_the_test() -> None:
    """No problems let it go on."""
    steps.report([])
    error = expect.raises(SystemExit, lambda: steps.report(["one"]))
    expect.equal(error.args, (1,))


def test_starting_needs_every_volume() -> None:
    """A missing volume is named, and nothing is started."""
    with (
        mock.patch.object(steps, "volume_exists", return_value=False),
        mock.patch.object(steps, "try_compose") as compose,
    ):
        error = expect.raises(SystemExit, lambda: steps.up(steps.Options()))
    expect.true(steps.DATA_VOLUME in str(error), "the volume should be named")
    expect.equal(compose.call_count, 0)


def removed_by_clean(
    folder: Path, options: steps.Options, *, everything: bool
) -> list[str]:
    """Return the volumes that clean removes."""
    with (
        mock.patch.object(steps, "try_compose", return_value=OK),
        mock.patch.object(steps, "own", return_value=True),
        mock.patch.object(steps, "volume_exists", return_value=False),
        mock.patch.object(steps, "WORK", folder / "work"),
        mock.patch.object(steps, "try_docker", return_value=OK) as called,
    ):
        steps.clean(options, everything=everything)
    return [call.args[-1] for call in called.call_args_list]


def test_cleaning_keeps_the_download_unless_told(tmp_path: Path) -> None:
    """The dedicated server is 8 GB, so only --all removes it."""
    data = [steps.DATA_VOLUME, steps.MAGNETAR_VOLUME]
    options = steps.Options()
    expect.equal(removed_by_clean(tmp_path, options, everything=False), data)
    every = [*data, "monitor-livetest-ds"]
    expect.equal(removed_by_clean(tmp_path, options, everything=True), every)


def test_cleaning_never_removes_a_volume_the_user_named(tmp_path: Path) -> None:
    """Not even with --all: it may be the one a real server runs from."""
    for name in ("game", steps.DS_VOLUME):
        options = steps.Options(ds_volume=name, ds_named=True)
        for everything in (False, True):
            removed = removed_by_clean(tmp_path, options, everything=everything)
            expect.true(name not in removed, "the user's volume should stay")


def test_a_failed_stop_is_said_and_removes_nothing() -> None:
    """Down, clean and seed all begin with it."""
    options = steps.Options()
    with (
        mock.patch.object(steps, "try_compose", return_value=BAD),
        mock.patch.object(steps, "try_docker", return_value=OK) as called,
    ):
        for action in (
            lambda: steps.down(options),
            lambda: steps.clean(options, everything=True),
        ):
            error = expect.raises(SystemExit, action)
            expect.equal(str(error), "docker compose down failed: no")
    expect.equal(called.call_count, 0)


def test_a_volume_that_stays_is_said() -> None:
    """Whether Docker refuses to remove it or only leaves it there."""
    for result, there, why in ((BAD, True, "no"), (OK, True, "Docker still has it")):
        with (
            mock.patch.object(steps, "try_docker", return_value=result),
            mock.patch.object(steps, "volume_exists", return_value=there),
        ):
            error = expect.raises(SystemExit, lambda: steps.remove_volume("x"))
        expect.equal(str(error), f"volume x could not be removed: {why}")


def test_a_folder_that_stays_fails_the_clean(tmp_path: Path) -> None:
    """The volumes are gone by then, but the clean is not done."""
    with (
        mock.patch.object(steps, "stop"),
        mock.patch.object(steps, "remove_volume"),
        mock.patch.object(steps, "own", return_value=False),
        mock.patch.object(steps, "WORK", tmp_path),
    ):
        error = expect.raises(
            SystemExit, lambda: steps.clean(steps.Options(), everything=False)
        )
    expect.true(str(tmp_path) in str(error), "the folder should be named")


def test_seeding_stops_the_test_and_never_reuses_old_data(tmp_path: Path) -> None:
    """The container goes first, and a volume that stays ends it."""
    (tmp_path / "world").mkdir()
    done: list[str] = []
    refused = "volume is in use"

    def note(name: str, answer: docker.Result) -> mock.Mock:
        def called(*arguments: object) -> docker.Result:
            words = [word for word in arguments if isinstance(word, str)]
            done.append(" ".join([name, *words]))
            return answer

        return mock.Mock(side_effect=called)

    with (
        mock.patch.object(steps, "WORK", tmp_path),
        mock.patch.object(steps, "try_compose", note("compose", OK)),
        mock.patch.object(
            steps, "try_docker", note("docker", docker.Result(1, "", refused))
        ),
        mock.patch.object(steps, "docker") as created,
    ):
        error = expect.raises(SystemExit, lambda: steps.seed(steps.Options()))
    expect.equal(done, ["compose down", f"docker volume rm -f {steps.DATA_VOLUME}"])
    expect.equal(created.call_count, 0)
    expect.true(refused in str(error), "Docker's reason should be given")


def test_waiting_ends_at_once_when_the_container_is_not_running() -> None:
    """One that stopped says false, and one that is not there is an error."""
    for state in (docker.Result(0, "false\n", ""), BAD):
        with (
            mock.patch.object(steps, "try_docker", side_effect=[OK, state]),
            mock.patch.object(steps, "lists_a_server") as asked,
            mock.patch("time.sleep") as slept,
        ):
            error = expect.raises(SystemExit, lambda: steps.wait(steps.Options()))
        expect.true("is not running" in str(error), "the reason should be given")
        expect.equal((asked.call_count, slept.call_count), (0, 0))


def test_waiting_ends_when_the_server_is_listed_and_still_runs() -> None:
    """It looks once more after the server settled."""
    up = docker.Result(0, "true\n", "")
    with (
        mock.patch.object(steps, "try_docker", side_effect=[OK, up, up]) as looked,
        mock.patch.object(steps, "lists_a_server", return_value=True),
        mock.patch("time.sleep") as slept,
    ):
        steps.wait(steps.Options())
    expect.equal(looked.call_count, 3)
    slept.assert_called_once_with(steps.SETTLE_SECONDS)
