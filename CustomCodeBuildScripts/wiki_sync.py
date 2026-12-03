#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/wiki_sync.py
# Version: 1.1.0
# Changed: 2026-12-03 7:14:38 AM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Keeps wiki-orig/ as upstream's wiki (IshiakiZ/ksp-ai-bridge.wiki.git, branch master), with two
#   formatting fixes so that it reads the same in Obsidian, VS Code and GitHub's file view:
#     1. Each paragraph and list item is one line. Upstream breaks its lines at about 110
#        characters; GitHub joins them again, Obsidian shows every break.
#     2. A link to another page names its file: (Limits) becomes (Limits.md). The GitHub
#        wiki links pages by name; a file view needs the file name.
#   Nothing else changes. Code blocks, tables, headings and images are copied as they are, and
#   each page's words are checked to be the same before and after the fix: if not, the run stops
#   and writes nothing.
#
#   wiki-orig/ is for comparing and reviewing only (Chris, 2026-12-03: "The wiki-orig is just for
#   comparing and reviewing"). Never edit it by hand: "update" rewrites it. Our wiki is wiki/: upstream's
#   pages changed to match our build, and our own pages; this script never touches it. When "update"
#   changes wiki-orig/, its diff is what upstream changed: carry that into wiki/ by hand. A correction
#   for upstream is written against upstream's own page, wrapped as upstream wraps it
#   (CustomCodeDoc/style-guide.md sec. 7).
#
#   Usage:
#     python3 CustomCodeBuildScripts/wiki_sync.py check             # read-only: is wiki-orig/ upstream's latest, fixed?
#     python3 CustomCodeBuildScripts/wiki_sync.py update            # rewrite wiki-orig/ from upstream's latest; commits nothing
#     python3 CustomCodeBuildScripts/wiki_sync.py check --from DIR  # DIR, a copy of upstream's wiki, instead of a clone
#     python3 CustomCodeBuildScripts/wiki_sync.py check --brief     # only the WARN and FAIL lines
#     python3 CustomCodeBuildScripts/wiki_sync.py --help | --version
#
#   Exit status: 0 = wiki-orig/ matches (check) or has been written (update); 1 = wiki-orig/ differs
#   (check); 2 = an error (a bad option, GitHub not reachable, a fix that would change words).
#   Needs git, and read-only access to github.com (no sign-in). Python 3.8+, standard library.
#   The line joining is md_join.py's, beside this file.
#-------------------------------------------------------------------------------------/
"""Keeps wiki-orig/ as upstream's wiki, with each paragraph on one line and page links naming files."""
import os
import re
import shutil
import subprocess
import sys
import tempfile

VERSION = "1.1.0"
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WIKI_DIR = os.path.join(ROOT, "wiki-orig")  # upstream's, for comparing; our wiki is wiki/
WIKI_URL = "https://github.com/IshiakiZ/ksp-ai-bridge.wiki.git"
SKIP = {".git", ".DS_Store"}

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from md_join import FENCE, fix_text  # noqa: E402  (the line joining, shared with README.md's cs01)

PAGE_LINK = re.compile(r"\]\(([A-Za-z0-9_-]+)(#[^)\s]*)?\)")
CODE_SPAN = re.compile(r"(`[^`]*`)")


def link_files(text, pages):
    """Return the page with each link to another wiki page naming its .md file, outside code."""
    lines = []
    fence = None
    for line in text.split("\n"):
        mark = FENCE.match(line)
        if fence:
            if mark and mark.group(1)[0] == fence[0] and line.strip() == mark.group(1):
                fence = None
        elif mark:
            fence = mark.group(1)
        else:
            parts = CODE_SPAN.split(line)
            for i in range(0, len(parts), 2):
                parts[i] = PAGE_LINK.sub(
                    lambda m: "](%s.md%s)" % (m.group(1), m.group(2) or "") if m.group(1) in pages else m.group(0),
                    parts[i])
            line = "".join(parts)
        lines.append(line)
    return "\n".join(lines)


def fix_page(text, pages, name):
    """Return one page with both fixes, after checking that its words are unchanged."""
    try:
        joined = fix_text(text, name)
    except ValueError as problem:
        raise SystemExit("FAIL  %s" % problem)
    return link_files(joined, pages)


def read_tree(top, fix):
    """Return {path: bytes} for every file under top, with the pages fixed when fix is true."""
    files = {}
    if not os.path.isdir(top):
        return files
    pages = {n[:-3] for n in os.listdir(top) if n.endswith(".md")}
    for folder, subfolders, names in os.walk(top):
        subfolders[:] = sorted(d for d in subfolders if d not in SKIP)
        for name in sorted(names):
            if name in SKIP:
                continue
            path = os.path.join(folder, name)
            rel = os.path.relpath(path, top).replace(os.sep, "/")
            with open(path, "rb") as f:
                data = f.read()
            if fix and name.endswith(".md"):
                data = fix_page(data.decode("utf-8"), pages, rel).encode("utf-8")
            files[rel] = data
    return files


def clone(into):
    """Clone upstream's wiki into a folder; return a line saying which commit it is."""
    env = dict(os.environ, GIT_TERMINAL_PROMPT="0")
    done = subprocess.run(["git", "clone", "-q", "--depth", "1", WIKI_URL, into],
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, universal_newlines=True, env=env)
    if done.returncode != 0:
        lines = done.stderr.strip().splitlines() or ["(no message)"]
        raise SystemExit("FAIL  could not clone %s: %s" % (WIKI_URL, lines[-1]))
    return describe(into)


def describe(folder):
    """Return the commit a wiki folder is at, as '<sha> <date> <subject>', or a note if it has none."""
    done = subprocess.run(["git", "-C", folder, "log", "-1", "--format=%h %ad %s", "--date=short"],
                          stdout=subprocess.PIPE, stderr=subprocess.PIPE, universal_newlines=True)
    return done.stdout.strip() if done.returncode == 0 else "(a folder, not a git clone: commit unknown)"


def emit(level, text, brief, counts):
    """Print one result line, unless --brief hides it, and count it."""
    counts[level] = counts.get(level, 0) + 1
    if not (brief and level in ("PASS", "INFO")):
        print("%-5s %s" % (level, text))


def compare(want, have, brief, counts):
    """Report each file where wiki-orig/ differs from upstream's fixed wiki; return how many differ."""
    differ = 0
    for rel in sorted(set(want) | set(have)):
        if rel not in have:
            emit("WARN", "new upstream, not in wiki-orig/: " + rel, brief, counts)
        elif rel not in want:
            emit("WARN", "in wiki-orig/, not upstream: " + rel, brief, counts)
        elif want[rel] != have[rel]:
            emit("WARN", "differs from upstream's (fixed): wiki-orig/" + rel, brief, counts)
        else:
            continue
        differ += 1
    return differ


def write(want, have, counts):
    """Make wiki-orig/ hold exactly the files in want; leave everything uncommitted."""
    for rel, data in sorted(want.items()):
        if have.get(rel) != data:
            path = os.path.join(WIKI_DIR, rel)
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "wb") as f:
                f.write(data)
            emit("INFO", ("written: wiki-orig/" if rel in have else "added: wiki-orig/") + rel, False, counts)
    for rel in sorted(set(have) - set(want)):
        os.remove(os.path.join(WIKI_DIR, rel))
        emit("INFO", "removed (no longer upstream): wiki-orig/" + rel, False, counts)
    for folder, _, _ in sorted(os.walk(WIKI_DIR), reverse=True):
        if folder != WIKI_DIR and not [n for n in os.listdir(folder) if n not in SKIP]:
            shutil.rmtree(folder)


def print_help():
    """Print this file's Notes: the header is the help."""
    with open(os.path.abspath(__file__)) as f:
        lines = f.read().split("\n")
    start = lines.index("# Notes:") + 1
    for line in lines[start:]:
        if line.startswith("#---"):
            break
        print(line[4:] if line.startswith("#   ") else line[2:])


def main(argv):
    """Parse the options, then run check or update; return the exit status."""
    mode, source, brief = None, None, False
    args = list(argv)
    while args:
        arg = args.pop(0)
        if arg in ("--help", "-h"):
            print_help()
            return 0
        if arg == "--version":
            print("wiki_sync.py " + VERSION)
            return 0
        if arg == "--brief":
            brief = True
        elif arg == "--from" and args:
            source = args.pop(0)
        elif arg in ("check", "update") and mode is None:
            mode = arg
        else:
            print("Error: unexpected argument: %s (try --help)" % arg, file=sys.stderr)
            return 2
    if mode is None:
        print("Error: say check or update (try --help)", file=sys.stderr)
        return 2
    counts = {}
    temp = tempfile.mkdtemp(prefix="wiki_sync.")
    try:
        if source:
            if not os.path.isdir(source):
                print("Error: --from %s: not a folder" % source, file=sys.stderr)
                return 2
            upstream, where = source, describe(source)
        else:
            upstream = os.path.join(temp, "wiki")
            where = clone(upstream)
        emit("INFO", "upstream wiki: " + where, brief, counts)
        want = read_tree(upstream, fix=True)
        have = read_tree(WIKI_DIR, fix=False)
        if mode == "check":
            differ = compare(want, have, brief, counts)
            if differ == 0:
                emit("PASS", "wiki-orig/ is upstream's wiki, fixed (%d files)" % len(want), brief, counts)
            else:
                emit("WARN", "%d file(s) differ: run 'wiki_sync.py update', then carry upstream's changes in wiki-orig/ into wiki/" % differ,
                     brief, counts)
        else:
            write(want, have, counts)
            emit("PASS", "wiki-orig/ is upstream's wiki, fixed (%d files); nothing committed" % len(want), brief, counts)
            emit("INFO", "next: review the changes to wiki-orig/ in VS Code, carry them into wiki/ by hand; record the "
                 "commit above in CustomCodeDoc/upstream-tracking.md, 'Last checked'", brief, counts)
        print("Total: PASS %d, WARN %d, FAIL %d, INFO %d"
              % (counts.get("PASS", 0), counts.get("WARN", 0), counts.get("FAIL", 0), counts.get("INFO", 0)))
        return 1 if counts.get("WARN", 0) and mode == "check" else 0
    except SystemExit as stop:
        print(stop.code if isinstance(stop.code, str) else "FAIL  stopped")
        return 2
    finally:
        shutil.rmtree(temp, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-01 - 1.0.0: First version (Chris: "we need to fix the wiki, as there are returns
#              inside of the code that's causing it to be read differently ... make sure that
#              we keep the wiki up to date and check regularly for any changes").
# 2026-12-01 - 1.0.1: The line joining moved to md_join.py, unchanged, so README.md's change set
#              cs01 uses the same code (Chris: "Please finish fixing the README.md").
# 2026-12-03 - 1.1.0: Keeps wiki-orig/ (upstream's, for comparing) instead of wiki/, which is now our
#              wiki, edited to match our build (Chris: "create a folder wiki-orig that has the
#              original wikis ... The wiki-orig is just for comparing and reviewing. Let's start
#              making changes in the wiki folder itself").
#-------------------------------------------------------------------------------------/
