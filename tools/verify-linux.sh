#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
. ./tools/linux/enter-env.sh
exec python3 tools/verify-linux.py "$@"
