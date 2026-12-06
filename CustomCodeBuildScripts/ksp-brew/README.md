---
name: ksp-brew
description: The KSP-only Homebrew on the Linux development machine (/opt/ksp/brew, usable only by the ksp user) -- the files in this folder that install and configure it, the layout, the everyday brew commands and how to remove it. The full reasons and the toolchains are in CustomCodeDoc/reference/linux-dev-machine.md.
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# ksp-brew: our own Homebrew in /opt/ksp/brew

**What this is.** The files that install and configure a Homebrew that only the `ksp` user can use. Every tool and
library we install goes under `/opt/ksp/brew`, so nothing else on the machine changes. It is separate from the
machine's shared `/home/linuxbrew`, which belongs to another user.

**What this is not.** Why we have it, the shell files and the toolchains both repositories need are
[`linux-dev-machine.md`](../../CustomCodeDoc/reference/linux-dev-machine.md).

| | |
| --- | --- |
| [`setup.sh`](setup.sh) | Installs or repairs it; as `ksp`, no sudo, safe to re-run |
| [`ksp-brew.env`](ksp-brew.env) | Shell settings, copied to `/opt/ksp/brew/etc/` and sourced from `~/.bashrc` |
| [`Brewfile`](Brewfile) | What we install, copied to `/opt/ksp/brew/etc/Brewfile`; keep the two the same |

> **Never run `brew` with sudo or as root.**

## 1. Layout

| Path | What it is |
| --- | --- |
| `/opt/ksp/brew` | The prefix, mode 700 (only `ksp` can enter it) |
| `/opt/ksp/brew/Homebrew` | Homebrew's own git checkout |
| `/opt/ksp/brew/bin`, `Cellar`, `opt`, `lib`, ... | Installed packages |
| `/opt/ksp/brew/var/{cache,log,tmp}` | Downloads, build logs, build temp |
| `/opt/ksp/brew/etc/ksp-brew.env` | Shell settings |
| `/opt/ksp/brew/etc/Brewfile` | The list of packages we want |

## 2. Setup

```bash
CustomCodeBuildScripts/ksp-brew/setup.sh        # as ksp; safe to re-run, no sudo
```

## 3. Using it

```bash
brew install <formula>          # then add it to the Brewfile, here and in /opt/ksp/brew/etc/
brew bundle                     # install everything in the Brewfile
brew bundle check --verbose
brew update && brew upgrade     # only when you choose; auto-update is off
brew pin <formula>              # hold a version
ksp_brew_dev                    # this shell only: compilers and pkg-config also look in brew's include/ and lib/
```

Scripts that don't run through an interactive shell (cron, systemd, MCP launchers) start with
`. /opt/ksp/brew/etc/ksp-brew.env`.

## 4. Removing it

Delete `/opt/ksp/brew` and the `# >>> ksp-brew >>>` block in `~/.bashrc`.

## History

| When | What |
| --- | --- |
| 2026-12-05 | Written, with the folder moved from `tools/brew/` (upstream's folder) to `CustomCodeBuildScripts/ksp-brew/` before the first commit (Chris: "get our own installation of Brew for KSP ... does not pollute the rest of the environment"). |
