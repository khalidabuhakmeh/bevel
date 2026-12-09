# Agent instructions

## Keep command output small (this is a priority)

Every line a command prints goes into the session and is billed as tokens. CI logs and test output were the main
causes of rising session costs. Follow these rules for every task:

### GitHub Actions: use `eng/ci-status.sh`

```bash
eng/ci-status.sh              # wait for every run on the current HEAD commit, then summarize
eng/ci-status.sh <run-id>     # one specific run
```

It waits without printing anything, then prints one line per run. When a run fails, it adds the failed jobs and steps
and the last 40 lines of the failed-step logs. Exit code: 0 if all runs passed, 1 if any failed, 2 if no runs were found.

- **Never** run `gh run watch` without sending its output to `/dev/null`. Without a terminal it prints the full status
  tree again every few seconds.
- **Never** run `gh run view --log`. If the summary is not enough, use
  `gh run view <id> --log-failed | grep -i -m 20 'error'` or `| tail -n 60`.
- Do not poll with `sleep` loops around `gh run list`/`gh run view`. `eng/ci-status.sh` already waits.

### .NET tests: use `eng/test.sh`

```bash
eng/test.sh                                   # whole solution (Bevel.slnx)
eng/test.sh tests/Bevel.Markdown.Tests        # one project (dotnet test accepts only one)
eng/test.sh tests/Bevel.Markdown.Tests --filter "FullyQualifiedName~TocOutline"
```

It accepts the same arguments as `dotnet test`. It writes the full output to `artifacts/test-logs/` and prints only:
one result line per assembly, build errors with duplicates removed, and failures grouped by error message (count,
message, first source frame, and up to 3 test names). For example, 206 Playwright failures with one shared cause
print as a single 8-line group instead of 1,448 lines.

- **Never** run bare `dotnet test` or `dotnet build` with their full output in the session. Use `eng/test.sh`, or for
  builds `dotnet build <proj> --nologo -v q 2>&1 | grep -E ': (error|warning) ' | sort -u | head -n 30`.
- **Never** add `--logger "console;verbosity=detailed"`, `-v n`, `-v d`, or `-v diag` to a command whose output goes to
  the session. Detailed console logging made a passing run of `Bevel.Markdown.Tests` about 100 times larger (329 bytes to 36 KB).
- To investigate a failure, read the saved log in targeted pieces (`grep -n -A 30 '<TestName>' artifacts/test-logs/<log>`),
  or run that one test again with `--filter`. Do not print the whole log.
- Run the smallest test scope that covers your change first. Run the whole solution once, at the end.

### In general

- Pipe any command that could print more than about 100 lines through `tail`, `head`, or `grep`, or redirect it to a
  file and read only the parts you need.
- Prefer `--json ... --jq` output from `gh` over its tables or logs.
