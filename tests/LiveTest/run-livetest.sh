#!/usr/bin/env bash
# Runs the whole live test: Docker, a world with programmable blocks, Quasar, Magnetar, Monitor and the screenshot tour.
# Pass a livetest.py command to run one step, for example: ./run-livetest.sh tour
set -euo pipefail
cd "$(dirname "$0")"
exec python3 livetest.py "${@:-all}"
