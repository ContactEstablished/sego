#!/usr/bin/env bash
# Builds an unsigned installer (.dmg) for this Mac and copies it to dist/.
#   scripts/package.sh                               # this Mac's architecture
#   scripts/package.sh --target x86_64-apple-darwin  # Intel build from an Apple-silicon Mac
set -euo pipefail
exec node "$(dirname "$0")/package.mjs" "$@"
