#!/usr/bin/env python3
# Copyright (c) 2026 SentorX
"""Run Monitor for real, in Docker. "python livetest.py --help" lists the steps."""

import runpy

if __name__ == "__main__":
    runpy.run_module("runner", run_name="__main__")
