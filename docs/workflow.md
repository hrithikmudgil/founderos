# Working with Claude Code (cloud sessions): step by step

Everything here works from a browser on a phone. The GitHub repository `hrithikmudgil/founderos` is the memory of the project. A session knows only what is in the repository plus the message you send it, and sessions are disposable. Sources: Claude Code docs on [cloud sessions](https://code.claude.com/docs/en/claude-code-on-the-web), [getting started](https://code.claude.com/docs/en/web-quickstart), [cloud environments](https://code.claude.com/docs/en/cloud-environments) and [model configuration](https://code.claude.com/docs/en/model-config).

## Words used here

| Word | Meaning |
|---|---|
| Repo | The project folder on GitHub |
| `main` | The official, working version of the code. Nothing reaches it until you merge |
| Branch | A separate copy of the code where one session does its work |
| Session | One Claude Code chat that does one job |
| Backlog | The to-do list in [backlog.md](backlog.md). Each job has an ID such as A-01 |
| Pull request (PR) | A request to add a branch's changes to `main`. You can read every change first |
| CI | A robot on GitHub that builds and tests the code for every PR. Green tick = passed |
| Merge | Adding the PR's changes to `main` |

## A. One-time setup (about 45 minutes)

1. **Check your plan.** Cloud sessions need Pro, Max or Team (Enterprise needs a Claude Code seat). You should see a **Code** tab in the Claude app and at claude.ai/code. No Code tab means your plan does not include it.
2. **Create the repo (done).** `hrithikmudgil/founderos`, Private, created with a README. Cloud sessions only work on repositories that already exist.
3. **Connect GitHub to Claude.** Open claude.ai/code, choose Sign in with GitHub, approve. For a private repository also install the Claude GitHub App on it: https://github.com/apps/claude/installations/new. If `founderos` is missing from the repository list, this is the usual reason. The App also turns on Auto-fix (step 11). On a Team plan an Owner must first turn on the GitHub connector in organization settings.
4. **Put the project files in the repo.** The planning chat pushes the Stage 0 files to `main`. Check on github.com: the repo should show `CLAUDE.md`, `docs/`, `services/` and `.github/`, not only a README. Fallback: unzip `founderos-stage0-v2.zip` and use Add file, Upload files on github.com (easier on a computer). You never attach the zip to a Claude Code session, because a session reads the repo. After the push GitHub starts the first CI run by itself (Actions tab). Wait for it to finish.
5. **Protect `main`.** GitHub, Settings, Branches, add a rule for `main`: require a pull request, require the status check `ci-ok`, block force pushes. Sessions are told never to push to `main`, but they can push to any branch, so this rule is the hard guard. `ci-ok` appears in the list only after CI has run once.
6. **Set up the cloud environment (once).** An environment is the saved settings of the computer a session runs on. Do this in a browser at claude.ai/code, **before** you send the first message of a new session. The selector disappears after the first message, and a setup script only runs for sessions that start after you save it.
   1. On the new-session screen select the **first control in the row under the message box**. It shows the environment name, **Default**.
   2. Find **Default** under **Cloud** (select **Cloud**, or **More**, if the list is collapsed). Select the settings icon on the right of its row (on a computer it appears when you hover). If Default is your only environment, every session already uses it.
   3. **Network access** row: it must say **Trusted**. That is the default, so leave it. It already allows NuGet, Go modules, Docker Hub, npm, PyPI and Ubuntu apt. **None** would block installs.
   4. **Setup script** row: paste the script below. The .NET SDK is not pre-installed in cloud sessions, and this script installs .NET 10 (tested: about 16 seconds; it must finish in under about 5 minutes to be cached). The same script, with comments, is `deploy/cloud-env/setup.sh`.

      ```bash
      #!/bin/bash
      export DEBIAN_FRONTEND=noninteractive
      apt-get update -qq || echo "WARN: apt-get update failed"
      apt-get install -y -qq dotnet-sdk-10.0 || echo "WARN: .NET SDK install failed"
      dotnet --version || echo "WARN: dotnet is not available in this session"
      exit 0
      ```

   5. **Environment variables** row: paste these three lines (format `KEY=value`, one per line):

      ```
      DOTNET_CLI_TELEMETRY_OPTOUT=1
      DOTNET_NOLOGO=1
      BASH_DEFAULT_TIMEOUT_MS=600000
      ```

   6. Select **Save changes**.
7. **Keep secrets out.** A key such as `GEMINI_API_KEY` is a password. Never put it in the environment variables (anyone who can use the environment can read it, and Claude could copy it into a file that goes to GitHub) and never in a committed file. You do not need a key now: cloud sessions and CI use the mock and rules providers, and the app falls back to its rules provider when no key is set. Only for a live Gemini demo: create a free key in Google AI Studio and put it in a `.env` file on the computer that runs the demo. The repo's `.gitignore` already ignores `.env`.

## B. The loop for every backlog item

The loop is the same five moves for every job in the backlog: start a session, let it build, review, let CI check, merge.

8. **Start a session.** Tap this link. It opens the new-session screen with the repository and the first message already filled in:

   <https://claude.ai/code?repositories=hrithikmudgil/founderos&prompt=Read%20CLAUDE.md%2C%20docs%2Fproduct-brief.md%2C%20docs%2Fplan.md%2C%20docs%2Fbacklog.md%2C%20docs%2FSTATUS.md%20and%20docs%2Fprompts.md.%20Implement%20backlog%20item%20A-01%20only%2C%20following%20the%20A-01%20prompt%20in%20docs%2Fprompts.md%20exactly.>

   Before you press Enter, check four things: the repository `hrithikmudgil/founderos` (selector below the message box), the branch `main` (control after the repository), the environment **Default** (first control in the row under the box) and the mode **Accept edits** (the mode dropdown, which also offers Plan and Auto). For another job, change `A-01` in the message to that job's ID. The detailed prompt for each job is in [prompts.md](prompts.md). **One job per session** means: never give one session two jobs, and start a fresh session for the next job.
9. **Walk away.** Sessions keep running when you close the app. Answer if Claude asks a question. After a few idle minutes the computer pauses; your next message wakes it.
10. **Review.** When the session pushes its branch, open the **Changes** card (it shows lines added and removed). Select a line to leave a comment if something looks wrong. When it looks right, select **Create PR**.
11. **Let CI judge.** Wait for the `ci-ok` check on the PR. If it is red, tell the session "watch this PR and fix any CI failures or review comments" (Auto-fix, needs the GitHub App), or paste the failing log. If the PR conflicts with `main`, ask the session to rebase; Auto-fix does not notice conflicts.
12. **Merge (squash)** when CI is green and the PR's "How to verify" steps hold. Start the next job from the updated `main`.

## C. Order and limits

- **Order.** Some jobs need the code of other jobs. **A-01 first and alone** (the shared .NET library). Merge it. Then A-02, A-03, A-04 and A-08, with A-05, A-06 and A-07 alongside, then A-09 and A-10. Later sprints follow [backlog.md](backlog.md).
- **Limits.** Cloud sessions share your plan's usage limits with everything else you do in Claude, and parallel sessions use them up faster. Start with two or three sessions at a time and finish open PRs before starting more.
- If **Projects** appears in the claude.ai/code sidebar (beta on Pro and Max, not on Team), you can hand one conversation a whole sprint and let Claude start the threads. Otherwise start sessions yourself.

## D. Model and effort

Leave both on their defaults. A new cloud session uses your account's default model (the docs name Opus 5.5 for paid plans) at effort `medium`, which is a good setting for this project. Effort means how hard Claude thinks and checks before answering: higher is slower and uses much more of your limit.

- **Hit a usage limit?** Send `/model sonnet` as a message in the session to use Sonnet 5.5, which is cheaper. Cloud sessions take the value as an argument; the picker used in a terminal does not open. `/effort medium` sets effort the same way.
- **Do not use** `xhigh` or `max` effort, or the Fable models, for routine jobs.
- **Claude skips tests or files?** Send `/effort high` for that session.
- Hard jobs worth the default (or stronger) model: A-01, B-05, C-01 to C-03, D-01. Simple jobs are fine on Sonnet.

## E. Checkpoints only you can do

- **Tags.** Sessions cannot push tags. At each milestone go to GitHub, Releases, Draft a new release, create the tag on `main`: `v0.1` when Sprint A is merged, `v0.2` after Sprint B, `v0.9` at code freeze, `v1.0` for the final version.
- **Smoke test at each tag.** On a laptop: `git pull && docker compose --profile apps up -d --build`, then click through the UI. Without a laptop: ask a session to run the stack in its computer (Docker is available there) and report health checks and request results.
- **Keep [STATUS.md](STATUS.md) honest.**

## F. When something goes wrong

| Symptom | Fix |
|---|---|
| `dotnet: command not found` in a session | The setup script was not saved before the session started. Save it (step 6) and start a new session |
| Session stalls while starting | The setup script is failing or takes over about 5 minutes. Trim it. Check status.claude.com |
| A long build is cut off | Foreground commands wait 2 minutes by default. `BASH_DEFAULT_TIMEOUT_MS=600000` raises that to 10 minutes |
| Session expired | Reopen it at claude.ai/code. The conversation comes back; running commands do not |
| Rate-limit or usage message | Finish open PRs before starting new sessions; run fewer in parallel; see section D |
| CI is red and the session cannot reproduce it | Paste the CI log; ask it to run the same commands as `.github/workflows/ci.yml` |
| Private repository not listed | Install the Claude GitHub App on it (step 3) |
| Session started before you edited the environment | Start a new session; an existing one keeps the old settings |

## G. Optional, if you get a laptop

Install Claude Code, run `claude` in the repository, run `/web-setup` once, then `claude --cloud "task"` starts cloud sessions from the terminal and `claude --teleport` pulls a cloud session's branch and conversation into your terminal to debug locally.
