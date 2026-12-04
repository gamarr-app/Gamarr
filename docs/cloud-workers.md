# Cloud workers

Code work on this repo can be handed to a Claude Code cloud session. This file
is the protocol that session follows. If you are that session, read all of it
first: whoever sent you sees only the commits you push and the report commit
you end with.

Your task starts with a line `Cloud-Run: <id>`. That id is yours for the run.

## Where CLAUDE.md does not apply

- **`.env` and the Sentry token:** your clone has neither. Don't create them.
- **The live instances on ports 6767 and 9696:** they aren't reachable from
  your VM.
- **Worktrees:** work in the clone you were given.

Everything else in CLAUDE.md holds.

## Setup

The SessionStart hook runs `scripts/dev/cloud-session-start.sh`, which installs
the .NET 10 SDK in `~/.dotnet`, the Node packages and the NuGet packages. If it
reported a failure, fix that first and run it again:

```sh
CLAUDE_CODE_REMOTE=true scripts/dev/cloud-session-start.sh
```

Besides the default allowlist, the environment needs these domains:

- `builds.dotnet.microsoft.com`: the .NET SDK
- `pkgs.dev.azure.com` and `*.blob.core.windows.net`: the NuGet feeds in
  `src/NuGet.config`
- `cdn.playwright.dev` and `playwright.download.prss.microsoft.com`: the browser
  for the browser tests

If one is blocked, say which in the report.

## Checks

Run these before you push, and fix what they report. Run long ones in the
background, since a foreground command is limited to 10 minutes.

- **Backend changes:** `make backend`, then `make test`. `make test` runs only
  the Core tests. If you changed another project, also run its tests:
  `dotnet test src/<project>.Test --filter "Category!=IntegrationTest&Category!=ExternalIntegrationTest&Category!=AutomationTest"`.
- **Frontend changes:** `make check` and `yarn format:check`.
- **Changes to what a page shows or does:** the browser tests. They start a
  throwaway Gamarr with mock metadata and save screenshots in
  `_tests/net10.0/screenshots`. Look at the screenshots too.

  ```sh
  make build
  node _tests/net10.0/.playwright/package/cli.js install --with-deps chromium
  dotnet test _tests/net10.0/Gamarr.Automation.Test.dll \
      --filter "Category=AutomationTest&Category!=ExternalAutomationTest"
  ```

If a test fails, check whether it also fails without your change before you
decide it isn't yours. The report names every check you ran and its result, and
every check you couldn't run.

## Commits

- Every work commit ends with a `Cloud-Run: <id>` trailer, in the same last
  paragraph as any `Co-Authored-By:` line.
- The repo is public. Put no names, email addresses, host names, IP addresses,
  tokens or other private data in a file or a commit message. If the task seems
  to need any, stop and say so in the report.
- Commit as `Claude <noreply@anthropic.com>`.

## Landing

Push to `main`, with no side branch and no pull request:

```sh
git fetch origin main
git rebase origin/main
git push origin HEAD:main
```

If the rebase brought in changes to code you touched, run the checks again
before pushing. If the push is refused because `main` moved, repeat all three
commands. If it is refused for another reason, don't push anywhere else: say so
in the report.

Push all your work at once. Each push cancels the CI run in progress on `main`,
and each green run releases a nightly build. Don't wait for CI: whoever sent you
watches it.

## The report commit

Every run ends with exactly one report commit on `main`, even if the work failed
or you pushed nothing. It is the only thing that tells the sender you finished.
Finish within three hours, and report what is left undone.

- **Subject:** `Cloud report: <a few words on the task> [skip ci]`
- **Body:** what is done, what isn't and why, the full SHA of each commit you
  pushed, the result of each check, and anything you are unsure of.
- **Last paragraph:** the trailer `Cloud-Report: <id>`, not `Cloud-Run:`.

Push it on its own, after your work is on `main`. `[skip ci]` applies to the
whole push, so work pushed with it would never be tested.

```sh
git commit --allow-empty -F /tmp/report.txt
git fetch origin main
git rebase origin/main
git push origin HEAD:main
```

## Not yours to do

- Don't open pull requests, push other branches, create tags or publish
  releases.
- Don't start or rerun GitHub Actions workflows.
- Don't comment on or close issues.
- Don't start other cloud sessions or send push notifications.
