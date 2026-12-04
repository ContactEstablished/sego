#!/usr/bin/env bash
# Sets up a macOS machine to develop Journey Studio. Safe to run again at any time.
#
# Checks for and installs (official installers only, no Homebrew required):
#   Xcode Command Line Tools, .NET 10 SDK (dotnet-install.sh into ~/.dotnet),
#   Node.js LTS >= 22.12 (official nodejs.org .pkg; asks for your password),
#   Rust (rustup).
# Then restores .NET tools/packages, npm packages, Rust crates and the Playwright browser.
#
# Usage: scripts/bootstrap.sh [--check-only] [--skip-playwright]
set -uo pipefail

CHECK_ONLY=0
SKIP_PLAYWRIGHT=0
for arg in "$@"; do
  case "$arg" in
    --check-only) CHECK_ONLY=1 ;;
    --skip-playwright) SKIP_PLAYWRIGHT=1 ;;
    -h|--help) sed -n '2,12p' "$0"; exit 0 ;;
    *) echo "Unknown option: $arg"; exit 2 ;;
  esac
done

REPO="$(cd "$(dirname "$0")/.." && pwd)"
SUMMARY=()
FAILED=0
PATH_HINTS=()

add_result() { SUMMARY+=("$(printf '%-26s %-18s %s' "$1" "$2" "${3:-}")"); }
have() { command -v "$1" >/dev/null 2>&1; }

if [[ "$(uname -s)" != "Darwin" ]]; then
  echo "This script is for macOS. On Windows use scripts/bootstrap.ps1."
  exit 1
fi

# Make tools installed by earlier runs visible to this one.
[[ -d "$HOME/.dotnet" ]] && export DOTNET_ROOT="$HOME/.dotnet" && export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"
[[ -f "$HOME/.cargo/env" ]] && source "$HOME/.cargo/env"
export PATH="/usr/local/bin:$PATH"

ensure() { # ensure <name> <check-fn> <version-fn> <install-fn>
  local name="$1" check="$2" version="$3" install="$4"
  echo "Checking $name..."
  if $check; then add_result "$name" "already installed" "$($version 2>/dev/null)"; return; fi
  if [[ $CHECK_ONLY -eq 1 ]]; then add_result "$name" "MISSING" "run without --check-only to install"; FAILED=1; return; fi
  if $install && $check; then
    add_result "$name" "installed" "$($version 2>/dev/null)"
  else
    add_result "$name" "FAILED" "see messages above"; FAILED=1
  fi
}

# --- Xcode Command Line Tools ------------------------------------------------------------------
clt_check() { xcode-select -p >/dev/null 2>&1; }
clt_version() { pkgutil --pkg-info=com.apple.pkg.CLTools_Executables 2>/dev/null | awk '/version/ {print $2}'; }
clt_install() {
  echo "  Opening the Xcode Command Line Tools installer. Finish it, then run this script again."
  xcode-select --install || true
  return 1
}
ensure "Xcode Command Line Tools" clt_check clt_version clt_install

# --- .NET 10 SDK (official dotnet-install script, per-user) ------------------------------------
dotnet_check() { have dotnet && dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; }
dotnet_version() { dotnet --list-sdks | grep '^10\.' | tail -1 | cut -d' ' -f1; }
dotnet_install() {
  echo "  Installing the .NET 10 SDK into ~/.dotnet..."
  local tmp; tmp="$(mktemp -d)"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp/dotnet-install.sh" || return 1
  bash "$tmp/dotnet-install.sh" --channel 10.0 --install-dir "$HOME/.dotnet" || return 1
  export DOTNET_ROOT="$HOME/.dotnet"; export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"
  PATH_HINTS+=('export DOTNET_ROOT="$HOME/.dotnet"; export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"')
}
ensure ".NET 10 SDK" dotnet_check dotnet_version dotnet_install

# --- Node.js LTS (official .pkg) ----------------------------------------------------------------
node_check() {
  have node || return 1
  local v; v="$(node -v | tr -d v)"
  [[ "$(printf '%s\n%s\n' "22.12.0" "$v" | sort -V | head -1)" == "22.12.0" ]]
}
node_version() { node -v; }
node_install() {
  local ver
  # index.tab columns: version date files npm v8 uv zlib openssl modules lts security; newest first.
  ver="$(curl -fsSL https://nodejs.org/dist/index.tab 2>/dev/null | awk -F'\t' 'NR > 1 && $10 != "-" { print $1; exit }')"
  [[ -n "$ver" ]] || { echo "  Couldn't find the current Node.js LTS version."; return 1; }
  echo "  Installing Node.js $ver (official installer; macOS will ask for your password)..."
  local tmp; tmp="$(mktemp -d)"
  curl -fsSL "https://nodejs.org/dist/$ver/node-$ver.pkg" -o "$tmp/node.pkg" || return 1
  sudo installer -pkg "$tmp/node.pkg" -target / || return 1
  hash -r
}
ensure "Node.js LTS" node_check node_version node_install

# --- Rust (rustup) --------------------------------------------------------------------------------
rust_check() { have cargo; }
rust_version() { rustc -V; }
rust_install() {
  echo "  Installing Rust with rustup..."
  curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh -s -- -y --profile minimal || return 1
  source "$HOME/.cargo/env"
}
ensure "Rust (rustup)" rust_check rust_version rust_install

# --- Project dependencies -------------------------------------------------------------------------
step() { # step <name> <command...>
  local name="$1"; shift
  [[ $CHECK_ONLY -eq 1 ]] && return
  echo "Running: $name..."
  if (cd "$REPO" && "$@"); then add_result "$name" "done"; else add_result "$name" "FAILED"; FAILED=1; fi
}

if [[ $FAILED -eq 0 ]]; then
  step "dotnet tool restore" dotnet tool restore
  step "dotnet restore" dotnet restore apps/api/Journey.slnx
  step "npm ci" npm ci
  step "cargo fetch" bash -c 'cd apps/desktop/src-tauri && cargo fetch'
  [[ $SKIP_PLAYWRIGHT -eq 0 ]] && step "Playwright Chromium" npx playwright install chromium
  step "sync app.config.json" node scripts/sync-config.mjs
fi

# --- Summary ----------------------------------------------------------------------------------------
echo
echo "Bootstrap summary"
printf '%-26s %-18s %s\n' "Item" "Status" "Detail"
printf '%s\n' "${SUMMARY[@]}"
echo
if [[ ${#PATH_HINTS[@]} -gt 0 ]]; then
  echo "Add this line to ~/.zprofile so new terminals find the tools:"
  printf '  %s\n' "${PATH_HINTS[@]}"
  echo
fi
if [[ $FAILED -ne 0 ]]; then
  echo "Some steps did not finish. Fix the items marked MISSING or FAILED above, then run this script again."
  exit 1
fi
echo "All set. Next: scripts/dev.sh"
