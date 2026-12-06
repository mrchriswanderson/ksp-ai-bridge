---
name: linux-dev-machine
description: How the x86_64 Linux development machine is set up for the AI Bridge and the LunaMultiplayer fork -- our own Homebrew in /opt/ksp/brew (private to the ksp user, nothing outside it touched), the shell files that load it, gh and the git identity, and the toolchains both repositories need (.NET SDK 10 and 11, Rust through rustup, Python, zip and unzip) with the reasons. Open it to set up or repair the machine, or to add a tool.
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# The Linux development machine

**What this is.** How the x86_64 Linux machine is set up to build and run the AI Bridge and the LunaMultiplayer
(LMP) fork: one Homebrew of our own for every tool and library, kept inside `/opt/ksp/brew` and usable only by the
`ksp` user, and the toolchains the two repositories need. Chris, 2026-12-05: "get our own installation of Brew for
KSP so that all of the files that we need, Brew would be installed ... I prefer only this user to have access to the
files in the Brew directory ... does not pollute the rest of the environment. Even if we need to change any library
versions, we can do it using Brew and Linux as the standard for development servers."

**What this is not.** The headless master game on this machine (step M0) is
[`../../CustomCodeBuildScripts/ksp-headless/README.md`](../../CustomCodeBuildScripts/ksp-headless/README.md) and
[`lmp-master-ksp.md`](lmp-master-ksp.md). The git identity and the session checks are
[`../session-start-and-checkpoint.md`](../session-start-and-checkpoint.md). The LMP fork keeps the LMP side of this
page in its own `CustomCodeDoc/reference/linux-dev-machine.md`.

| | |
| --- | --- |
| **The Homebrew** | `/opt/ksp/brew` (prefix, mode 700), Homebrew's checkout in `/opt/ksp/brew/Homebrew` |
| **Set up or repair** | [`CustomCodeBuildScripts/ksp-brew/setup.sh`](../../CustomCodeBuildScripts/ksp-brew/setup.sh), as `ksp`, no sudo, safe to re-run |
| **Shell settings** | [`CustomCodeBuildScripts/ksp-brew/ksp-brew.env`](../../CustomCodeBuildScripts/ksp-brew/ksp-brew.env), copied to `/opt/ksp/brew/etc/ksp-brew.env` |
| **What we install** | [`CustomCodeBuildScripts/ksp-brew/Brewfile`](../../CustomCodeBuildScripts/ksp-brew/Brewfile), copied to `/opt/ksp/brew/etc/Brewfile`; `brew bundle` |
| **The short version** | [`CustomCodeBuildScripts/ksp-brew/README.md`](../../CustomCodeBuildScripts/ksp-brew/README.md) |
| **Related** | [`../style-guide-development.md`](../style-guide-development.md) sec. 8.1 (languages), [`lmp-master-ksp.md`](lmp-master-ksp.md) |

> **Never run `brew` with sudo or as root.** Homebrew refuses to run as root, and files owned by root inside
> `/opt/ksp/brew` would break the next install. Sudo is only for the system packages and the folder in sec. 2.

## 1. Why our own Homebrew

- **Nothing outside `/opt/ksp/brew` changes.** Packages, downloads, build logs and build temp files all stay inside
  it: none go to `~/.cache`, `/tmp` or the system's folders.
- **Only `ksp` can use it.** The folder is mode 700, so other users can't enter it, read it or write to it.
- **Separate from the machine's other Homebrew.** `/home/linuxbrew` already holds a shared Homebrew that belongs to
  another user. Our settings take it off the PATH, so `brew` always means ours.
- **Versions change only when we say so.** Auto-update is off; `brew pin` holds a version; versioned formulae
  (`dotnet@10`, `python@3.12`) keep an older major version beside the newest.
- **Prebuilt packages still work.** Homebrew's bottles pour at this prefix: the first test (`jq`) installed in 3
  seconds without compiling. Some larger formulae may still build from source.

## 2. Setting it up

The machine already has all of this (2026-12-05). These steps are for a new machine or a repair.

1. **System packages Homebrew needs** (sudo):

   ```bash
   sudo apt-get update
   sudo apt-get install -y build-essential procps curl file git
   ```

2. **The folder, owned by `ksp` and private to it** (sudo):

   ```bash
   sudo mkdir -p /opt/ksp/brew
   sudo chown ksp:ksp /opt/ksp/brew
   sudo chmod 700 /opt/ksp/brew
   ```

3. **Homebrew, the settings and the shell block** (as `ksp`):

   ```bash
   /opt/ksp/ksp-ai-bridge/CustomCodeBuildScripts/ksp-brew/setup.sh
   ```

   It clones Homebrew into `/opt/ksp/brew/Homebrew`, links `/opt/ksp/brew/bin/brew`, copies the settings and the
   Brewfile into `/opt/ksp/brew/etc/` (an existing Brewfile is kept), adds the `# >>> ksp-brew >>>` block to
   `~/.bashrc` once, and runs the first `brew update`.

4. **Check it:**

   ```bash
   . ~/.bashrc
   which brew        # /opt/ksp/brew/bin/brew (not /home/linuxbrew)
   brew --prefix     # /opt/ksp/brew
   brew doctor       # "Your system is ready to brew."
   ```

5. **Install what the Brewfile lists:** `brew bundle`.

**To remove it:** `rm -rf /opt/ksp/brew`, then delete the `# >>> ksp-brew >>>` block from `~/.bashrc`.

## 3. The shell files

| File | What it does here |
| --- | --- |
| `~/.profile` | Ubuntu's default: loads `~/.bashrc`. So SSH logins get the brew settings too |
| `~/.bash_profile` | **Must not exist.** If it did, bash would read it instead of `~/.profile`, and skip `~/.bashrc` |
| `~/.bashrc` | Ends with the `# >>> ksp-brew >>>` block, which sources `/opt/ksp/brew/etc/ksp-brew.env` |
| `/opt/ksp/brew/etc/ksp-brew.env` | Puts our `brew` on the PATH, sets the folders below and the switches off |

What `ksp-brew.env` sets:

| Setting | Value | Why |
| --- | --- | --- |
| `HOMEBREW_CACHE` | `/opt/ksp/brew/var/cache` | Downloads stay inside the prefix |
| `HOMEBREW_LOGS` | `/opt/ksp/brew/var/log` | Build logs stay inside the prefix |
| `HOMEBREW_TEMP` | `/opt/ksp/brew/var/tmp` | Build temp stays inside the prefix |
| `HOMEBREW_BUNDLE_FILE` | `/opt/ksp/brew/etc/Brewfile` | `brew bundle` works from any folder |
| `HOMEBREW_NO_AUTO_UPDATE`, `_NO_ANALYTICS`, `_NO_ENV_HINTS`, `_NO_INSTALL_CLEANUP` | `1` | Nothing changes or reports unless we ask |
| `DOTNET_CLI_HOME`, `NUGET_PACKAGES`, `NUGET_HTTP_CACHE_PATH`, `NUGET_PLUGINS_CACHE_PATH` | `/opt/ksp/brew/var/dotnet-home`, `/opt/ksp/brew/var/nuget/...` | .NET and NuGet write inside the prefix, not `~/.dotnet` or `~/.nuget` |
| `DOTNET_ROOT` | `/opt/ksp/brew/opt/dotnet/libexec` | SDK 11, the default |
| `DOTNET_CLI_TELEMETRY_OPTOUT`, `DOTNET_NOLOGO` | `1` | No telemetry, no banner |
| `RUSTUP_HOME`, `CARGO_HOME` | `/opt/ksp/brew/var/rustup`, `/opt/ksp/brew/var/cargo` | Toolchains inside the prefix, not `~/.rustup` or `~/.cargo`; rustup (keg-only) and cargo's `bin` on the PATH |
| `ksp_dotnet10` (a command) | | In the current shell only: `dotnet` means SDK 10 (sec. 5.1) |
| `ksp_brew_dev` (a command) | | In the current shell only: compilers and pkg-config also look in brew's `include/` and `lib/`. Off by default, so system builds don't pick up brew's libraries by accident |

**Scripts that don't start from an interactive shell** (cron, systemd, an MCP launcher) don't read `~/.bashrc`.
They begin with `. /opt/ksp/brew/etc/ksp-brew.env`.

## 4. GitHub and git

- **`gh`** comes from our Homebrew (`brew "gh"` in the Brewfile; 2.106.1 on 2026-12-05). Chris signs it in himself:

  ```bash
  gh auth login        # GitHub.com, HTTPS, authenticate Git: yes
  gh auth setup-git    # git over https uses gh's login
  gh auth status       # shows the account, never the token
  ```

  No session reads or prints what `gh` stores.
- **The git identity is set in each clone, not globally**, as
  [`../session-start-and-checkpoint.md`](../session-start-and-checkpoint.md) says: the author name, the noreply
  address and `credential.username`. With no global identity, a new clone can't commit under the wrong name.

## 5. The toolchains

From the two repositories' build scripts, project files and documents (2026-12-05):

| Tool | Needed for | Brew formula | Version |
| --- | --- | --- | --- |
| **.NET SDK 11** | The bridge's `build.sh` compiles with the SDK's own C# compiler (`tools/build/common.sh`), so any SDK works for it; `CustomCodeBuildScripts/ksp-probe` targets `net11.0` | `dotnet` | 11.0.100 |
| **.NET SDK 10** | LMP: its `global.json` asks for SDK 10.0.100, rolling forward only within 10.x, so SDK 11 does not satisfy it. Client, server and tests target `net10.0`, `netstandard2.0`, `net472` | `dotnet@10` (keg-only) | 10.0.404 |
| **Rust, through rustup** | LMP's `LmpRustRunner` (`lmp-runner`, the server's runner): Rust 1.74 or newer, edition 2021, with a `Cargo.lock`. rustup honours `rust-toolchain.toml`, as generic sec. 8.1 asks; plain `rust` can't pin | `rustup` | 1.29.3 |
| **unzip** | Taking the game out of GOG's installers (M0) | `unzip` | |
| **zip** | `package.sh`, the bridge's release zip | `zip` | |
| **shellcheck** | Checking our bash scripts | `shellcheck` | |

**Already on the machine, from the system:** Python 3.14 (the MCP server and our tools use only the standard library,
3.8 or newer), git, Docker (the `ksp` user is in the `docker` group), jq, gcc and make.

**Only when needed:**

- **Python 3.12 and PortAudio** (`python@3.12`, `portaudio`), for the voice add-on (`setup_voice.sh`: faster-whisper,
  kokoro-onnx, sounddevice). Those packages often lag behind the newest Python, and a headless master needs no voice.
- **Node.js**, only if cs28's web dashboard is written in Node. The project has no Node today
  ([`../style-guide.md`](../style-guide.md), the departures table).

**Not needed: Mono.** KSP brings Unity's own Mono runtime, and both repositories compile with the .NET SDK.

### 5.1 Two .NET SDKs

`dotnet` (11) is linked and the default. `dotnet@10` is keg-only: brew doesn't put it on the PATH. A shell that
builds LMP switches to it first:

```bash
ksp_dotnet10         # prints: dotnet is SDK 10.0.404 in this shell
```

If `brew link` ever points `/opt/ksp/brew/bin/dotnet` at `dotnet@10` (it did on the first install), put it back
with `brew unlink dotnet@10 && brew link --overwrite dotnet`.

**LMP's client needs the .NET Framework 4.7.2 reference assemblies.** `LmpClient.csproj` is an old-style `net472`
project, and Linux has no Developer Pack, so the build stops with `MSB3644`. Microsoft's reference-assembly package
does the same job without changing the repository: restore it once into our NuGet cache, then pass its folder as
`FrameworkPathOverride` (the LMP fork's `linux-dev-machine.md` sec. 3 has the commands).

### 5.2 Rust

```bash
rustup default stable              # once; the toolchain goes to /opt/ksp/brew/var/rustup
cargo build --release --locked     # in LmpRustRunner/
```

## 6. What is installed now

| When | State |
| --- | --- |
| 2026-12-05, 6:30 PM | Everything in sec. 5 installed: .NET SDK 11.0.100 (default) and 10.0.404, rustup 1.29.3 with Rust 1.100.1, zip, unzip, shellcheck, gh 2.106.1. **Verified by building:** the bridge (`./build.sh check`, both variants) and `ksp-probe` with SDK 11; LMP's whole solution with SDK 10 (0 errors, the client against the Linux game's libraries) and its tests (35 passed); `lmp-runner` from `lmp-cs12-craft-audit` (`cargo build --release --locked`, 12 tests passed) |
| 2026-12-05 | Homebrew 7.0.19 at `/opt/ksp/brew`, `brew doctor` clean; `gh` 2.106.1; `unzip` (for M0) |

## History

| When | What |
| --- | --- |
| 2026-12-05 | The toolchains installed and verified by building both repositories; .NET and Rust homes inside the prefix; `ksp_dotnet10`; LMP's client and the 4.7.2 reference assemblies (Chris: "You should be able to compile everything here, can you verify?"). |
| 2026-12-05 | Written: our own Homebrew in `/opt/ksp/brew`, the shell files, gh, and the toolchains both repositories need (Chris: "Can you document this in the /opt/ksp/ksp-ai-bridge/CustomCodeDoc and /opt/ksp/LunaMultiplayer/CustomCodeDoc"). |
