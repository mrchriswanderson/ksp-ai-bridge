#!/usr/bin/env python3
#=====================================================================================\
# Project: KSP AI Bridge (fork)
#    Repo: ksp-ai-bridge
#    File: CustomCodeBuildScripts/kspedia_export.py
# Version: 1.0.1
# Changed: 2026-12-02 07:20:47 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Exports the game's own KSPedia (KSP 1.12.5, GameData/Squad/KSPedia/*.ksp) as Markdown
#   pages with their pictures, for reading in Obsidian, VS Code or any Markdown viewer:
#   Home.md lists the KSPedia's categories and pages in the game's order; one page per
#   screen, in a folder per category and subcategory, its picture, then its text boxes in
#   reading order (top to bottom, then left to right), and links up, back and on.
#
#   The KSPedia is Squad's text and pictures: the export is for reading, and never goes into
#   a public repository. Chris's copy, ../ksp-ai-bridge-sessions/kspedia/, is kept in that
#   repository because it is private (his decision, 2026-12-02; not covered by its LICENSE);
#   were it ever made public, the folder would come out first.
#
#   How: each .ksp is a Unity asset bundle (UnityFS; blocks LZMA, their index LZ4). Each
#   screen's bundle holds its picture (a 1024x768 texture in the bundle's .resS) and the
#   screen's prefab, whose TextMeshPro text boxes are read with the bundle's own type trees;
#   Unity's built-in type and field names are read from the game's UnityPlayer.dylib.
#   kspedia.ksp holds the index (kspedia_kspedia.xml); its titles (#autoLOC_...) come from
#   GameData/Squad/Localization/dictionary.cfg. Python 3.8+, standard library only; the
#   game's folder is only read.
#
#   Usage:
#     python3 -I CustomCodeBuildScripts/kspedia_export.py OUT_DIR           # write the pages into OUT_DIR
#     python3 -I CustomCodeBuildScripts/kspedia_export.py OUT_DIR --ksp-dir DIR
#     python3 -I CustomCodeBuildScripts/kspedia_export.py --dump BUNDLE      # one bundle's objects (checking the reader)
#     python3 -I CustomCodeBuildScripts/kspedia_export.py --help | --version
#   The game's folder: --ksp-dir, else $KSP_DIR, else Steam's usual place. OUT_DIR is
#   rewritten: its Markdown pages and images/ are replaced, nothing else in it is touched.
#   Exit status: 0 = written; 1 = something not converted (listed); 2 = an error.
#-------------------------------------------------------------------------------------/
"""Exports the game's KSPedia as Markdown pages with their pictures."""
import argparse
import concurrent.futures
import lzma
import os
import re
import struct
import sys
import xml.etree.ElementTree as ET
import zlib

VERSION = "1.0.0"
STEAM = "~/Library/Application Support/Steam/steamapps/common/Kerbal Space Program"


# ------------------------------------------------------------------ the bundle (UnityFS)

def cstr(b, i):
    j = b.index(b"\0", i)
    return b[i:j].decode("utf-8", "replace"), j + 1


def lz4_block(src):
    """One LZ4 block, decompressed (the bundle's index)."""
    out = bytearray()
    i = 0
    n = len(src)
    while i < n:
        tok = src[i]
        i += 1
        lit = tok >> 4
        if lit == 15:
            while True:
                x = src[i]
                i += 1
                lit += x
                if x != 255:
                    break
        out += src[i:i + lit]
        i += lit
        if i >= n:
            break
        off = src[i] | (src[i + 1] << 8)
        i += 2
        ml = tok & 15
        if ml == 15:
            while True:
                x = src[i]
                i += 1
                ml += x
                if x != 255:
                    break
        ml += 4
        start = len(out) - off
        if off >= ml:
            out += out[start:start + ml]
        else:
            for k in range(ml):
                out.append(out[start + k])
    return bytes(out)


def read_bundle(path):
    """The files inside a UnityFS bundle, by name."""
    b = open(path, "rb").read()
    sig, i = cstr(b, 0)
    if sig != "UnityFS":
        raise ValueError(path + ": not a UnityFS bundle")
    ver = struct.unpack_from(">I", b, i)[0]
    i += 4
    _, i = cstr(b, i)
    _, i = cstr(b, i)
    _size, csz, usz, flags = struct.unpack_from(">qIII", b, i)
    i += 20
    if ver >= 7:
        i = (i + 15) & ~15
    if flags & 0x80:
        info, pos = b[len(b) - csz:], i
    else:
        info, pos = b[i:i + csz], i + csz
    if flags & 0x3F in (2, 3):
        info = lz4_block(info)
    elif flags & 0x3F == 1:
        info = lzma_block(info, usz)
    j = 16
    n = struct.unpack_from(">i", info, j)[0]
    j += 4
    data = bytearray()
    for _ in range(n):
        u, c, f = struct.unpack_from(">IIH", info, j)
        j += 10
        chunk = b[pos:pos + c]
        pos += c
        kind = f & 0x3F
        if kind == 0:
            data += chunk
        elif kind == 1:
            data += lzma_block(chunk, u)
        else:
            data += lz4_block(chunk)
    nn = struct.unpack_from(">i", info, j)[0]
    j += 4
    files = {}
    for _ in range(nn):
        off, sz, _fl = struct.unpack_from(">qqI", info, j)
        j += 20
        name, j = cstr(info, j)
        files[name] = bytes(data[off:off + sz])
    return files


def lzma_block(chunk, size):
    props = chunk[0]
    lc, lp, pb = props % 9, (props // 9) % 5, props // 45
    dict_size = struct.unpack_from("<I", chunk, 1)[0]
    d = lzma.LZMADecompressor(lzma.FORMAT_RAW, filters=[{"id": lzma.FILTER_LZMA1, "lc": lc, "lp": lp, "pb": pb, "dict_size": dict_size}])
    return d.decompress(chunk[5:], size)


# ------------------------------------------------------------------ the serialized file and its type trees

def common_strings(ksp_dir):
    """Unity's built-in type and field names, by their offset, as the game's own player has them."""
    for name in ("KSP.app/Contents/Frameworks/UnityPlayer.dylib", "KSP.app/Contents/MacOS/KSP", "UnityPlayer.dll", "KSP.x86_64", "UnityPlayer.so"):
        p = os.path.join(ksp_dir, name)
        if not os.path.exists(p):
            continue
        b = open(p, "rb").read()
        i = b.find(b"AABB\0AnimationClip\0")
        if i < 0:
            continue
        j = b.find(b"\0\0", i)
        table, off = {}, 0
        for s in b[i:j + 1].split(b"\0")[:-1]:
            table[off] = s.decode()
            off += len(s) + 1
        return table
    raise ValueError("Unity's common strings were not found in the game's player under " + ksp_dir)


class Node:
    __slots__ = ("type", "name", "size", "flags", "meta", "level", "children")

    def __init__(self, typ, name, size, flags, meta, level):
        self.type, self.name, self.size, self.flags, self.meta, self.level = typ, name, size, flags, meta, level
        self.children = []


class Reader:
    def __init__(self, b, pos=0, little=True):
        self.b, self.pos, self.e = b, pos, "<" if little else ">"

    def u(self, fmt):
        v = struct.unpack_from(self.e + fmt, self.b, self.pos)
        self.pos += struct.calcsize(self.e + fmt)
        return v[0]

    def bytes(self, n):
        v = self.b[self.pos:self.pos + n]
        self.pos += n
        return v

    def cstr(self):
        s, self.pos = cstr(self.b, self.pos)
        return s

    def align(self, base=0):
        self.pos = base + ((self.pos - base + 3) & ~3)


PRIMS = {"SInt8": "b", "UInt8": "B", "char": "B", "bool": "?", "SInt16": "h", "short": "h", "UInt16": "H", "unsigned short": "H",
         "SInt32": "i", "int": "i", "UInt32": "I", "unsigned int": "I", "Type*": "I", "SInt64": "q", "long long": "q",
         "UInt64": "Q", "unsigned long long": "Q", "FileSize": "Q", "float": "f", "double": "d"}


def read_type_tree(r, version, common):
    count = r.u("i")
    strings_size = r.u("i")
    raw = []
    for _ in range(count):
        _ver = r.u("H")
        level = r.u("B")
        flags = r.u("B")
        t_off = r.u("I")
        n_off = r.u("I")
        size = r.u("i")
        _index = r.u("i")
        meta = r.u("i")
        if version >= 19:
            r.u("Q")
        raw.append((level, flags, t_off, n_off, size, meta))
    buf = r.bytes(strings_size)

    def name(off):
        if off & 0x80000000:
            return common.get(off & 0x7FFFFFFF, "?")
        return cstr(buf, off)[0]

    nodes = [Node(name(t), name(n), size, flags, meta, level) for level, flags, t, n, size, meta in raw]
    stack = []
    for node in nodes:
        while stack and stack[-1].level >= node.level:
            stack.pop()
        if stack:
            stack[-1].children.append(node)
        stack.append(node)
    return nodes[0] if nodes else None


def parse_serialized(blob, common):
    """The objects of a serialized file: (path id, class id, type tree, start, size), and its version."""
    r = Reader(blob, 0, little=False)
    _meta_size = r.u("I")
    _file_size = r.u("I")
    version = r.u("I")
    data_offset = r.u("I")
    if version >= 22:
        raise ValueError("serialized file version %d is not read here" % version)
    little = True
    if version >= 9:
        little = r.u("B") == 0
        r.bytes(3)
    r = Reader(blob, r.pos, little)
    if version >= 7:
        r.cstr()
    if version >= 8:
        r.u("i")
    tree_on = r.u("?") if version >= 13 else True
    types = []
    for _ in range(r.u("i")):
        class_id = r.u("i")
        if version >= 16:
            r.u("B")
        if version >= 17:
            r.u("h")
        if version >= 13:
            if (version < 16 and class_id < 0) or (version >= 16 and class_id == 114):
                r.bytes(16)
            r.bytes(16)
        tree = read_type_tree(r, version, common) if tree_on else None
        if version >= 21:
            for _ in range(r.u("i")):
                r.u("i")
        types.append((class_id, tree))
    if 7 <= version < 14:
        r.u("i")
    objects = []
    for _ in range(r.u("i")):
        if version >= 14:
            r.align()
            path_id = r.u("q")
        else:
            path_id = r.u("i")
        start = r.u("I") + data_offset
        size = r.u("I")
        type_id = r.u("i")
        if version < 16:
            r.u("H")
        if version < 11:
            r.u("H")
        if 11 <= version < 17:
            r.u("h")
        if version in (15, 16):
            r.u("B")
        class_id, tree = types[type_id] if version >= 16 else (type_id, None)
        objects.append((path_id, class_id, tree, start, size))
    return objects, little


def read_value(node, r, base):
    t = node.type
    align = node.meta & 0x4000
    if t in PRIMS:
        v = r.u(PRIMS[t])
    elif t == "string":
        n = r.u("i")
        v = r.bytes(n).decode("utf-8", "replace")
        r.align(base)
    elif t == "TypelessData":
        n = r.u("i")
        v = r.bytes(n)
    elif node.children and (node.children[0].type == "Array" or node.children[0].flags & 1):
        arr = node.children[0]
        n = r.u("i")
        elem = arr.children[1]
        if elem.type in ("UInt8", "SInt8", "char") and not elem.children:
            v = r.bytes(n)
        else:
            v = [read_value(elem, r, base) for _ in range(n)]
        if arr.meta & 0x4000:
            align = True
    else:
        v = {}
        for c in node.children:
            v[c.name] = read_value(c, r, base)
    if align:
        r.align(base)
    return v


def read_objects(blob, common):
    objects, little = parse_serialized(blob, common)
    out = {}
    for path_id, class_id, tree, start, size in objects:
        if tree is None:
            continue
        r = Reader(blob, start, little)
        try:
            v = read_value(tree, r, start)
        except (struct.error, IndexError, ValueError) as ex:
            v = {"_error": str(ex)}
        v["_class"] = class_id
        v["_type"] = tree.type
        out[path_id] = v
    return out


# ------------------------------------------------------------------ a screen: its picture and its text boxes

def png(width, height, rows):
    """A PNG of RGBA rows, top row first."""
    raw = b"".join(b"\0" + row for row in rows)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def texture_png(tex, files):
    """The texture as a PNG, or the reason it cannot be."""
    w, h, fmt = tex.get("m_Width"), tex.get("m_Height"), tex.get("m_TextureFormat")
    data = tex.get("image data") or b""
    stream = tex.get("m_StreamData") or {}
    if not data and stream.get("size"):
        src = files.get(stream.get("path", "").split("/")[-1])
        if src is None:
            return None, "its picture's data file is missing"
        data = src[stream["offset"]:stream["offset"] + stream["size"]]
    if fmt in (4, 5):                      # RGBA32, ARGB32
        stride = w * 4
        if len(data) < stride * h:
            return None, "its picture is short"
        rows = [data[y * stride:(y + 1) * stride] for y in range(h)]
        if fmt == 5:
            rows = [bytes(sum(((p[1], p[2], p[3], p[0]) for p in zip(*[iter(row)] * 4)), ())) for row in rows]
    elif fmt == 3:                         # RGB24
        stride = w * 3
        rows = []
        for y in range(h):
            row = data[y * stride:(y + 1) * stride]
            rows.append(bytes(sum(((row[k], row[k + 1], row[k + 2], 255) for k in range(0, stride, 3)), ())))
    elif fmt in (10, 12):                  # DXT1, DXT5: decoded at half size, each 2x2 averaged
        need = (w // 4) * (h // 4) * (8 if fmt == 10 else 16)
        if len(data) < need:
            return None, "its picture is short"
        w, h, rows = w // 2, h // 2, dxt_half(data, w, h, fmt == 12)
    else:
        return None, "its picture's format %s is not read here" % fmt
    rows.reverse()                         # Unity keeps the bottom row first
    return png(w, h, rows), None


def dxt_half(data, w, h, alpha):
    """A DXT1 or DXT5 texture decoded at half its size (each 2x2 of texels averaged): RGBA rows, bottom first."""
    bw, bh = w // 4, h // 4
    rows = []
    pos = 0
    step = 16 if alpha else 8
    unpack = struct.unpack_from
    for _by in range(bh):
        top, low = bytearray(bw * 8), bytearray(bw * 8)
        for bx in range(bw):
            if alpha:
                a0, a1 = data[pos], data[pos + 1]
                abits = int.from_bytes(data[pos + 2:pos + 8], "little")
                if a0 > a1:
                    ap = (a0, a1, (6 * a0 + a1) // 7, (5 * a0 + 2 * a1) // 7, (4 * a0 + 3 * a1) // 7,
                          (3 * a0 + 4 * a1) // 7, (2 * a0 + 5 * a1) // 7, (a0 + 6 * a1) // 7)
                else:
                    ap = (a0, a1, (4 * a0 + a1) // 5, (3 * a0 + 2 * a1) // 5, (2 * a0 + 3 * a1) // 5, (a0 + 4 * a1) // 5, 0, 255)
                c0, c1, cbits = unpack("<HHI", data, pos + 8)
            else:
                c0, c1, cbits = unpack("<HHI", data, pos)
            pos += step
            r0, g0, b0 = (c0 >> 11) * 255 // 31, ((c0 >> 5) & 63) * 255 // 63, (c0 & 31) * 255 // 31
            r1, g1, b1 = (c1 >> 11) * 255 // 31, ((c1 >> 5) & 63) * 255 // 63, (c1 & 31) * 255 // 31
            if c0 > c1 or alpha:
                pr = (r0, r1, (2 * r0 + r1) // 3, (r0 + 2 * r1) // 3)
                pg = (g0, g1, (2 * g0 + g1) // 3, (g0 + 2 * g1) // 3)
                pb = (b0, b1, (2 * b0 + b1) // 3, (b0 + 2 * b1) // 3)
                pa = (255, 255, 255, 255)
            else:
                pr = (r0, r1, (r0 + r1) // 2, 0)
                pg = (g0, g1, (g0 + g1) // 2, 0)
                pb = (b0, b1, (b0 + b1) // 2, 0)
                pa = (255, 255, 255, 0)
            for qy, row in ((0, top), (1, low)):
                for qx in (0, 1):
                    r = g = b = a = 0
                    for ty in (2 * qy, 2 * qy + 1):
                        for tx in (2 * qx, 2 * qx + 1):
                            i = ty * 4 + tx
                            ci = (cbits >> (2 * i)) & 3
                            r += pr[ci]
                            g += pg[ci]
                            b += pb[ci]
                            a += ap[(abits >> (3 * i)) & 7] if alpha else pa[ci]
                    o = bx * 8 + qx * 4
                    row[o] = r >> 2
                    row[o + 1] = g >> 2
                    row[o + 2] = b >> 2
                    row[o + 3] = a >> 2
        rows.append(bytes(top))
        rows.append(bytes(low))
    return rows


def rect_of(tid, rts, cache, root_size):
    """A RectTransform's rectangle (x, y of its bottom left, width, height), in its canvas's units."""
    if tid in cache:
        return cache[tid]
    rt = rts[tid]
    father = (rt.get("m_Father") or {}).get("m_PathID", 0)
    if father in rts:
        px, py, pw, ph = rect_of(father, rts, cache, root_size)
    else:
        px, py, pw, ph = 0.0, 0.0, root_size[0], root_size[1]
    amin, amax = rt.get("m_AnchorMin", {}), rt.get("m_AnchorMax", {})
    ap, sd, pv = rt.get("m_AnchoredPosition", {}), rt.get("m_SizeDelta", {}), rt.get("m_Pivot", {})
    if father not in rts:                  # the screen's root: its own size, at the origin
        w, h = sd.get("x", root_size[0]) or root_size[0], sd.get("y", root_size[1]) or root_size[1]
        cache[tid] = (0.0, 0.0, w, h)
        return cache[tid]
    ax0, ay0 = px + amin.get("x", 0) * pw, py + amin.get("y", 0) * ph
    ax1, ay1 = px + amax.get("x", 0) * pw, py + amax.get("y", 0) * ph
    w, h = (ax1 - ax0) + sd.get("x", 0), (ay1 - ay0) + sd.get("y", 0)
    rx = ax0 + (ax1 - ax0) * pv.get("x", 0.5) + ap.get("x", 0) - w * pv.get("x", 0.5)
    ry = ay0 + (ay1 - ay0) * pv.get("y", 0.5) + ap.get("y", 0) - h * pv.get("y", 0.5)
    cache[tid] = (rx, ry, w, h)
    return cache[tid]


TAG = re.compile(r"<(/?)([a-zA-Z]+)(=[^>]*)?>")


def markdown(text):
    """TextMeshPro's rich text as Markdown: bold and italics kept, line breaks kept, other tags dropped."""
    def tag(m):
        close, name = m.group(1), m.group(2).lower()
        if name == "b":
            return "**"
        if name == "i":
            return "*"
        if name == "br":
            return "\n"
        return ""
    text = text.replace("\r\n", "\n").replace("\\n", "\n")
    text = TAG.sub(tag, text)
    text = re.sub(r"\*\*(\s*)\*\*", r"\1", text)
    text = re.sub(r"(\*\*|(?<!\*)\*(?!\*))(.+?)\1", emphasis, text, flags=re.S)
    lines = []
    for line in text.split("\n"):
        line = line.rstrip()
        if line.startswith("#"):
            line = "\\" + line
        lines.append(line)
    return "\n".join(lines).strip("\n")


def emphasis(m):
    """Bold or italics that Markdown shows: the marks on each line, inside its spaces."""
    mark, inner = m.group(1), m.group(2)
    out = []
    for line in inner.split("\n"):
        core = line.strip()
        if not core:
            out.append(line)
            continue
        lead = line[:len(line) - len(line.lstrip())]
        trail = line[len(line.rstrip()):]
        out.append(lead + mark + core + mark + trail)
    return "\n".join(out)


def read_screen(path, common):
    """A screen's bundle: its pictures (name, png or reason) and its text boxes in reading order."""
    files = read_bundle(path)
    pictures, boxes = [], []
    for name, blob in files.items():
        if name.endswith(".resS") or name.endswith(".resource"):
            continue
        objs = read_objects(blob, common)
        rts = {pid: o for pid, o in objs.items() if o["_type"] == "RectTransform"}
        by_go = {}
        for pid, o in rts.items():
            go = (o.get("m_GameObject") or {}).get("m_PathID")
            if go is not None:
                by_go[go] = pid
        cache = {}
        seen = set()
        for pid, o in objs.items():
            if o["_type"] == "Texture2D":
                tname = o.get("m_Name", "")
                if tname.endswith("SDF Atlas") or tname in seen:
                    continue                # a font's glyphs, or the same picture again
                seen.add(tname)
                data, why = texture_png(o, files)
                pictures.append((tname, data, why))
            elif o["_type"] == "MonoBehaviour" and isinstance(o.get("m_text"), str):
                go = (o.get("m_GameObject") or {}).get("m_PathID")
                tid = by_go.get(go)
                x, y, w, h = rect_of(tid, rts, cache, (1024.0, 768.0)) if tid in rts else (0.0, 0.0, 0.0, 0.0)
                name_go = objs.get(go, {}).get("m_Name", "")
                if o["m_text"].strip():
                    boxes.append((y + h, x, name_go, o["m_text"]))
    # reading order: top to bottom (rows within 12 units), then left to right
    boxes.sort(key=lambda b: (-b[0], b[1]))
    ordered, row, top = [], [], None
    for b in boxes:
        if top is not None and top - b[0] > 12:
            ordered += sorted(row, key=lambda x: x[1])
            row = []
        if not row:
            top = b[0]
        row.append(b)
    ordered += sorted(row, key=lambda x: x[1])
    return pictures, [(b[2], b[3]) for b in ordered]


# ------------------------------------------------------------------ the index and the pages

def dictionary(path):
    words = {}
    for line in open(path, encoding="utf-8", errors="replace"):
        m = re.match(r"\s*(#autoLOC_\w+)\s*=\s*(.*?)\s*$", line)
        if m and m.group(1) not in words:
            words[m.group(1)] = m.group(2)
    return words


def safe(name):
    return re.sub(r'[\\/:*?"<>|#^\[\]]', "-", name).strip(" .") or "untitled"


def link(target, here):
    rel = os.path.relpath(target, os.path.dirname(here)).replace(os.sep, "/")
    return rel.replace(" ", "%20")


def main(argv):
    ap = argparse.ArgumentParser(prog="kspedia_export.py", description=__doc__)
    ap.add_argument("out", nargs="?", help="the folder to write the pages into")
    ap.add_argument("--ksp-dir", help="the game's folder (default: $KSP_DIR, else Steam's usual place)")
    ap.add_argument("--dump", metavar="BUNDLE", help="list one bundle's objects, to check the reader")
    ap.add_argument("--version", action="version", version=VERSION)
    a = ap.parse_args(argv)
    ksp = os.path.expanduser(a.ksp_dir or os.environ.get("KSP_DIR") or STEAM)
    try:
        common = common_strings(ksp)
    except (OSError, ValueError) as ex:
        print("error: " + str(ex), file=sys.stderr)
        return 2
    if a.dump:
        for name, blob in read_bundle(a.dump).items():
            print("==", name, len(blob))
            if name.endswith(".resS"):
                continue
            for pid, o in read_objects(blob, common).items():
                short = {k: (v if not isinstance(v, (bytes, list, dict)) or len(repr(v)) < 160 else type(v).__name__ + "[%d]" % len(v)) for k, v in o.items()}
                print(pid, short)
        return 0
    if not a.out:
        ap.print_usage(sys.stderr)
        return 2
    pedia = os.path.join(ksp, "GameData/Squad/KSPedia")
    words = dictionary(os.path.join(ksp, "GameData/Squad/Localization/dictionary.cfg"))
    title = lambda key: words.get(key, key) if key else ""
    root_files = read_bundle(os.path.join(pedia, "kspedia.ksp"))
    xml_text = None
    for name, blob in root_files.items():
        for o in read_objects(blob, common).values():
            if o["_type"] == "TextAsset" and o.get("m_Name") == "kspedia_kspedia":
                s = o.get("m_Script")
                xml_text = s.decode("utf-8") if isinstance(s, bytes) else s
    if not xml_text:
        print("error: the KSPedia's index (kspedia_kspedia.xml) was not found in kspedia.ksp", file=sys.stderr)
        return 2
    tree = ET.fromstring(xml_text)
    bundles = {f[len("kspedia_"):-len(".ksp")].lower(): os.path.join(pedia, f) for f in os.listdir(pedia)
               if f.startswith("kspedia_") and f.endswith(".ksp")}

    out = os.path.abspath(a.out)
    images = os.path.join(out, "images")
    os.makedirs(images, exist_ok=True)
    for dp, _dn, fn in os.walk(out):       # the pages written before, and their pictures
        if os.path.relpath(dp, out).split(os.sep)[0].startswith("."):
            continue
        for f in fn:
            if f.endswith(".md") or (dp == images and f.endswith(".png")):
                os.remove(os.path.join(dp, f))
    for dp, dn, fn in sorted(os.walk(out), key=lambda w: -len(w[0])):
        if dp != out and dp != images and not os.listdir(dp) and not os.path.relpath(dp, out).startswith("."):
            os.rmdir(dp)                   # a folder left empty by the pages removed

    # the pages in the game's order: (screen, folder, up page) ; a section's title screen first
    order, home, placed = [], [], {}

    def place(screen, folder, up):
        if not screen:
            return None
        key = screen.lower()
        if key in placed:
            return placed[key]
        path = os.path.join(folder, safe(screen) + ".md")
        placed[key] = path
        order.append((screen, path, up))
        return path

    def section(el, folder, depth, up):
        name = title(el.findtext("Title") or el.get("Name"))
        folder = os.path.join(folder, safe(name))
        head = place(el.findtext("TitleScreen"), folder, up)
        home.append((depth, name, head))
        for s in el.findall("./Screens/Screen"):
            p = place(s.text, folder, head or up)
            if p:
                home.append((depth + 1, s.text, p))
        for sub in el.findall("./Subcategories/Subcategory"):
            section(sub, folder, depth + 1, head or up)

    home_path = os.path.join(out, "Home.md")
    for cat in tree.findall("./Categories/Category"):
        section(cat, out, 0, home_path)
    unlisted = sorted(k for k in bundles if k not in placed and k != "")
    for key in unlisted:
        place(os.path.basename(bundles[key])[len("kspedia_"):-len(".ksp")], os.path.join(out, "Not in the index"), home_path)

    problems, titles, written, pictures_written, empty = [], {}, 0, 0, []
    pages = {}
    jobs = {}
    with concurrent.futures.ProcessPoolExecutor() as pool:
        for screen, path, up in order:
            key = screen.lower()
            if key not in bundles:
                problems.append(screen + ": no bundle kspedia_" + key + ".ksp")
                continue
            jobs[path] = (screen, up, pool.submit(read_screen, bundles[key], common))
        for path, (screen, up, job) in jobs.items():
            try:
                pics, boxes = job.result()
            except Exception as ex:        # one screen's failure is reported, the rest still written
                problems.append(screen + ": " + str(ex))
                continue
            if not pics and not boxes:
                empty.append(screen)
                continue
            pages[path] = (screen, up, pics, boxes)
    for path, (screen, up, pics, boxes) in pages.items():
        first = next((markdown(t).replace("**", "").replace("*", "").strip() for _n, t in boxes if markdown(t).strip()), "")
        titles[path] = first.split("\n")[0][:80] if first and len(first) <= 80 and "\n" not in first else screen

    paths = [p for _s, p, _u in order if p in pages]
    for n, path in enumerate(paths):
        screen, up, pics, boxes = pages[path]
        os.makedirs(os.path.dirname(path), exist_ok=True)
        lines = ["# " + titles[path], ""]
        for k, (pname, data, why) in enumerate(pics):
            if data is None:
                problems.append(screen + ": " + why)
                continue
            img = os.path.join(images, safe(screen) + ("" if k == 0 else "-%d" % k) + ".png")
            with open(img, "wb") as f:
                f.write(data)
            pictures_written += 1
            lines += ["![%s](%s)" % (safe(pname or screen), link(img, path)), ""]
        texts = [markdown(t) for _n, t in boxes]
        if texts and titles[path] != screen and texts[0].replace("**", "").replace("*", "").strip() == titles[path]:
            texts = texts[1:]
        for t in texts:
            if t.strip():
                lines += [t, ""]
        nav = []
        if up and up != path and (up in pages or up == home_path):
            nav.append("Up: [%s](%s)" % (titles.get(up, "Home"), link(up, path)))
        if n > 0:
            nav.append("Back: [%s](%s)" % (titles[paths[n - 1]], link(paths[n - 1], path)))
        if n + 1 < len(paths):
            nav.append("On: [%s](%s)" % (titles[paths[n + 1]], link(paths[n + 1], path)))
        nav.append("[KSPedia home](%s)" % link(home_path, path))
        lines += ["---", "", " · ".join(nav), ""]
        with open(path, "w", encoding="utf-8") as f:
            f.write("\n".join(lines))
        written += 1

    h = ["# KSPedia", "",
         "The game's own KSPedia (Kerbal Space Program 1.12.5), exported for reading with "
         "`CustomCodeBuildScripts/kspedia_export.py` in ksp-ai-bridge. It is Squad's text and pictures: never in a "
         "public repository.", ""]
    for depth, name, p in home:
        label = titles.get(p, name) if p in pages and depth > 0 and name == pages[p][0] else name
        entry = "[%s](%s)" % (label, link(p, home_path)) if p in pages else label
        h.append("  " * depth + "- " + (("**" + entry + "**") if depth == 0 else entry))
    shown = [placed[key] for key in unlisted if placed[key] in pages]
    if shown:
        h += ["", "## Not in the index", "", "Pages in the game's KSPedia folder that its index does not list:", ""]
        for p in shown:
            h.append("- [%s](%s)" % (titles[p], link(p, home_path)))
    if empty:
        h += ["", "Left out, as they hold neither a picture nor any text: " + ", ".join("`kspedia_%s.ksp`" % e.lower() for e in sorted(empty)) + "."]
    with open(home_path, "w", encoding="utf-8") as f:
        f.write("\n".join(h) + "\n")

    print("pages %d, pictures %d, screens in the index %d, bundles %d, not in the index %d, empty (left out) %d"
          % (written, pictures_written, len(order) - len(unlisted), len(bundles), len(unlisted), len(empty)))
    for e in empty:
        print("empty, left out: " + e)
    for p in problems:
        print("not converted: " + p)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-02 - 1.0.0: First version (Chris: "Can you create a Wiki in the
#              ksp-ai-bridge-sessions with these KSPedia documents and format in Markdown file
#              format so I can read with Obsidian?").
# 2026-12-02 - 1.0.1: Its words on where the export may go: never in a public repository;
#              the sessions repository keeps it, being private (Chris's decision). Before:
#              "never commit it", the folder in that repository's .gitignore.
#-------------------------------------------------------------------------------------/
