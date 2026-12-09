#!/usr/bin/env bash
# Runs `dotnet test` with output short enough for agent sessions, where every line printed costs tokens.
# The full console output goes to artifacts/test-logs/. On stdout the script prints only:
#   - one result line per test assembly
#   - build errors, with duplicates removed
#   - failures grouped by error message: count, the message (at most 6 lines), a few test names, and the first
#     stack frame with a source location
# Why: a shared fixture that breaks makes every test in the project fail with the same stack trace. A run with
# 206 identical Playwright failures printed 1,448 lines (178 KB, about 45k tokens). This script prints it as one group.
#
# Usage: eng/test.sh [dotnet test args...]     e.g. eng/test.sh tests/Bevel.Markdown.Tests --filter "FullyQualifiedName~Toc"
#        No arguments: tests Bevel.slnx.
# Env:   TEST_MAX_GROUPS  maximum failure groups printed (default 10)
# Exit:  the exit code of dotnet test.
set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
LOG_DIR="$ROOT/artifacts/test-logs"
mkdir -p "$LOG_DIR"
LOG="$LOG_DIR/test-$(date +%Y%m%d-%H%M%S).log"
MAX_GROUPS="${TEST_MAX_GROUPS:-10}"

[ $# -eq 0 ] && set -- "$ROOT/Bevel.slnx"

# Match CI's hang guard so a stuck test ends with an error instead of blocking the session.
dotnet test "$@" --nologo --blame-hang-timeout 8m --blame-hang-dump-type none > "$LOG" 2>&1
rc=$?

# One line per test assembly (Passed!/Failed! summary). Drop the "Duration ..." noise but keep the assembly name.
grep -E '^(Passed|Failed)!' "$LOG" | sed -E 's/, Duration: [^-]+- / /; s/ \(net[0-9.]+\)$//'

# Build errors appear once for each project that references the broken one, so remove duplicates.
errors="$(grep -E ': error [A-Z]+[0-9]+' "$LOG" | sed -E 's/^ +//; s/ \[[^]]*\.(cs|fs|vb)proj[^]]*\]$//' \
  | sed "s|$ROOT/||g" | sort -u)"
if [ -n "$errors" ]; then
  echo "build errors ($(printf '%s\n' "$errors" | wc -l | tr -d ' ') unique):"
  printf '%s\n' "$errors" | head -n 20 | cut -c1-300 | sed 's/^/  /'
fi

# Group failed tests by their error message (first 6 lines).
awk -v root="$ROOT/" -v max="$MAX_GROUPS" '
  function flush() {
    if (name == "") return
    key = (msg == "" ? "(no error message)" : msg)
    if (!(key in count)) { order[++n] = key; frame[key] = loc }
    count[key]++
    if (count[key] <= 3) names[key] = names[key] "    " name "\n"
    name = ""; msg = ""; loc = ""; section = ""; mlines = 0
  }
  /^  Failed / {
    flush()
    name = substr($0, 10); sub(/ \[[^]]*\]$/, "", name); total++
    next
  }
  name != "" && /^  Error Message:/ { section = "msg"; next }
  name != "" && /^  Stack Trace:/   { section = "stack"; next }
  name != "" && /^  Standard Output Messages:/ { section = "out"; next }
  # Keep up to 6 message lines. xUnit puts the useful Expected/Actual detail after a generic first line.
  name != "" && section == "msg" && $0 ~ /[^ ]/ && mlines < 6 {
    line = $0; sub(/^ +/, "", line); mlines++
    msg = (msg == "" ? "" : msg "\n    ") substr(line, 1, 300)
  }
  name != "" && section == "stack" && loc == "" && / in .*:line [0-9]+/ {
    loc = $0; sub(/^ +/, "", loc); gsub(root, "", loc)
  }
  /^(Passed|Failed)!|^Test run for / { flush() }
  END {
    flush()
    if (total == 0) exit
    printf "failed tests: %d in %d group(s) by error message\n", total, n
    for (i = 1; i <= n && i <= max; i++) {
      k = order[i]
      printf "[%d] x%d  %s\n", i, count[k], k
      if (frame[k] != "") printf "    %s\n", substr(frame[k], 1, 300)
      printf "%s", names[k]
      if (count[k] > 3) printf "    ... and %d more\n", count[k] - 3
    }
    if (n > max) printf "... %d more group(s); see the log\n", n - max
  }
' "$LOG"

if [ "$rc" -ne 0 ] && ! grep -qE '^(Passed|Failed)!' "$LOG" && [ -z "$errors" ]; then
  echo "dotnet test exited $rc with no test summary; last lines of the log:"
  grep -v '^[[:space:]]*$' "$LOG" | tail -n 15 | cut -c1-300 | sed 's/^/  /'
fi

echo "exit $rc; full log: ${LOG#$ROOT/}"
exit "$rc"
