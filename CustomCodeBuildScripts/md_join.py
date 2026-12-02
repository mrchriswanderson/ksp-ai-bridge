#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/md_join.py
# Version: 1.0.0
# Changed: 2026-12-01 10:05:00 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Joins the lines of Markdown files so that each paragraph and list item is one line. GitHub
#   reads a line break inside a paragraph as a space; Obsidian shows it as a break, so upstream's
#   text, broken at about 110 characters, reads ragged there. Once joined, a file reads the same
#   in Obsidian, VS Code and GitHub.
#   Code blocks, tables, headings, rules, HTML, quotations and images on a line of their own are
#   left as they are, as is a block indented 4 or more after a blank line. Each file's words are
#   checked to be the same before and after: if not, nothing is written.
#   Used by wiki_sync.py for wiki/, and by change set cs01 for README.md.
#
#   Usage:
#     python3 CustomCodeBuildScripts/md_join.py check FILE...   # read-only: are the lines joined already?
#     python3 CustomCodeBuildScripts/md_join.py fix FILE...     # join them, in place; commits nothing
#     python3 CustomCodeBuildScripts/md_join.py --help | --version
#
#   Exit status: 0 = every file is joined (check) or has been (fix); 1 = a file is not yet
#   (check); 2 = an error (a bad option, a missing file, a join that would change words).
#   Python 3.8+, standard library.
#-------------------------------------------------------------------------------------/
"""Joins the lines of Markdown files so that each paragraph and list item is one line."""
import os
import re
import sys

VERSION = "1.0.0"

FENCE = re.compile(r"^\s*(`{3,}|~{3,})")
BULLET = re.compile(r"^\s*[*+-]\s+\S")
ORDERED = re.compile(r"^\s*(\d{1,9})[.)]\s+\S")
KEEP = [
    re.compile(r"^\s{0,3}#{1,6}(\s|$)"),            # a heading
    re.compile(r"^\s{0,3}([-*_])(\s*\1){2,}\s*$"),  # a rule
    re.compile(r"^\s*\|"),                          # a table row
    re.compile(r"^\s*<"),                           # HTML, a comment
    re.compile(r"^\s*>"),                           # a quotation
    re.compile(r"^\s*!\[[^\]]*\]\([^)]*\)\s*$"),    # an image on a line of its own
]


def join_lines(text):
    """Return the text with each paragraph and list item on one line; nothing else changes."""
    out = []
    current = None        # index in out of the line that a following text line joins
    fence = None          # the opening fence while inside a code block
    indented = False      # inside a block indented 4 or more after a blank line (code, or kept as it is)
    for raw in text.split("\n"):
        if fence:
            out.append(raw)
            closing = FENCE.match(raw)
            if closing and closing.group(1)[0] == fence[0] and len(closing.group(1)) >= len(fence) \
                    and raw.strip() == closing.group(1):
                fence = None
            continue
        opening = FENCE.match(raw)
        if opening:
            fence = opening.group(1)
            out.append(raw)
            current = None
            continue
        if raw.strip() == "":
            out.append(raw)
            current = None
            indented = False
            continue
        if indented or (current is None and raw.startswith("    ") and out and out[-1].strip() == ""):
            indented = True
            out.append(raw)
            continue
        if any(rule.match(raw) for rule in KEEP):
            out.append(raw)
            current = None
            continue
        ordered = ORDERED.match(raw)
        starts_item = BULLET.match(raw) or (ordered and (
            current is None or ordered.group(1) == "1" or BULLET.match(out[current]) or ORDERED.match(out[current])))
        hard_break = current is not None and (out[current].endswith("  ") or out[current].endswith("\\"))
        if starts_item or current is None or hard_break:
            out.append(raw if raw.endswith("  ") else raw.rstrip())
            current = len(out) - 1
        else:
            joined = out[current].rstrip() + " " + raw.strip()
            out[current] = joined + ("  " if raw.endswith("  ") else "")
    return "\n".join(out)


def fix_text(text, name):
    """Return the text joined, after checking that its words are unchanged; raise ValueError if not."""
    joined = join_lines(text)
    if joined.split() != text.split():
        raise ValueError("%s: joining its lines would change its words; nothing written (fix md_join.py)" % name)
    return joined


def print_help():
    """Print this file's Notes: the header is the help."""
    with open(os.path.abspath(__file__)) as f:
        lines = f.read().split("\n")
    for line in lines[lines.index("# Notes:") + 1:]:
        if line.startswith("#---"):
            break
        print(line[4:] if line.startswith("#   ") else line[2:])


def main(argv):
    """Check or fix each file named; return the exit status."""
    if argv[:1] in (["--help"], ["-h"]):
        print_help()
        return 0
    if argv[:1] == ["--version"]:
        print("md_join.py " + VERSION)
        return 0
    if len(argv) < 2 or argv[0] not in ("check", "fix") or any(a.startswith("-") for a in argv[1:]):
        print("Error: say check or fix, then one or more files (try --help)", file=sys.stderr)
        return 2
    mode, counts = argv[0], {"PASS": 0, "WARN": 0, "FAIL": 0, "INFO": 0}
    for name in argv[1:]:
        if not os.path.isfile(name):
            counts["FAIL"] += 1
            print("FAIL  %s: no such file" % name)
            continue
        with open(name, encoding="utf-8", newline="") as f:
            text = f.read()
        try:
            joined = fix_text(text, name)
        except ValueError as problem:
            counts["FAIL"] += 1
            print("FAIL  %s" % problem)
            continue
        before, after = text.count("\n"), joined.count("\n")
        if joined == text:
            counts["PASS"] += 1
            print("PASS  %s: each paragraph and list item is one line" % name)
        elif mode == "check":
            counts["WARN"] += 1
            print("WARN  %s: %d lines would become %d (md_join.py fix %s)" % (name, before, after, name))
        else:
            with open(name, "w", encoding="utf-8", newline="") as f:
                f.write(joined)
            counts["INFO"] += 1
            print("INFO  %s: joined, %d lines -> %d; nothing committed" % (name, before, after))
    print("Total: PASS %(PASS)d, WARN %(WARN)d, FAIL %(FAIL)d, INFO %(INFO)d" % counts)
    return 2 if counts["FAIL"] else (1 if counts["WARN"] else 0)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-01 - 1.0.0: First version: the line joining taken out of wiki_sync.py 1.0.0, unchanged,
#              so that README.md can be fixed the same way (Chris: "Please finish fixing the
#              README.md").
#-------------------------------------------------------------------------------------/
