# Copyright (c) 2026 SentorX
"""The checks the tests are written with."""

from __future__ import annotations

from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from collections.abc import Callable


def equal(actual: object, expected: object) -> None:
    """Fail the test unless the two are equal."""
    if actual != expected:
        message = f"expected {expected!r}, but got {actual!r}"
        raise AssertionError(message)


def true(value: object, what: str) -> None:
    """Fail the test, saying what should have been, unless the value is true."""
    if not value:
        raise AssertionError(what)


def raises(kind: type[BaseException], action: Callable[[], object]) -> BaseException:
    """Return the error the action raises, and fail the test if it raises none."""
    try:
        action()
    except kind as error:
        return error
    message = f"expected {kind.__name__}, but nothing was raised"
    raise AssertionError(message)
