# Shared ship kit install step (docs/workflows/ship-kit.md): copy a finished build into assets/ships/<ship> without
# ever overwriting a texture someone replaced by hand, and give every new texture a complete BC7 .import file.
#   python3 install.py <out_dir> <asset_dir> <name>          (build.sh runs it with Blender's Python on the PC)
#   python3 install.py --pin <asset_dir> [file.png ...]      mark files as hand-made (all current pngs if none given)
#   python3 install.py --unpin <asset_dir> file.png ...      let builds replace them again
#
# assets/ships/<ship>/textures/kit_textures.json keeps, per texture, the sha1 of what the last build installed
# ("generated") and the files that are hand-made ("pinned"). A build:
#   - skips pinned files (and finish.py used them as its input, so the glTF and AO match them),
#   - pins any installed file whose bytes differ from what the previous build installed (someone replaced it without
#     telling the kit) and says so,
#   - records the new generated hashes.
# Ships built before the kit have no record: their hand-made files have to be pinned once with --pin.
import os, sys, json, shutil, hashlib

KIT = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(KIT, "..", "..", ".."))
sys.path.insert(0, os.path.join(REPO, "tools"))
import godot_imports as GI          # noqa: E402


def sha(p):
    with open(p, "rb") as f:
        return hashlib.sha1(f.read()).hexdigest()


def rec_path(asset):
    return os.path.join(asset, "textures", "kit_textures.json")


def load(asset):
    p = rec_path(asset)
    if os.path.exists(p):
        with open(p) as f:
            return json.load(f)
    return {"pinned": {}, "generated": {}}


def save(asset, rec):
    os.makedirs(os.path.dirname(rec_path(asset)), exist_ok=True)
    with open(rec_path(asset), "w", newline="\n") as f:
        json.dump(rec, f, indent=1, sort_keys=True)
        f.write("\n")


BAKED = ("_ao.png", "_grime.png")      # per-build bakes: always replaced, never recorded (the record stays clean)

TEMPLATE = """[remap]

importer="texture"
type="CompressedTexture2D"

[params]

compress/mode=2
compress/high_quality=true
compress/normal_map=%d
mipmaps/generate=true
"""


def write_import(png, taken):
    """Complete BC7 .import for a new texture (normal maps flagged), as tools/godot_imports.py writes them."""
    f = png + ".import"
    text = TEMPLATE % (1 if png.endswith("_normal.png") else 0)
    with open(f, "w", encoding="utf-8", newline="\n") as h:
        h.write(GI.complete_texture(f, GI.parse(text), GI.new_uid(taken)))


def install(out, asset, name):
    tex_out = os.path.join(out, "textures")
    tex_dst = os.path.join(asset, "textures")
    os.makedirs(tex_dst, exist_ok=True)
    rec = load(asset)
    pinned, gen = rec.setdefault("pinned", {}), rec.setdefault("generated", {})
    for fn in [f for f in gen if f.endswith(BAKED)]:
        gen.pop(fn)
    for fn in sorted(gen):                        # replaced by hand since the last build -> pin it
        p = os.path.join(tex_dst, fn)
        if fn not in pinned and os.path.exists(p) and sha(p) != gen[fn]:
            pinned[fn] = "changed outside the build, kept (pinned by install)"
            print("install: %s was replaced by hand, pinned (kept)" % fn)
    for ext in (".gltf", ".bin"):
        shutil.copyfile(os.path.join(out, name + ext), os.path.join(asset, name + ext))
    taken = set(GI.all_uids())
    new_imports = kept = copied = 0
    for fn in sorted(os.listdir(tex_out)):
        if not fn.endswith(".png"):
            continue
        dst = os.path.join(tex_dst, fn)
        if fn in pinned and os.path.exists(dst):
            kept += 1
            gen.pop(fn, None)
            continue
        shutil.copyfile(os.path.join(tex_out, fn), dst)
        if not fn.endswith(BAKED):
            gen[fn] = sha(dst)
        copied += 1
        if not os.path.exists(dst + ".import"):
            write_import(dst, taken)
            new_imports += 1
    save(asset, rec)
    print("installed %s: %d textures copied, %d hand-made kept, %d new .import files (BC7)" % (asset, copied, kept, new_imports))


def pin(asset, files, on=True):
    rec = load(asset)
    tex = os.path.join(asset, "textures")
    files = files or sorted(f for f in os.listdir(tex) if f.endswith(".png"))
    for fn in files:
        fn = os.path.basename(fn)
        if on:
            rec["pinned"][fn] = "hand-made"
            rec["generated"].pop(fn, None)
        else:
            rec["pinned"].pop(fn, None)
        print(("pinned " if on else "unpinned ") + fn)
    save(asset, rec)


if __name__ == "__main__":
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    if a and a[0] in ("--pin", "--unpin"):
        pin(os.path.abspath(a[1]), a[2:], a[0] == "--pin")
    else:
        install(os.path.abspath(a[0]), os.path.abspath(a[1]), a[2])
