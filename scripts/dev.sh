#!/usr/bin/env bash
# Runs Journey Studio for development.
#   scripts/dev.sh            API + Vite in your browser (hot reload)
#   scripts/dev.sh tauri      same, inside the desktop window
#   scripts/dev.sh sidecar    full desktop app: builds the sidecar, tauri dev launches it
set -euo pipefail
exec node "$(dirname "$0")/dev.mjs" "${1:-browser}"
