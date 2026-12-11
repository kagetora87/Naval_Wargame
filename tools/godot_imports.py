#!/usr/bin/env python3
"""Write complete Godot .import files so an import never rewrites tracked files.

Why: build scripts used to write path-less BC7 templates (no uid, path, source_file,
dest_files and only some params). Godot fills those in on every fresh import, so each
PC capture round left ~300 modified .import files that had to be stashed before the
next branch switch. A complete file is left byte-for-byte alone by Godot.

    python3 tools/godot_imports.py fix   [paths...]   # complete files in place
    python3 tools/godot_imports.py check [paths...]   # exit 1 if any file is incomplete
                                                      # or two files share a uid

Paths default to every tracked *.import file (git ls-files). Directories are searched.

Rules (match Godot 4.7 output exactly; checked against 411 files Godot wrote on the PC):
- uid: fresh random 63-bit id in Godot's text form (a-y, 0-8), unique across the repo.
  Never copy uid/path lines between files (six textures once shared one uid).
- path/dest_files: res://.godot/imported/<file>-<md5 of res path>.<ext>
- textures: compress/mode 2 -> path.bptc (high_quality=true) or path.s3tc; else path=.
- scenes: params are kept as they are; only uid, path, source_file, dest_files added.
Other importers (skip, keep, sounds, fonts...) are left alone.
"""
import hashlib
import os
import random
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

TEXTURE_PARAMS = [
    ("compress/mode", "0"),
    ("compress/high_quality", "false"),
    ("compress/lossy_quality", "0.7"),
    ("compress/uastc_level", "0"),
    ("compress/rdo_quality_loss", "0.0"),
    ("compress/hdr_compression", "1"),
    ("compress/normal_map", "0"),
    ("compress/channel_pack", "0"),
    ("mipmaps/generate", "false"),
    ("mipmaps/limit", "-1"),
    ("roughness/mode", "0"),
    ("roughness/src_normal", '""'),
    ("process/channel_remap/red", "0"),
    ("process/channel_remap/green", "1"),
    ("process/channel_remap/blue", "2"),
    ("process/channel_remap/alpha", "3"),
    ("process/fix_alpha_border", "true"),
    ("process/premult_alpha", "false"),
    ("process/normal_map_invert_y", "false"),
    ("process/hdr_as_srgb", "false"),
    ("process/hdr_clamp_exposure", "false"),
    ("process/size_limit", "0"),
    ("detect_3d/compress_to", "1"),
]

SCENE_EXT = {"scene": "scn"}


def uid_text(n):
    # Godot ResourceUID::id_to_text: base 34, digits 'a'..'y' then '0'..'8'.
    chars = "abcdefghijklmnopqrstuvwxy012345678"
    s = ""
    while True:
        s = chars[n % 34] + s
        n //= 34
        if n == 0:
            break
    return "uid://" + s


def new_uid(taken):
    rng = random.SystemRandom()
    while True:
        u = uid_text(rng.getrandbits(63))
        if u not in taken:
            taken.add(u)
            return u


def parse(text):
    """Return list of (section, [lines]) keeping order; section None = before any header."""
    sections = []
    cur = (None, [])
    for line in text.split("\n"):
        m = re.match(r"^\[([a-z_]+)\]$", line)
        if m:
            sections.append(cur)
            cur = (m.group(1), [])
        else:
            cur[1].append(line)
    sections.append(cur)
    return sections


def keyvals(lines):
    out = {}
    key = None
    for line in lines:
        m = re.match(r"^([A-Za-z0-9_/.]+)=(.*)$", line)
        if m:
            key = m.group(1)
            out[key] = m.group(2)
        elif key and line != "":
            out[key] += "\n" + line  # multi-line value (metadata={...})
    return out


def res_path(import_file):
    rel = os.path.relpath(import_file[: -len(".import")], ROOT).replace(os.sep, "/")
    return "res://" + rel


def imported_base(res):
    return "res://.godot/imported/%s-%s" % (res.rsplit("/", 1)[-1], hashlib.md5(res.encode()).hexdigest())


def complete_texture(f, secs, uid):
    remap = keyvals(dict(secs).get("remap", []))
    params = keyvals(dict(secs).get("params", []))
    res = res_path(f)
    base = imported_base(res)
    p = {k: params.get(k, d) for k, d in TEXTURE_PARAMS}
    extra = [k for k in params if k not in p]
    if extra:
        raise ValueError("unknown texture params %s" % extra)
    if p["compress/mode"] == "2":
        fmt = "bptc" if p["compress/high_quality"] == "true" else "s3tc"
        dest = "%s.%s.ctex" % (base, fmt)
        path_line = 'path.%s="%s"' % (fmt, dest)
        meta = 'metadata={\n"imported_formats": ["s3tc_bptc"],\n"vram_texture": true\n}'
    elif p["compress/mode"] in ("0", "1"):
        dest = "%s.ctex" % base
        path_line = 'path="%s"' % dest
        meta = 'metadata={\n"vram_texture": false\n}'
    else:
        raise ValueError("compress/mode %s not handled" % p["compress/mode"])
    lines = [
        "[remap]", "",
        'importer="texture"',
        "type=%s" % remap.get("type", '"CompressedTexture2D"'),
        'uid="%s"' % uid,
        path_line,
        meta, "",
        "[deps]", "",
        'source_file="%s"' % res,
        'dest_files=["%s"]' % dest, "",
        "[params]", "",
    ] + ["%s=%s" % (k, v) for k, v in p.items()]
    return "\n".join(lines) + "\n"


def complete_scene(f, text, uid):
    res = res_path(f)
    dest = "%s.scn" % imported_base(res)
    out = []
    for line in text.split("\n"):
        if re.match(r"^(uid|path|source_file|dest_files)=", line):
            continue
        out.append(line)
        if line.startswith("type=") and "[deps]" not in "\n".join(out):
            out += ['uid="%s"' % uid, 'path="%s"' % dest]
        if line == "[deps]":
            out += ["", 'source_file="%s"' % res, 'dest_files=["%s"]' % dest]
    text = "\n".join(out)
    if "\n[deps]\n" not in text:
        text = text.replace("\n[params]\n", '\n[deps]\n\nsource_file="%s"\ndest_files=["%s"]\n\n[params]\n' % (res, dest), 1)
    text = text.replace('dest_files=["%s"]\n\n\n' % dest, 'dest_files=["%s"]\n\n' % dest)
    return text


def needs_fix(text):
    if re.search(r'^importer="(texture|scene)"', text, re.M) is None:
        return False
    if "\r" in text:
        return True
    return not (re.search(r"^uid=", text, re.M) and re.search(r"^dest_files=", text, re.M)
                and re.search(r"^source_file=", text, re.M)
                and (not re.search(r'^importer="texture"', text, re.M)
                     or re.search(r"^process/hdr_clamp_exposure=", text, re.M)))


def files_from(args):
    if not args:
        out = subprocess.run(["git", "ls-files", "*.import"], cwd=ROOT, capture_output=True,
                             text=True, check=True).stdout.split()
        return [os.path.join(ROOT, p) for p in out]
    res = []
    for a in args:
        if os.path.isdir(a):
            for d, _, fs in os.walk(a):
                if "/.godot" in d.replace(os.sep, "/"):
                    continue
                res += [os.path.join(d, x) for x in fs if x.endswith(".import")]
        else:
            res.append(a)
    return [os.path.abspath(x) for x in res]


def all_uids():
    """uid -> files, over every .import and .uid file under the project (tracked or not)."""
    seen = {}
    for d, dirs, fs in os.walk(ROOT):
        dirs[:] = [x for x in dirs if x not in (".git", ".godot", "build")]
        for x in fs:
            if x.endswith(".import") or x.endswith(".uid"):
                p = os.path.join(d, x)
                with open(p, encoding="utf-8", errors="replace") as h:
                    m = re.search(r'^uid="?(uid://[a-z0-9]+)', h.read(), re.M)
                if m:
                    seen.setdefault(m.group(1), []).append(p)
    return seen


def main():
    if len(sys.argv) < 2 or sys.argv[1] not in ("fix", "check"):
        print(__doc__)
        return 2
    mode, files = sys.argv[1], files_from(sys.argv[2:])
    uids = all_uids()
    dup = {u: fs for u, fs in uids.items() if len(fs) > 1}
    targets = set(files)
    bad = 0
    taken = set(uids)
    for f in sorted(files):
        with open(f, encoding="utf-8", newline="") as h:
            text = h.read()
        dup_here = any(f in fs for fs in dup.values())
        if not needs_fix(text) and not dup_here:
            continue
        bad += 1
        rel = os.path.relpath(f, ROOT)
        if mode == "check":
            print("incomplete" if not dup_here else "shared uid", rel)
            continue
        text = text.replace("\r\n", "\n")
        m = re.search(r'^uid="(uid://[^"]+)"', text, re.M)
        keep = m and not dup_here
        if dup_here:
            # keep the uid on the first file that holds it, renew it on the others
            u = m.group(1)
            keep = sorted(dup[u])[0] == f
            if not keep:
                dup[u] = [x for x in dup[u] if x != f]
        uid = m.group(1) if keep else new_uid(taken)
        if re.search(r'^importer="texture"', text, re.M):
            new = complete_texture(f, parse(text), uid)
        else:
            new = complete_scene(f, text, uid)
        with open(f, "w", encoding="utf-8", newline="\n") as h:
            h.write(new)
        print("fixed", rel)
    if mode == "check":
        print("%d incomplete or shared-uid .import files" % bad)
        return 1 if bad else 0
    print("%d .import files completed" % bad)
    return 0


if __name__ == "__main__":
    sys.exit(main())
