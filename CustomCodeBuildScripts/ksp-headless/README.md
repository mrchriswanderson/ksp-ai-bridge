---
name: ksp-headless
description: "How to run step M0 of the master-KSP proposal: KSP 1.12.5's Linux build without graphics in Docker on an x86_64 Linux machine; unpacking GOG's installers, the image, the run, what to read in the logs, the pass and what the first try (Docker on the Mac) found"
metadata:
  status: current -- for the next try, on the Linux machine
  owner: Chris
  written: 2026-12-05
---

# ksp-headless: does KSP run without graphics? (M0)

**What this is.** The steps for M0 of [lmp-master-ksp](../../CustomCodeDoc/reference/lmp-master-ksp.md) sec. 5,
written so a session on the x86_64 Linux machine can run them. **The game is never committed**: it is Squad's, and
the repository is public. It lives in a folder of its own outside the repository and is mounted into the container.

## 1. The game files

GOG's Linux installers (KSP 1.12.5 build 03190, the same as the players' games, and both expansions) are
self-extracting archives with a zip inside; `unzip` takes the game out without running the installer:

```bash
mkdir -p ~/ksp-headless/staging && cd ~/ksp-headless
for f in kerbal_space_program_1_12_5_03190_61624.sh \
         kerbal_space_program_making_history_dlc_1_12_5_03190_61624.sh \
         kerbal_space_program_breaking_ground_dlc_1_12_5_03190_61624.sh; do
  unzip -q -o "/path/to/installers/$f" 'data/noarch/game/*' -d staging   # "extra bytes" warnings are expected
done
mv staging/data/noarch/game KSP && rm -rf staging    # about 5.6 GB; KSP/KSP.x86_64 is the game
```

On a machine without Docker, the same folder runs directly: `./KSP/KSP.x86_64 -batchmode -nographics -logFile ...`.

## 2. The image and the run

```bash
docker build -t ksp-headless-test:m0 CustomCodeBuildScripts/ksp-headless
# every library the game needs is in the image (should print "all found" twice):
docker run --rm -v ~/ksp-headless/KSP:/ksp:ro ksp-headless-test:m0 \
  sh -c 'for f in /ksp/KSP.x86_64 /ksp/UnityPlayer.so; do ldd $f | grep "not found" || echo "all found"; done'
# the try: no window, no graphics device, no network, limited, stops itself after 20 minutes
docker run -d --name ksp-m0 --cpus 2 --memory 6g --network none -v ~/ksp-headless/KSP:/ksp \
  ksp-headless-test:m0 timeout 1200 /ksp/KSP.x86_64 -batchmode -nographics -logFile /ksp/Player-m0.log
```

**If it fails in KSP's code for want of a screen**, try the virtual display instead of `-nographics`:
`xvfb-run -a -s "-screen 0 1024x768x24" /ksp/KSP.x86_64 -batchmode -logFile /ksp/Player-m0.log`.

## 3. What to read

- `KSP/Player-m0.log` (Unity's log): `Forcing GfxDevice: Null` and `Renderer: Null Device` say Unity went headless;
  `Begin MonoManager ReloadAssembly` then `Completed reload` say KSP's code loaded. A `Caught fatal signal` with a
  stack is a crash: its first lines say whose.
- `KSP/KSP.log` (the game's own log, written once KSP's code runs): the loading of parts, then the scene changes.
  The first pass: the main menu reached.
- `docker stats ksp-m0`: CPU and memory, for the master's cost.

**M0 passes** when it reaches the main menu, loads a new sandbox save, has a craft in flight, and the bridge (the
mod copied into `KSP/GameData`, as on the Mac) answers `ksp_status`. Each step is a separate try; record each in
lmp-master-ksp sec. 5.

## 4. What the first try found (Docker on the Mac, 2026-12-05)

Every library was found; Unity started headless (`Forcing GfxDevice: Null`), sound went to FMOD's "nosound" output,
and KSP's assemblies loaded in 1.3 s. Then Mono aborted (`Assertion: should not be reached at tramp-amd64.c:596`,
signal 6, exit 134) at the first managed call: the Mac's Docker runs x86_64 under Rosetta for Linux, and Mono's
x86_64 code does not survive it. KSP's own code never ran. On a native x86_64 machine that cause is gone.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written for the Linux machine after the first try in Docker on the Mac (Chris: "We should be able to have you start working over there"). |
