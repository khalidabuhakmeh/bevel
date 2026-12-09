#!/usr/bin/env bash
# Low-output GitHub Actions status check, built for agent sessions where every line of output costs tokens.
# Waits for runs without printing anything, then prints one line per run. For a run that did not pass, it also
# prints the failed jobs and steps and the last few lines of the failed-step logs.
#
# Usage: eng/ci-status.sh [run-id ...]
#   No arguments: every workflow run for the current HEAD commit (CI, Docs, goldens, ...).
# Env:   CI_STATUS_LOG_LINES  maximum log lines printed per failed run (default 40)
#        CI_STATUS_APPEAR_SECS  how long to wait for runs to appear after a push (default 60)
# Exit:  0 if every run passed, 1 if any run did not pass, 2 if no runs were found.
set -euo pipefail

LOG_LINES="${CI_STATUS_LOG_LINES:-40}"
APPEAR_SECS="${CI_STATUS_APPEAR_SECS:-60}"

ids=("$@")
if [ ${#ids[@]} -eq 0 ]; then
  sha="$(git rev-parse HEAD)"
  waited=0
  while :; do
    # Read with a loop instead of mapfile, which the bash 3.2 that ships with macOS lacks.
    ids=()
    while IFS= read -r id; do [ -n "$id" ] && ids+=("$id"); done \
      < <(gh run list --commit "$sha" -L 20 --json databaseId --jq '.[].databaseId')
    [ ${#ids[@]} -gt 0 ] && break
    if [ "$waited" -ge "$APPEAR_SECS" ]; then
      echo "no workflow runs for ${sha:0:7} (is the commit pushed?)"
      exit 2
    fi
    sleep 5
    waited=$((waited + 5))
  done
fi

rc=0
for id in "${ids[@]}"; do
  # gh run watch redraws its screen in a terminal but adds a full copy to the output every few seconds when
  # there isn't one, which floods an agent session. Discard all of it and wait for it to exit.
  gh run watch "$id" -i 10 > /dev/null 2>&1 || true

  summary="$(gh run view "$id" --json conclusion,workflowName,headBranch,url \
    --jq '"\(.conclusion) \(.workflowName) [\(.headBranch)] \(.url)"')"
  conclusion="${summary%% *}"
  case "$conclusion" in
    success|skipped|neutral) echo "PASS $summary"; continue ;;
  esac

  rc=1
  echo "FAIL $summary"
  gh run view "$id" --json jobs --jq '
    .jobs[] | select(.conclusion != "success" and .conclusion != "skipped")
    | "  job \(.conclusion): \(.name)",
      (.steps[] | select(.conclusion == "failure" or .conclusion == "cancelled")
       | "    step \(.conclusion): \(.name)")'

  # Each line looks like "job<TAB>step<TAB>timestamp message". Keep only the message, then remove ANSI colour
  # codes and blank lines, and truncate very long lines.
  log="$(gh run view "$id" --log-failed 2>/dev/null \
    | cut -f3- \
    | sed -E 's/^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z ?//' \
    | sed -E $'s/\x1b\\[[0-9;]*[A-Za-z]//g' \
    | grep -v '^[[:space:]]*$' \
    | tail -n "$LOG_LINES" \
    | cut -c1-300 || true)"
  if [ -n "$log" ]; then
    echo "  --- last $LOG_LINES log lines of failed steps ---"
    printf '%s\n' "$log" | sed 's/^/  /'
  else
    echo "  (no failed-step log; the job was likely cancelled or timed out)"
  fi
done
exit "$rc"
