# Unity editor lock

**Status:** built and smoke-tested from Git Bash (acquire/release/wait/timeout/re-entrant/stale pid). Not yet exercised by real parallel sessions.

## Problem
Many Claude sessions share one checkout and one Unity editor (`unity command ...`, port 7800). Parallel recompiles, Play Mode entries and builds race each other (domain reload mid-test, stopped Play Mode, modal dialogs).

## Where the code is
- `Tools/unity-lock.sh` (bash; works from PowerShell too via `bash Tools/unity-lock.sh ...`).
- Lock state: directory `Temp/UnityLock/` with an `info` file (owner, mode, pid, since, expires, cmd). `Temp/` is gitignored.
- Rule for sessions: section "Unity lock" in `CLAUDE.md`; recipe in memory `unity-cli-recipes`.

## Usage
| Command | Meaning |
|---|---|
| `run <label> [--wait S] -- cmd...` | lock for one command, auto-release on exit |
| `acquire <label> [--wait S] [--ttl MIN]` | hold across a sequence (default wait 900 s, lease 20 min) |
| `release <label> [--force]` | give back |
| `status` | `FREE` or who/since/lease/command |

## Decisions and deviations
| Decision | Why |
|---|---|
| Wrapper script, not interception of `unity` | The CLI is a standalone binary on PATH that sessions call directly; cannot be hooked. So the lock is cooperative: it works only if sessions follow the CLAUDE.md rule. |
| `mkdir` as the atomic primitive | Atomic on NTFS and in Git Bash, no extra tools. |
| Same label is re-entrant | `run` inside an `acquire`d sequence just runs; no deadlock. Labels must be unique per session (use the session name). |
| Stale detection: `acquire` = lease expiry (20 min, re-run to extend); `run` = owner pid dead or >60 min | A held sequence has no process to watch, so it uses a lease; a wrapped command does have one. |
| Visibility = `status` and the wait message naming owner and command | A true UI was not feasible; waiters print who they wait for. |

## Known gaps
- Cooperative only: a session that calls `unity` directly bypasses it; the editor is not protected from the user's own actions.
- Long builds/tests inside an `acquire` need the lease extended (>20 min) or `--ttl` raised; otherwise another session may break the lock.
- `run` inside someone's `acquire` with a different label waits like any other command.
- Pid check relies on Git Bash pids; a killed `bash` is detected, a killed parent terminal may leave the lock until the 60 min cap.
- Not tested with real concurrent sessions or from PowerShell invocation.

## Process notes
- If a lock is stuck: `bash Tools/unity-lock.sh status`, then `release --force` only if the owner session is clearly gone.

## Implementation log
- 2026-10-17: script, CLAUDE.md rule, doc, memory note added.
