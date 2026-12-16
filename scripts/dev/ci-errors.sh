#!/bin/bash
# Print everything that went wrong in a CI run, deduplicated across its jobs:
# compiler and style errors, ESLint and Prettier findings, failed tests.
#
#   scripts/dev/ci-errors.sh <run-id>
#
# The macOS unit-test job builds with warnings left as warnings, so its log
# lists the style warnings of every project, also those Backend Build never
# reached. It is read whether or not that job failed.

set -uo pipefail
export LC_ALL=C # logs hold bytes that are not valid UTF-8

RUN_ID="${1:?usage: $0 <run-id>}"
LOG=$(mktemp)
trap 'rm -f "$LOG"' EXIT

JOBS=$(gh run view "$RUN_ID" --json jobs --jq \
    '.jobs[] | select((.conclusion == "failure" and .name != "Build Complete") or (.name | startswith("Unit Tests (macos"))) | .databaseId')
if [ -z "$JOBS" ]; then
    echo "no failed jobs found for run $RUN_ID" >&2
    exit 1
fi

for job in $JOBS; do
    # Drop the "job<TAB>step<TAB>timestamp " prefix, colours and runner paths,
    # so the same finding from two runners is the same line.
    if ! gh run view "$RUN_ID" --job "$job" --log > "$LOG.raw"; then
        echo "could not read the log of job $job" >&2
    fi
    cut -f3- "$LOG.raw" | tr -d '\r' | perl -pe '
        s/^\S+ //; s/\e\[[0-9;]*m//g; s/^\s*\d+>//; s/^##\[error\]//;
        s{\\}{/}g; s{[^\s(\[]*/Gamarr/Gamarr/}{}g' >> "$LOG"
done
rm -f "$LOG.raw"

echo "== Compiler and style"
grep -oE '[^ ]+\.cs\([0-9,]+\): (error|warning) [A-Z]+[0-9]+: .*' "$LOG" |
    sed -E 's/ \[[^]]*\]$//; s/ \(https[^)]*\)//; s/: (error|warning) /: /' | sort -u | head -60

echo "== Frontend lint"
awk '/^frontend\/.*\.(tsx?|jsx?|css)$/ { file = $0 }
     /^ +[0-9]+:[0-9]+ +error / { print file ":" $0 }
     /^\[warn\] frontend/ { print }' "$LOG" | sort -u | head -40

echo "== Failed tests"
awk '/^  (Failed|●) / { name = $0; sub(/ \[[^]]*\]$/, "", name); keep = !seen[name]++; left = 7 }
     keep && left-- > 0 { print substr($0, 1, 300) }' "$LOG" | head -120
