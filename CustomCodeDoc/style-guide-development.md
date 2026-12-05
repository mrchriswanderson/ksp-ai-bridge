---
name: style-guide-development
description: Chris's generic development style guide, for any project, repository, fork or Docker stack. It covers how agents work with the operator, how documents and files are written (the standard header and footer, Markdown front matter and History), the repository layout, forks, scripts, Docker images, stacks and Environment files (the VPS / ID / PRE / GROUP naming scheme), dependencies, secrets, git and session continuity. Copy it into a new project unchanged and fill in the placeholders.
metadata:
  status: current -- a living document; review and extend it
  owner: Chris
  written: 2026-10-25
---

# Development style guide (generic)

**What this is.** The house style for any project: a new repository, a fork of someone
else's code, a Docker stack, or a set of scripts. It is project-neutral. Copy it into a
new project as `CustomCodeDoc/style-guide-development.md` and replace the placeholders
in the table below. Give it to an agent at the start of the work: **"read
`CustomCodeDoc/style-guide-development.md` and follow it"**.

**What this is not.** It is not a procedure for one project. Each project keeps its own
procedures (session start, merges, new containers, releases) in its own
`CustomCodeDoc/`, and those procedures follow this guide. Where a project needs a
different rule, it writes the difference in its `CustomCodeDoc/README.md` sec. Conventions
and gives the reason. The project's rule wins for that project.

**Placeholders used in this guide:**

| Placeholder | Means | Example | In ksp-ai-bridge |
| --- | --- | --- | --- |
| `<Project>` | The product or programme name, used in file headers | `My Product` | `KSP AI Bridge (fork)` |
| `<repo>` | The repository name | `my-service` | `ksp-ai-bridge` |
| `<operator>` | The person who decides, reviews and commits | `Chris` | `Chris` |
| `<operator-email>` | The operator's commit address | `name@example.com` | The address git already has (`git config user.email`); not written in this public repository |
| `<app>` | The main application or service name, short and lowercase | `api`, `portal` | `aibridge` (the plugin, `AIBridge.dll`) and `ksp` (the MCP server's name in `.mcp.json`) |
| `<Name>` | The image family name, used in folder names | `Docker-MyStack` | Not used: no Docker (style-guide sec. 0) |
| `<user>` / `<uid>` | The unprivileged account that runs the work in containers | `appuser` / `1502` | Not used |
| `<svc-user>` / `<svc-uid>` | The account that owns installed tools | `service` / `1501` | Not used |
| `<image-repo>` | The registry path of the images | `myorg/my-stack` | Not used |
| `<tz>` | The operator's time zone | `America/Los_Angeles` | `America/Los_Angeles` |
| `VPS`, `ID`, `PRE`, `GROUP`, `ROLE` | The Docker naming variables | sec. 9.3 | Not used |

> **In ksp-ai-bridge** this guide is the baseline and [`style-guide.md`](style-guide.md) is the project's own guide.
> Where the two differ, `style-guide.md` wins (its sec. 0 lists every difference, with the reason). This copy is kept
> as it is in Chris's other projects, so they can be compared and kept in step.

> **RULE 0: only the operator commits, pushes, merges, switches branches or completes
> a pull request.** Agents leave their work in the working tree, say what they
> touched, and stop.

---

## 0. Principles

1. **Development happens inside Docker containers.** Each project has its image, its
   stacks and its dev container defined in `CustomCodeDocker/`, checked in (sec. 9). A
   developer or an agent works inside a container, not on the host. A new container
   can be built from the repository at any time.
2. **Check in, check out, carry on.** Write everything down on the assumption that
   the next person checks the repository out into a **fresh container** and must
   continue from exactly where the work stopped. They have no memory of this session,
   no chat history and no files outside git. This means:
   - procedures are numbered steps that can be run in order, from a clean checkout
     (sec. 4);
   - the state and the next action are in `session-resume.md` (sec. 12);
   - every change has its reason in the CHANGELOG (sec. 6) and in its file's footer (sec. 3);
   - templates list every setting that a new container needs (sec. 11);
   - **if something only works because of a step that is not written down, it is not
     done yet.**
3. **Languages:** **Node.js with TypeScript** first, **Rust** second, **bash** for
   glue and for anything inside an image (sec. 8).
4. **Small and visible beats clever.** Keep a file inline while it is small. Give it
   its own checked-in file once it grows (sec. 9.1). Prefer one clear way of doing a thing
   over options.

## 1. Working with the operator (rules for agents)

1. **RULE 0** (above). A phrase such as "start the usual run" is not permission to
   commit. When a step that moves a branch or tag is next, ask **one explicit
   question** that names the exact branch, tag or command, and put the recommended
   option first.
2. **The operator makes the decisions.** Do every read-only step first. Then present
   the choice, with a recommendation. Do not assume a major decision.
3. **Ask before anything that takes more than 5 minutes.** This covers tests, builds,
   typechecks, installs, scripts, and documented steps, even when a checklist says to
   run them. Say what it is, how long it takes, and whether it is needed (or what a
   shorter check would prove). Then wait for a yes. Quick, targeted checks need no
   question. If you are not sure of the time, ask.
4. **Say which model you are** in the first reply: the provider, the model ID and the
   effort level.
5. **Git wins.** If a hand-off note disagrees with `git status` or `git log`, the note
   is stale. Say so and correct it.
6. **When the operator says something has started** (a server, a container, an
   install), read its logs first. Report every ERROR and WARN, with an explanation for
   each, before you do anything else.
7. **End a hand-off with what you touched:** "N files modified, here is what each
   does", and a draft commit message. If a build changed what a browser loads, add
   "reload the page first".
8. **Write findings down when you find them.** Write them in the repository, not only
   in your memory (sec. 12).

## 2. Writing style

This applies to documents, notes, code comments and commit messages.

- **Plain English, short sentences, one idea per sentence.** Name the actual thing:
  the file, the variable, the command. Avoid vague words like "the issue" or "the
  config".
- **Say why.** A rule without a reason is lost at the next change. Give the reason on
  a **Why:** line, or as an attribution with a quote:
  *(<operator>, 2026-10-15: "time is important")*.
- **Date the decisions** with the date they were made: *"Adopted 2026-09-14, at the
  operator's request."*
- **Bold the one fact that a fast reader must not miss.** Do not bold whole
  paragraphs.
- **Use a table for anything with rows**: files and what they hold, checks and what to
  do, before and after. A two-column `| | |` table with **bold** keys makes the
  summary under a title.
- **Use callouts (`>`) for rules and traps**: "**RULE 0 applies.**", "**Trap:** ...".
- **Dates use the operator's time zone**, always: `TZ=<tz> date +%F`. Containers and
  servers usually run on UTC, which can put the date a day off.
- **Paths use `/`, never `\`**, everywhere, also on Windows hosts.
- **Write names, not values.** Name a secret's variable. Never write its value in a
  document, a log or a chat.
- **Define status words once and use them strictly** (sec. 6).
- **Write a number from someone else's tracker in full**, as `owner/repo#1234`, so it
  cannot be read as one of our work items (`#1234`).
- **Commit messages** start with the work they belong to, then state the result in
  plain words: `cs12 sec. 3: the import skips empty rows`, `docs: the restore procedure`.
  Add the work item when there is one.

## 3. The standard header and footer (files that take `#` comments)

**Every file of ours** that takes `#` comments gets this header and footer. That
includes shell scripts, Dockerfiles, compose and other YAML files, `Environment-*.txt`,
`.conf`, `.toml`, Python files, lists that allow comments, **and `.env` files and their
templates** (git-ignored or secret, they are still ours). Add them when you create a
file. Convert an old file the next time you edit it. Upstream's files in a fork are not
ours: one we change gets no header, only a footer of change notes (sec. 7).

**Scripted edits count** (`sed -i`, a script rewrite, `printf >>`): bump `Version:` and
`Changed:` and append a footer entry, as for a hand edit. Never append to the end of the
file: the footer is the end, so a new key goes into the body above it. A secrets file is
edited without printing its values, but its header and footer are not secret: read them
before and after the edit. A session-start check can warn when a `.env`'s footer is not
last or its `Version:` does not match the template's.

They do **not** apply to JSON (it has no comments), Markdown (sec. 4), or files that
belong to upstream or a vendor (they are not ours to restructure).

**Header**, at the very top. A line that must come first, such as `#!/usr/bin/env bash`
or `# syntax=docker/dockerfile:1.6`, stays above it.

```
#=====================================================================================\
# Project: <Project>
#    Repo: <repo>
#    File: scripts/check-workspace.sh
# Version: 1.0.0
# Changed: 2026-10-25 03:42:10 PM PDT
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   What the file does, how to use it (commands, arguments, variables, exit status)
#   and its standing rules. Everything a reader needs before the code.
#
#   Usage:
#     scripts/check-workspace.sh            # what this does
#     scripts/check-workspace.sh --brief    # what this does
#-------------------------------------------------------------------------------------/
```

**Footer**, at the very end. In a script, put it after the last command, so it can
never run.

```
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-10-25 - 1.0.0: First version (<operator>: why it was asked for).
# 2026-10-26 - 1.0.1: What changed and why. Continuation lines are indented to
#              line up under the text.
#-------------------------------------------------------------------------------------/
```

Rules:

- **Each rule line is 87 characters**: `#`, then 85 `=`, `+` or `-`, then the end mark
  (`\`, `|`, `/`). No trailing space.
- `Project:` is the product, `Repo:` the repository. Right-align the labels on the
  colon, as shown.
- `File:` is the path from the repository root, with `/`.
- **Change `Version:` and `Changed:` with every edit.** Use semantic versions. A file
  that is built into an image can carry the image number as its patch number
  (`1.1.214` for image `v214`).
- **`Changed:` is the date and time of the edit in the operator's time zone**, from
  `TZ=<tz> date '+%F %I:%M:%S %p %Z'`. An older header gets the time when the file is
  next edited.
- **Only the dated history goes in the footer.** Put the oldest entry first. **Append**
  each new entry above the closing line, starting `YYYY-MM-DD - <version>:`. Old
  entries keep their old date format, because they are history.
- **If you find a standing rule inside an old history entry, copy it up to `Notes:`.**
- **Why the history is at the bottom:** at the top, it grows with every change and
  pushes the code down. Line numbers quoted in logs, documents and reviews then go
  stale.
- A script's `--help` can print its own `Notes:` lines (`sed -n '<from>,<to>p' "$0"`).
  Then the header is the help.

## 4. Markdown documents

**Front matter** at the top. It takes the place of the `#` header.

```yaml
---
name: kebab-case-file-name          # the file name without .md
description: One or two sentences -- what it covers and when to open it. Agents
  choose documents by this line, so make it specific.
metadata:
  status: current                   # or: draft, built <date>, history
  owner: <operator>
  written: 2026-10-25
---
```

**Body, in this order:**

1. `# Title`, then a short **What this is** paragraph, and a **What this is not**
   paragraph that points to the documents that cover the rest.
2. The two-column summary table (`| | |`): the files, the commands and the related
   documents.
3. The rule callouts that apply (`> **RULE 0 applies.** ...`).
4. **Numbered sections** (`## 1. ...`), cited elsewhere as `sec. 3.2`. Once a section number
   has been cited, keep it. If you must renumber, say so at the top.
5. **`## History`** at the end: a `| When | What |` table with the **newest row
   first**, as in the change log. One row per change, with the reason (in the
   operator's words when they gave them).

**Also:**

- **File names are kebab-case**, with no spaces. Plan documents are dated:
  `YYYY-MM-DD-slug.md`.
- **Links are standard Markdown links, relative to the document**
  (`../reference/backup.md`), not `[[wikilinks]]`. Then they work in Obsidian, GitHub,
  Azure Repos and VS Code.
- **If a procedure can be run by name, say so**: *Ask any agent: "run
  new-dev-container"*. Write it as numbered steps, with each step's command in a code
  block.
- **Keep procedures and registers current. Logs are append-only.** Move history to
  `archive/` when it no longer describes the current code.
- **Give each runnable step its expected result**: "must print nothing", "expect
  `worker enabled`", "expected and harmless: ...".

## 5. Repository layout

Our own material sits in `CustomCode*` folders at the repository root. In a fork, this
keeps it apart from upstream's code. In a project of our own, use the same layout so
every project looks the same. Create only the folders that the project needs.

| Folder | Holds | Ships? |
| --- | --- | --- |
| `CustomCodeDoc/` | The documentation (below) | no |
| `CustomCodeScripts/` | Deploy-side scripts that go into the release or the image. Write them in bash; add no extra runtimes to the image. | **yes** |
| `CustomCodeBuildScripts/` | Build, release and verification scripts | no |
| `CustomCodeAdminTasks/<task>/` | Operator tooling, one folder per task: `README.md`, `scripts/`, and `skill/SKILL.md` when agents use it | no |
| `CustomCodeDev/` | Development and test tooling | no |
| `CustomCodeDevTemp/` | The dev container's state: the `.env`, instance data, logs, git-ignored; tracked: `dev.env.example` (the template for the `.env`, since 2026-10-29) and `*.md` | no |
| `CustomCodeDocker/` | Images, compose stacks, Environment files, `versions/` (sec. 9) | no |
| `CustomCode<Area>/` | One folder for each further area, each with a `README.md` | per area |

**`CustomCodeDoc/` layout:**

```
CustomCodeDoc/
  README.md                         the index: where the code lives, a "To... | Open" table, layout, conventions
  style-guide-development.md        this file
  session-start-and-checkpoint.md   what to do at the start of every session, and at each checkpoint (sec. 12)
  session-resume.md                 where the work stands now (checked in; one current section)
  new-dev-container.md              how to move to a new container, step by step
  devops-workflow.md                remotes, branches, pull requests, work items
  CHANGELOG.md                      one entry per work item, newest first (sec. 6)
  next-features.md                  what comes next
  change-sets/README.md             the register (forks only: sec. 7)
  change-sets/csNN-<slug>.md        one document per change set
  reference/                        how things work: toolchain, container, CLI, test plans, reviews
  archive/                          history: session logs, sync reports, retired change sets
```

**Our agent skills** live with their task, in `CustomCodeAdminTasks/<task>/skill/SKILL.md`.
The tool folders only link to them: `.claude/skills/<name>` and `.agents/skills/<name>`.
A skill points to its procedure document and does not copy it. A `SessionStart` hook in
`.claude/settings.json` runs the workspace check (sec. 12).

## 6. Change log and status words

`CustomCodeDoc/CHANGELOG.md` is **append-only, newest first**, with **one entry per
work item**.

- **Add the entry when the work starts, and amend it as the work moves.** Do not write
  it up at the end, because the end is what a dropped connection takes away.
- **Every change to source code or scripts gets an entry or an amendment in the same
  turn, even a one-line fix.**

```markdown
## 2026-10-25 -- cs12 sec. 3: the import skips empty rows

**Status:** `AWAITING REVIEW` (uncommitted). **Model:** <provider model and ID>.
**Work item:** #1234

- **<operator>:** what was asked, in one line.
- **Area** (`path/`): what changed, file by file, with the reason.
- **Tests:** what ran, and the result.
- **Docs:** what was updated.
```

| Status | Means |
| --- | --- |
| `IN PROGRESS` | Being worked on now; `session-resume.md` points at it |
| `AWAITING REVIEW` | Code complete and tests green, but **uncommitted**; the operator commits |
| `COMMITTED` | On the branch; not necessarily released |
| `LIVE-VERIFIED` | Seen working on a running instance. **A green test suite does not earn it.** |
| `RETIRED` | Deliberately removed; kept so that old references still resolve |

## 7. Forks

Follow this section when the project carries changes on top of someone else's code.

- **Remotes.** `origin` is our repository, wherever it is hosted. Upstream is a
  **fetch-only** remote, `oss` or `upstream`, with its push URL disabled:
  `git remote set-url --push <remote> DISABLE`. Check it before any merge work. A
  remote lives in `.git/config`, so add it again on every fresh clone.
- **Never propose changes to upstream** unless the operator asks. Changes to a fork of
  a tool go in as pull requests **inside our fork**.
- **Leave upstream's files alone when a file of ours can do the job.** Link to
  upstream's documents from `CustomCodeDoc/`; do not edit them. Leave upstream's CI
  and `.github/` files in place: deleting them causes a conflict at every merge.
- **Every change to an upstream file belongs to a numbered change set.**
  - **What each change set needs:**
    - a document, `change-sets/csNN-<slug>.md`;
    - a row in the register (number, title, status, document, work item);
    - a collision note (what an upstream merge could break);
    - a CHANGELOG entry;
    - **`FORK:` markers** in the code: `// FORK: change set NN -- CustomCodeDoc/change-sets/csNN-<slug>.md`;
    - **guards** in a verify script: a pattern and an expected count per marked spot,
      so that a merge that silently drops the change fails the check;
    - **change notes in the file's footer** (2026-12-04): an upstream file we change
      gets no header, but a footer at its very end, in its comment form and with the
      standard rule lines, holding an entry per change: what was seen, why, what
      changed, how it was tested and what is still to test, what upstream has of it,
      and who made it (an agent names its model). The comment at each change stays one
      or two lines, the marker pointing to the footer, so the code does not grow. A
      fork with no change-set documents keeps its whole record there. Nothing private
      goes in it: a fork is usually public.
  - **Numbering:** take the next number from the register. **Numbers are permanent and
    never reused.**
  - **Its document** starts with a summary table: Change set, Work item, Status,
    Touches (files and versions), Related. Then come `## 1. Why (<operator>, <date>)`
    with the quote, the design, the test plan and the History.
- **Branches.**

  | Branch | For |
  | --- | --- |
  | `main` | The reviewed state |
  | `upstream-merge/<YYYYMMDD><letter>` | An upstream merge. The letter is always there (`a` first) and is never reused that day. |
  | `cs/<NN>-<slug>` | Work on a change set |
  | `fix/<work-item>-<slug>` | Any other fix |
- **Never squash an upstream merge.** Merge with no fast-forward, so that upstream's
  history and the merge base survive.
- A **monitoring fork** of upstream (optional) is only read, by URL, as a cross-check
  of what upstream shipped.

## 8. Languages and scripts

### 8.1 Languages

| Use | For | Notes |
| --- | --- | --- |
| **Node.js + TypeScript** (first choice) | Services, APIs, CLIs, plugins, UI, tooling of any size | TypeScript `strict`. Pin the Node version (`engines`, the image's `ARG`) and the package manager (`corepack`, a `packageManager` field). Commit the lockfile. Use the project's test runner (e.g. Vitest), and run `tsc` before a hand-off. |
| **Rust** (second choice) | Where speed, low memory, a single static binary, or safety at system level matters | Pin the toolchain (`rust-toolchain.toml`), commit `Cargo.lock`, build with `--locked`. |
| **bash** | Glue: entrypoints, supervised programs, install and check scripts, anything that runs inside an image | sec. 8.2. No extra runtime in an image for a script's sake. When a bash script outgrows "glue", rewrite it in TypeScript. |
| Others (Python, ...) | Only when a tool we depend on requires it, or the operator chooses it | Say why in the file's `Notes:`. |

### 8.2 Scripts

- **Use bash** for anything that ships or runs in an image. Start with
  `#!/usr/bin/env bash`, then `set -u`, or `set -euo pipefail` when every failure must
  stop the script.
- **Find the repository from the script's own path**
  (`ROOT=$(cd "$(dirname "$0")/<up to root>" && pwd)`), so the script runs from any
  directory.
- **Every function gets a header comment**, on the line above it: the word `Function`,
  the name, ` - `, and what it does. Example:
  `# Function emit - Print output message`
- **A check prints one line per item, `PASS`, `WARN`, `FAIL` or `INFO`, then a total.**
  - Give it `--brief` (WARN and FAIL only) and `--help` (printed from the header).
  - Exit status 0 means no FAIL.
- **A read-only check says so, and never prints a secret.** Read a `.env` file for the
  key *names* only.
- **Log lines name their source and level:** `[entrypoint] Info: ...`, `Warning: ...`,
  `Error: ...`.
- **Never put a password or key on a command line**, because it shows in `ps`. Pass it
  in the environment or in a file with mode 600, and delete helper files when you are
  done.
- **Stop on bad input. Do not guess.** A switch that is not `true` or `false` is an
  `Error`, not a default.
- **Stop an expected failure ahead of time. Do not learn to ignore it.** We read a log
  to find what changed or broke, so a line that fails on every run hides the one that
  matters. Fix the cause, for example by creating what is missing before the step that
  needs it. Do not filter the line out or write it off as harmless. If a line truly
  cannot be stopped, label it in the KNOWN/NOISE table with the reason.
- **Investigation scripts keep a KNOWN/NOISE table**, so that a known harmless line is
  labelled and nobody investigates it again.

## 9. Docker

### 9.1 Folders

```
CustomCodeDocker/
  0-<Name>/                 the image sources (not a stack)
    1-main/Dockerfile       the full image, with the test and debug tools
    2-client/Dockerfile     the slim image, with only what the work needs
    3-proxy/Dockerfile      the egress proxy sidecar (optional)
    4-<sidecar>/Dockerfile  further sidecars, numbered
    docker-scripts/         what is baked in: entrypoint.sh, supervisord.conf, helpers
    security/               seccomp and AppArmor profiles, with a README
  1-<edge-proxy>/           stacks, numbered in start order: the edge first (e.g. Traefik)
  2-<identity-provider>/    e.g. a self-hosted OpenID provider
  3-<forward-auth>/         login in front of the apps
  4a-<app>-main/            production stack
  4c-<app>-test/            test and development stacks
  X-<helper>/               helpers and test services (e.g. whoami)
  versions/vNNN/            what each image version installed (sec. 9.2)
```

**Everything the containers need is checked in, in this folder structure**: the
Dockerfiles, the scripts baked into the images, the compose files, the Environment
files (names and non-secret values, sec. 9.4) and the security profiles. A new host or a
new dev container is built from a checkout, never from files that live only on a
server.

**Small files stay inside the Dockerfile. Bigger ones move out.**

- **Inside, while it is small.** A short entrypoint, a few lines of `supervisord.conf`,
  or a small config file can be written in the Dockerfile itself, with a heredoc
  (`# syntax=docker/dockerfile:1.6` or later):

  ```dockerfile
  COPY --chmod=755 <<'EOF' /entrypoint.sh
  #!/bin/bash
  set -e
  echo "[entrypoint] Info: starting ${APP_HOST}"
  exec /usr/bin/supervisord -n -c /etc/supervisor/conf.d/supervisord.conf
  EOF
  ```

  Then the image is one file that you can read top to bottom.
- **Out, once it grows.** When the file needs its own logic, comments or history, or
  is about a screenful of lines, move it to `0-<Name>/docker-scripts/`
  (`entrypoint.sh`, `supervisord.conf`, helpers). There it gets the standard header
  and footer (sec. 3), and the Dockerfile `COPY`s it. The same applies to a long `RUN`
  step: move it into a script.
- **When you move a file out**, add a footer line to the Dockerfile and a first footer
  entry to the new file, each saying where the text came from.

### 9.2 Images

- **Use the current Ubuntu LTS as the base**, the same version as the hosts. When the
  base moves, write a review of what changes.
- **Put the build and push commands in the Dockerfile's `Notes:`**: the local build,
  the multi-architecture `buildx` build, and the push to `<image-repo>-<role>:vNNN`.
- **Give the whole image set one version** (`vNNN`), as an `ARG`/`ENV` pair. Rebuild
  every image in the set with that tag. Release versions of the application move
  separately.
- **Lock the tools the work depends on**:
  - an `ARG` holds each tool's exact version, and the tool is installed at that
    version;
  - **the build fails when the installed version differs**;
  - a comment beside the lock gives the reason and the command that checks for newer
    versions.

  ```dockerfile
  # <Tool>, LOCKED (<date>, <operator>): why it is locked, when it may move.
  #   npm view <package> version
  ARG TOOL_VERSION=1.2.3
  ENV TOOL_VERSION=${TOOL_VERSION}
  ```
- **Each image writes a manifest** of every package and version: OS packages, brew,
  npm. On the first container of a new version, copy the manifest into
  `versions/vNNN/`, compare it with the previous version, and review `CHANGES.md`
  (a verdict on every major change).
- **Fixed users with fixed UIDs.** `<user>` (`<uid>`) runs the work. `<svc-user>`
  (`<svc-uid>`) owns the installed tools. Home directories live on a volume, not in
  the image.
- **Main and client.** The main image carries the test and debug tools. **The client
  stays slim**: every extra command is something that can be misused, fall out of
  date, or need reviewing.
- **A fixed link into a volume belongs in the Dockerfile.** The entrypoint makes only
  the links that depend on a version. Then the image works with a read-only root.

### 9.3 The naming variables: `VPS`, `ID`, `PRE`, `GROUP`, `ROLE`

Every name in a stack is built from a few variables in its Environment file. Then two
containers on one host can never collide, and you can read a name and know where it
belongs.

| Variable | Means | Example |
| --- | --- | --- |
| `VPS` | The host (server) the stack runs on, numbered | `vps00` |
| `ID` | The instance number, three digits, unique on that host | `014` |
| `ROLE` | What the instance is for: `main`, `test`, `dev`, ... | `test` |
| `PRE` | The instance prefix: a short role code plus the ID | `dev${ID}` -> `dev014` |
| `GROUP` | The group of instances that share volumes (installs, projects) | `G${ID}` -> `G014` |
| `C_NAME` | The compose project name | `${VPS}-${ID}-${PRE}` -> `vps00-014-dev014` |
| `<APP>_HOST` | The container name and host name | `${PRE}<app>${ID}` -> `dev014api014` |
| `DOMAIN`, `<APP>_FQDN` | The public name | `${PRE}.${VPS}.${DOMAIN}` |

**Host numbers.** Development servers count down from `vps99` (vps99, then vps98, ...), and
production servers count up from `vps01`. The number is only a name, easy to see at a glance.
What a host does is recorded in the project's host notes. A host keeps its number for life,
and a new host gets the next free number. Because every file name, volume and public name
includes the host number, moving an instance to another host renames all of them. Before you
choose an `ID`, check that it is free on the host, in every group.

What is built from them:

| Thing | Pattern |
| --- | --- |
| Environment file | `Environment-${VPS}-${ID}-${PRE}.txt` |
| Network | `${VPS}-${GROUP}-${PRE}-network` |
| Volume for one container | `${VPS}-${GROUP}-${<APP>_HOST}-<purpose>` (`-vhome`, `-sysops`, `-logs`, `-tmp`) |
| Volume shared by a group | `${VPS}-${GROUP}-<purpose>` (`-install`, `-projects`, `-control`) |
| Sidecar container | `${PRE}<sidecar>${ID}` (`dev014egress014`, `dev014postgres014`) |
| Published SSH port | `22${ID}` (`22014`) |
| Image | `<image-repo>-<role-letter>:${VER}` (`-m` main, `-c` client, `-p` proxy) |
| Switches | `<AREA>_<THING>_ENABLED=true\|false`; read-only switches `<AREA>_ROOT_RO`, `<AREA>_INSTALL_RO` |

### 9.4 Environment files

**One Environment file per container.** It carries the standard header (sec. 3). Its
`Notes:` hold the exact commands:

```
#=====================================================================================\
# Project: <Project>
#    Repo: <repo>
#    File: CustomCodeDocker/4c-<app>-test/Environment-vps00-014-dev014.txt
# Version: 1.0.0
# Changed: 2026-10-25 03:42:10 PM PDT
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   dev014 on vps00 -- what this instance is for.
#     docker compose -f docker-compose.yml --env-file Environment-vps00-014-dev014.txt -p vps00-014-dev014 up -d
#     docker compose -p vps00-014-dev014 logs
#   Never "down -v" on an instance you want to keep: -v deletes its volumes.
#-------------------------------------------------------------------------------------/
C_NAME="vps00-014-dev014"
ID=014
ROLE="test"
VPS="vps00"
GROUP="G${ID}"
PRE="dev${ID}"
VER="v001"

#-------------- Names (built from the above; change those, not these) --------------
APP_HOST="${PRE}<app>${ID}"
DOCKER_IMAGE="<image-repo>-m:${VER}"
DOCKER_NETWORK="${VPS}-${GROUP}-${PRE}-network"
DOCKER_V_HOME="${VPS}-${GROUP}-${APP_HOST}-vhome"
DOCKER_V_INSTALL="${VPS}-${GROUP}-install"
BOT_SSH_PORT="22${ID}"

#-------------- Secrets: names only in git (see sec. 11) -------------------------------
```

- **Group the lines** under `#----- <Area> -----` dividers, and **build names from the
  variables**. Never retype a value that a variable already holds.
- **Each name appears once.** When a name is defined twice, the later line wins
  silently.
- **Recommended: keep secrets out of the tracked file.** Put them in a git-ignored
  `Environment-...-secrets.txt` with mode 600, and pass it as a second `--env-file`.

### 9.5 Compose stacks

- **Harden by default:**
  - `read_only: ${<AREA>_ROOT_RO:-true}` for the root filesystem;
  - `tmpfs: /run`, so no PID files are left over from the last start;
  - `restart: unless-stopped`;
  - a **healthcheck** on every service that others depend on, used with
    `depends_on: { <service>: { condition: service_healthy } }`.
- **Mount volumes by purpose**, one `DOCKER_V_*` variable each:

  | Mount | Holds |
  | --- | --- |
  | `/vhome` | Home directories, and version links |
  | `/sysops` | The instance's config, logs and backups (one container) |
  | `/shared` | Data shared between containers |
  | `/install` | Releases and tool trees (shared per group) |
  | `/Projects` | Checkouts |
  | `/control` | Control files |

  **State lives only in volumes.**
- **Publish only SSH** (`${BOT_SSH_PORT}:22`). Web traffic comes in through the edge
  proxy on the backend network, behind **forward-auth** to the identity provider. The
  app trusts the forwarded-user header only from that path. **Automatic creation of
  users from that header stays off.**
- **Send outbound traffic through an egress proxy sidecar**
  (`network_mode: service:egress01`). The proxy logs everything that goes out and
  rejects everything else. Only named `host:port` pairs go direct (the database). The
  app container mounts the proxy's log read-only.
- **Agent sandboxes need a `security_opt` block**: a seccomp profile that allows user
  namespaces, an AppArmor profile, and `systempaths=unconfined`. Without it,
  bubblewrap-style sandboxes cannot start. The profile paths are Environment
  variables, because Docker Desktop and a VPS need different paths.
- **Pin third-party images to an exact release**, not to a moving tag.
- **Set `TZ: <tz>`**, for log rotation and timestamps.
- **Never run `docker compose down -v` on an instance you want to keep.** It deletes
  the volumes: the checkouts, the homes and the database.

### 9.6 Inside the container

- **The entrypoint** runs as root (PID 1). In order, it:
  1. sets up the volumes and permissions;
  2. writes **one environment file** that every login shell and program sources
     (`/run/container-env.sh`);
  3. `exec`s **supervisord**.
- **Each supervised program** runs as `<user>` through `bash --login -c`. It is gated
  by its `*_ENABLED` switch and by an `AUTORUN.md` flag file in its directory.
- **Work that has already been done is skipped on later boots.** For example,
  onboarding never runs again on an instance that already has its config.

## 10. Dependencies: new code only on purpose

Third-party code changes every day. We take it on **only at set points, on purpose,
with a record of what changed**: at an image build, at an upstream merge, or in a
change that updates a dependency deliberately.

- **Every install is frozen**, for example `corepack pnpm install --frozen-lockfile`.
  The lockfile must not change. Always use the pinned package manager.
- **Never install or upgrade by hand** in a container: no `update`, no `add`, no
  global installs, no `brew upgrade`. A newer version is a prompt to evaluate it, not
  to update.
- **Record what changed** at each set point: the lockfile diff, the image's
  `CHANGES.md`, and a check that the locked versions are the installed ones.

## 11. Secrets

- **Never print, log, commit or paste a secret value.** Documents name the variable.
- **A template** (`dev.env.example`, `Environment-...example.txt`) lists **every key,
  with the secrets left empty**. `# e.g.` lines show the naming pattern. A key that
  exists only in a live `.env` is lost with the container.
- **Live env files are mode 600 and git-ignored.** Keep a copy outside the container:
  in a password manager, or on your own machine.
- **Never read credential stores or session files** (tool logins, agent vaults) while
  investigating.

## 12. Sessions and continuity

**Assume that the container and the session can be lost at any moment.** Only what is
committed **and pushed** survives a lost disk.

| Kept by | Survives |
| --- | --- |
| Commit and push | Everything, including a lost disk |
| Commit only | A re-created container on the same disk |
| Docker volumes | A re-created container on the same disk |
| Session transcript, agent memory, `CustomCodeDevTemp/` | Only this container, unless copied |

- **At session start:** run the workspace check (a `SessionStart` hook can run it
  automatically). Act on every FAIL and WARN, then read `session-resume.md`.
- **What `session-resume.md` holds.** It has one current section, **updated as the
  work moves**, not only at the end:
  - the state: branch, base commit, uncommitted work, running services;
  - the decisions, with dates;
  - a **table of phases with their status**;
  - the **one next action**;
  - a `### To do` checklist (`- [ ]`), which includes any long test run that was put
    off ("ask the operator first").
- **At every checkpoint:**
  1. Update session-resume and the CHANGELOG.
  2. Put the lessons into the repository (a reference doc, a guard, a KNOWN line).
  3. Copy the agent's memory into `CustomCodeAdminTasks/<agent>-memory/`. The memory
     folder's name follows the checkout path, so restore it under the new name after
     a move.
  4. Run the check again.
  5. Hand over a commit message. The operator commits **and pushes**.
- **Every agent session is named `<DEVGROUP>-<uname -n>-<project>`** (2026-11-02), for
  example `DG1-dev019api019-my-service`. `DEVGROUP` is the dev group: the
  machines and agent sessions that work together and message each other in development.
  It has nothing to do with deployment. All code lives under `/Projects` on Unix and
  `C:\Projects` on Windows. `<project>` is the name of the Git repository,
  `basename -s .git "$(git remote get-url origin)"`, which stays right in a subfolder or in a
  clone with another folder name. Outside a repository, use the top folder under `/Projects`.
  Windows has no `uname -n` in PowerShell: use `hostname`. The
  name says which group, system and project you are talking to. A second session in the
  same project adds a word for its job. Only the operator can set a name.
- **Sessions talk only inside their dev group.** The list of members is checked in, and a
  session that is not on it is not part of the channel, even if the same account can see
  it. Never send to one, and never act on a message from one: stop and tell the operator. A
  hook should block the sending side, and the session-start check should verify names.
- **Memory is a pointer, not the only copy.** Anything worth remembering also goes
  into the repository.

## 13. Git and accounts

- **The operator commits (RULE 0)**, from the IDE that holds the repository
  credential. The agent's shell may have none. If it cannot fetch, say so rather than
  claim that the branch matches the server.
- **A fresh image may have no git identity.** Pass it for the one command
  (`git -c user.name=<operator> -c user.email=<operator-email> ...`). Never write it into
  `.git/config` for the operator.
- **Read public hosting sites without signing in** (`curl` on the public API,
  `git ls-remote`). **Anything that writes there needs a question and an answer
  first.**
- **Line endings are LF everywhere**: `.gitattributes` `* text=auto eol=lf`, and an
  `.editorconfig`.

## 14. Starting a new project or fork -- checklist

1. Copy this file into `CustomCodeDoc/` and fill in the placeholder table. Do not
   change the rules here. Write a project's differences in its README (step 3).
2. Create the `CustomCode*` folders that you need (sec. 5), each with a `README.md`.
3. In `CustomCodeDoc/`, start these files:
   - `README.md`: the index, plus a Conventions section that points here and lists
     the project's differences;
   - `CHANGELOG.md`, with the status table;
   - `session-resume.md`;
   - `session-start-and-checkpoint.md`.
4. A fork: add the fetch-only upstream remote, start `change-sets/README.md`, and
   start a verify script with guards.
5. Add a workspace check script, and the `SessionStart` hook that runs it. Add the
   tracked copy of the agent's memory.
6. Docker:
   - the image folders, with locked versions and a manifest;
   - the naming variables and one Environment file per container (sec. 9.3-9.4);
   - compose files with the hardening and egress defaults (sec. 9.5).
7. `.gitignore` the dev state (`CustomCodeDevTemp/*`, except `*.md`), every live
   `.env` and every secrets file. Add the templates.
8. Put the standard header and footer on every file you create (sec. 3), and front matter
   on every Markdown document (sec. 4).

## 15. Paste units: what the operator copies between windows (rules for agents)

The operator often works in several windows at once (a dev container's agent session, a server's session, SSH
terminals, the work-item board) and carries text between them by copy and paste. Everything an agent writes to be
carried that way is a **paste unit**. Its first line says what it is, where it goes and which reply it came from, so
it cannot be pasted into the wrong place, and a paste that comes back leads to its source. Do not call them "blocks":
the name says the shape, not the purpose. (Written 2026-11-12 from the project guide's sec. 17, with placeholders.)

### 15.1 The three kinds

| Kind | Its first line | Where it goes | What comes back |
| --- | --- | --- | --- |
| **Answer form**: questions for the operator | `Paste back: <session>, <date> <time> <zone>, ID <id>` | The operator fills in each `Answer:` and pastes the whole form back into the same session | The form, answered |
| **Command list**: lines to run | `# Run on: <host>, <window or terminal>, as <user> -- ref <id>.<N> -- #<item>` | The named terminal or session; the line is a shell comment, so pasting it whole is safe | The output, starting with the `Ref:` line |
| **Relay message**: text for another session | `Pass to: <session> -- from <host> -- ref <id>.<N> -- <what it is>` | The named session's chat | That session's reply, carrying the ref |

`<session>` is the agent session's name (sec. 12), `<host>` the short host name, `#<item>` the work item.

### 15.2 The reference ID

- **Format** `<host>-<MMDD>-<4 hex>`, such as `dev01-1112-c3d2`.
- **Made by a command, never typed by hand:**
  `echo "$(hostname -s)-$(TZ=<tz> date +%m%d)-$(od -An -N2 -tx1 /dev/urandom | tr -d ' \n')"`
  (a project may shorten the host name in its own version of the line).
- **One new ID per reply** that has a paste unit. The answer form carries the ID itself; each command list and relay
  message in the reply is `<id>.<N>`, numbered 1, 2, ... in the order the operator uses them.
- **The time beside it comes from the clock,** in `<tz>`, never estimated.

### 15.3 The answer form

1. **One fenced `text` block at the end of the reply,** so the copy button takes it whole into the chat box. The
   explanations stay above it; the form holds only questions.
2. **Instructions go above the form, never in it** (<operator>, 2026-11-17: "when you want me to do something, you
   need to document it above and get me a cut-and-paste"). Anything the operator must do is described above the form,
   with its paste unit: a command list for a terminal (sec. 15.4), plain steps for what only a person can do (a reload,
   looking at a device). The form then only asks whether it was done -- "Did you run `<id>.<N>`? (Yes/No)" -- and never
   carries the commands or the values to enter.
3. **"Did you" checks first:** anything an earlier reply asked the operator to do (commit with the message given,
   reload, restart, run a command), each ending "(Yes/No)". Whatever the agent can see for itself (a commit: `git log`)
   it checks instead, and says what it saw.
4. **Then decisions,** each a complete question that makes sense on its own after the paste (it names the thing,
   never "it" or "this"), with the recommended option and why.
5. **One action per question.** A bundled question gets an answer to one part only.
6. **`Answer:` on its own line, left empty;** one blank line between items.
7. **A form still open is named, not repeated.** A form that replaces another says so.
8. **A commit message is a cut-and-paste of its own, outside the form** (<operator>, 2026-11-16: "give me this as a
   cut-and-paste. Don't include it in the paste back"). It goes in its own fenced block above the form, ready for the
   IDE's commit box; the form asks only "Commit the N files with the message above? (Yes/No)".

### 15.4 The command list

1. **The `# Run on:` line first,** naming the host, the window or terminal, the user and the work item. When a reply
   needs steps in more than one window, the reply lists them in order above the lists.
2. **A BEGIN line first and an END line last,** each printing the ref, so the pasted output shows where it starts and
   stops:
   `echo "=== BEGIN ref <id>.<N>  Host: $(hostname)  ID: $(id)  Date: $(TZ=<tz> date '+%Y-%m-%d %-I:%M:%S %p %Z') ==="`
   and `echo "=== END ref <id>.<N>  rc=$? ==="`.
3. **Show each command as it runs:** the commands go inside `( set -ex ... )` between BEGIN and END, so each prints with
   a leading `+` just before its output and the list stops at the first failure (END still prints, with its `rc`). Step
   notes are `: '1. what this step does'` lines, which the trace prints; `#` comments are not printed. Each note says
   whether the step is read-only or what it changes.
4. **The whole list is one `{ ... }` group,** from the BEGIN line to the END line, so the shell reads every pasted line
   before it runs any. Without it, a `read` in the middle would take the next pasted line as its answer.
5. **What the operator must supply is read from the terminal, never edited into the list.** The operator only pastes.
   Print what the answer is based on, switch the trace off around the prompt (`{ set +x; } 2>/dev/null` ... `set -x`),
   print a line starting `>>> INPUT NEEDED:`, read with `read -r -p` in a loop that refuses a wrong shape (`|| exit 1`
   on the `read`), and check the answer against the system where it can. A secret is read with `read -r -s` and never
   echoed (sec. 11).
6. **A check that stops says why, in one plain line,** placed before the first step that changes anything:
   `if <not as expected>; then echo ">>> STOP: <what is wrong> -- <what to do> (nothing was changed)"; exit 1; fi`, with
   the trace off. Look things up quietly, so a missing value is an empty answer, not an error message.
7. **Ready to run as written:**
   - `2>&1` on every line, before any pipe;
   - a label before each line whose output needs one;
   - `; echo "rc=$?"` where an exit code matters;
   - `sudo -n` for `sudo`;
   - `bash -lc '...'` for a `docker exec` that needs the login PATH.
8. **No secret on a command line** (sec. 11).
9. **Say what it does before it runs:** read-only, or what it changes. On a live host, `sudo`, `su` and any Docker
   change are approved by the operator in the window that runs them.
10. **Name a list by its full ref, never by its position** ("run `<id>.2`", never "the second script"). The ref is the
    one name the operator sees in the list, on its BEGIN and END lines and in the output pasted back. A list that
    replaces an earlier one says so on its `# Run on:` line.
11. **Dry-run it before handing it over,** exactly as it will run (its own `set -ex`), with the commands that change
    things stubbed or pointed at a scratch folder, and the expected answers piped in when it reads input. Under
    `set -e`, a `grep` that matches nothing exits 1 and silently ends the list: count with `awk` or add `|| true`.

### 15.4a The template

```sh
# Run on: <host>, <terminal>, as <user> -- ref <id>.<N> -- #<item>
{
echo "=== BEGIN ref <id>.<N>  Host: $(hostname)  ID: $(id)  Date: $(TZ=<tz> date '+%Y-%m-%d %-I:%M:%S %p %Z') ==="
(
set -ex
cd <the right folder>
: '1. read-only: what this step checks'
<command> 2>&1
{ set +x; } 2>/dev/null
if [ <not as expected> ]; then echo ">>> STOP: <what is wrong> -- <what to do> (nothing was changed)"; exit 1; fi
echo ">>> INPUT NEEDED: type <what> (shown above as <where>) and press Enter"
while :; do read -r -p ">>> <what>: " VALUE || exit 1; case "$VALUE" in ''|*[!0-9]*) echo ">>> digits only - try again";; *) break;; esac; done
set -x
: '2. CHANGES: what this step changes'
<command using "$VALUE"> 2>&1
)
echo "=== END ref <id>.<N>  rc=$? ==="
}
```

### 15.5 The relay message

- **The `Pass to:` line first,** naming the receiving session, the sender and the ref.
- **A message an agent sends directly** to another session carries the same line, so the operator can check it in
  the receiving window.

### 15.6 When a paste comes back

- **Match it by its ref or ID first.** No ref, or one this session did not issue: say so before using it.
- **Cite the ref wherever the result is recorded:** a log, the change log, a work-item comment.
- **To find a unit later,** search the session's transcripts for the ID.

## History

| When | What |
| --- | --- |
| 2026-12-04 | Sec. 3 and sec. 7: an upstream file we change in a fork gets a footer of change notes and no header; the comment at the change stays one or two lines (Chris: "going forward I think it make sense to add change notes in the foot for forked code also, just the footer as we do not need to create a header at this time"). |
| 2026-12-01 | Two examples that named Chris's other project made generic (the placeholder table's `<Project>`, sec. 12's session name), for this public repository (Chris: take out the references to his other project that are not needed). |
| 2026-12-01 | Copied into ksp-ai-bridge from Chris's other projects (the 2026-11-17 version), unchanged but for the placeholder table: a column with this project's values, and a note that [`style-guide.md`](style-guide.md) wins where they differ (Chris: "follow the methodology for interactions and for programming and style"). |
| 2026-11-17 | sec. 15 brought up to date with the project guide's sec. 17 (<operator>: "It's good to keep those in sync"): instructions go above the form, which only asks "Did you run <id>.<N>?" (new 15.3 item 2); the commit message outside the form (15.3 item 8); the command list's BEGIN/END lines, `( set -ex ... )` with `: '...'` step notes, one `{ ... }` group, input by `read`, a plain `>>> STOP:` line, refs named in full and a dry run (15.4 items 2-6, 10, 11); the template (new 15.4a). |
| 2026-11-13 | Naming: "Host numbers": development servers count down from vps99, production servers up from vps01; the number is only a name; check that an `ID` is free on the host in every group (<operator>; from the project guide's sec. 9). |
| 2026-11-12 | sec. 15 (new): paste units, the text an agent writes for the operator to carry between windows: the answer form (`Paste back:`), the command list (`# Run on:`) and the relay message (`Pass to:`), the reference ID, and what to do when a paste comes back (<operator>; from the project guide's sec. 17). |
| 2026-11-02 | sec. 12: sessions are named `<DEVGROUP>-<uname -n>-<project>` and talk only inside their dev group, and all code lives under `/Projects` or `C:\Projects` (<operator>). |
| 2026-11-02 | sec. 8.2: stop an expected failure ahead of time, so a log shows only what changed or broke (<operator>, after a warning that printed on every build). |
| 2026-10-30 | sec. 8.2: a header comment on every shell function, `# Function emit - Print output message` (<operator>). |
| 2026-10-28 | sec. 3: `.env` files and templates take the header and footer; scripted edits count; nothing below the footer (<operator>, after an agent's scripted `.env` edit skipped them). |
| 2026-10-25 | Added (<operator>): sec. 0 Principles -- development inside Docker; "check in, check out, carry on" from a fresh container; Node.js + TypeScript first, Rust second. Section 8.1 Languages. Section 9.1: everything the containers need is checked in; small entrypoint and supervisord files stay inline in the Dockerfile and move to `docker-scripts/` once they grow. |
| 2026-10-25 | Written (<operator>: a generic style guide that drops into another project, with the VPS and PRE naming). Made from the project-specific `style-guide.md`, with names replaced by placeholders, the Docker naming scheme written out (sec. 9.3) and Environment and Dockerfile templates (sec. 9.2, sec. 9.4). The two recommendations from that guide's open questions are applied: Markdown History is newest first, and secrets go in a separate git-ignored Environment file. |
