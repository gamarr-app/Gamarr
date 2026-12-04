#!/usr/bin/env bash
# SessionStart hook (.claude/settings.json) for a Claude Code cloud session:
# installs the .NET SDK and the packages, then points the session at
# docs/cloud-workers.md. Every Claude Code session in a checkout runs it, so
# it exits at once anywhere but a cloud VM. Every step is quick when it has
# nothing to do, so a resumed session can run it again.
#
# Stdout reaches the session's context, so install output goes to a log.
[ "${CLAUDE_CODE_REMOTE:-}" = "true" ] || exit 0

set -uo pipefail
cd "$(dirname "$0")/../.." || exit 1

log=/tmp/gamarr-cloud-setup.log
: > "$log"

step() {
    local what=$1
    shift
    "$@" >> "$log" 2>&1 && return
    echo "cloud-session-start: $what failed. Fix it before starting the task," \
         "then follow docs/cloud-workers.md. Last lines of $log:"
    tail -n 15 "$log"
    exit 0  # the session still starts, and reads why above
}

# The Makefile expects the SDK here.
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
if [ -n "${CLAUDE_ENV_FILE:-}" ]; then
    cat >> "$CLAUDE_ENV_FILE" <<'ENV'
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
ENV
fi

install_sdk() {
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
        && bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$DOTNET_ROOT"
}

step "turning on the git hooks" git config core.hooksPath scripts/hooks
step "installing the .NET 10 SDK" install_sdk
step "yarn install" yarn install --frozen-lockfile
step "dotnet restore" dotnet restore src/Gamarr.sln

echo "Cloud session on Gamarr: .NET $(dotnet --version) and Node $(node --version) are ready." \
     "Read docs/cloud-workers.md now and follow it; it overrides CLAUDE.md where they differ."
