# Copyright (c) 2026 SentorX
"""Tests of the live test's command line."""

from __future__ import annotations

from functools import partial
from unittest import mock

import pytest

from . import __main__ as command_line
from . import expect, steps

STEPS = ("doctor", "ds", "world", "seed", "up", "wait", "tour", "verify", "down")


@pytest.fixture(autouse=True)
def _no_settings(monkeypatch: pytest.MonkeyPatch) -> None:
    """Keep this machine's own settings out of the tests."""
    for name in ("DS_VOLUME", "PORT", "BROWSER"):
        monkeypatch.delenv(f"MONITOR_LIVE_{name}", raising=False)


def calls(*arguments: str) -> list[tuple[str, tuple[object, ...]]]:
    """Return the steps a command line runs, and what each is given."""
    made: list[tuple[str, tuple[object, ...]]] = []

    def record(name: str) -> mock.Mock:
        return mock.Mock(side_effect=lambda *given: made.append((name, given)))

    fakes = {name: record(name) for name in STEPS}
    with mock.patch.multiple(steps, **fakes):
        expect.equal(command_line.main(arguments), 0)
    return made


def test_all_runs_every_step_in_order() -> None:
    """It stops short of taking the test down."""
    expect.equal([name for name, _ in calls("all")], list(STEPS[:-1]))


def test_options_may_stand_anywhere() -> None:
    """The step for the tour is still read after an option."""
    options = steps.Options(browser="firefox", port=5)
    line = ("--port", "5", "tour", "--browser", "firefox", "runs,inside")
    expect.equal(calls(*line), [("tour", (options, "runs,inside"))])


def test_clean_takes_all() -> None:
    """Without --all the download stays."""
    for line, everything in ((("clean",), False), (("clean", "--all"), True)):
        with mock.patch.object(steps, "clean") as clean:
            command_line.main(line)
        expect.equal(clean.call_args.kwargs, {"everything": everything})


def test_a_wrong_step_is_refused() -> None:
    """The exit code is not 0."""
    error = expect.raises(SystemExit, lambda: command_line.main(["nonsense"]))
    expect.true(error.args != (0,), "a wrong step should fail")


def options_of(*arguments: str) -> object:
    """Return the options that a command line gives its step."""
    ((_, given),) = calls("down", *arguments)
    return given[0]


def test_the_browser_can_be_set_in_the_environment(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    """The command line wins, and BROWSER belongs to other programs."""
    monkeypatch.setenv("BROWSER", "/usr/bin/other")
    expect.equal(options_of(), steps.Options())
    monkeypatch.setenv("MONITOR_LIVE_BROWSER", "webkit")
    expect.equal(options_of(), steps.Options(browser="webkit"))
    chosen = options_of("--browser", "firefox")
    expect.equal(chosen, steps.Options(browser="firefox"))


def test_a_browser_the_tour_does_not_have_is_refused(
    monkeypatch: pytest.MonkeyPatch, capsys: pytest.CaptureFixture[str]
) -> None:
    """The message names the setting it came from."""
    monkeypatch.setenv("MONITOR_LIVE_BROWSER", "chrome")
    expect.raises(SystemExit, lambda: command_line.main(["down"]))
    said = capsys.readouterr().err
    expect.true("MONITOR_LIVE_BROWSER is 'chrome'" in said, "the setting is not named")


def test_a_named_volume_is_known_as_the_user_s(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    """Even when it has the name of the test's own."""
    named = steps.Options(ds_volume=steps.DS_VOLUME, ds_named=True)
    expect.equal(options_of("--ds-volume", steps.DS_VOLUME), named)
    monkeypatch.setenv("MONITOR_LIVE_DS_VOLUME", steps.DS_VOLUME)
    expect.equal(options_of(), named)


def test_the_test_s_own_volumes_are_refused_for_the_server() -> None:
    """Seed and clean remove them."""
    for name in (steps.DATA_VOLUME, steps.MAGNETAR_VOLUME):
        line = partial(command_line.main, ["down", "--ds-volume", name])
        with mock.patch.object(steps, "down") as down:
            expect.raises(SystemExit, line)
        expect.equal(down.call_count, 0)
