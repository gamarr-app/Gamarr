#!/usr/bin/env bash
# Start a packaged Windows build the way a new user does: no config file, no
# database, default data folder. Passes when /ping answers, which needs the
# config written, both databases created and the web server listening.
#
# Usage (Git Bash on Windows): scripts/windows-smoke-test.sh <package dir>

set -uo pipefail

APP_DIR="${1:?usage: $0 <package dir>}"
BASE="http://localhost:6767"
LOG="$(mktemp)"

"${APP_DIR}/Gamarr.Console.exe" -nobrowser >"$LOG" 2>&1 &
PID=$!
trap 'kill "$PID" 2>/dev/null || true' EXIT

die() {
  echo "::error::$1" >&2
  tail -n 80 "$LOG" >&2
  exit 1
}

echo "Waiting for ${BASE}/ping (up to 120s)..."
for i in $(seq 1 60); do
  if curl -fsS "${BASE}/ping" 2>/dev/null | grep -q '"status"[[:space:]]*:[[:space:]]*"OK"'; then
    echo "  answered after ~$((i * 2))s"
    exit 0
  fi
  kill -0 "$PID" 2>/dev/null || die "Gamarr exited before /ping answered"
  sleep 2
done

die "/ping did not answer within 120s"
