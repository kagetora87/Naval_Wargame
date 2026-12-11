# Shared ship kit: material library, texture slots and the drop-in folder for hand-made textures and decals
# (docs/workflows/ship-kit.md).
#
# Every ship material names a texture set ("deck", "paint", "hull"...). When finish.py needs <set>_<map>.png it takes
# the first that exists of:
#   1. a PINNED file in the ship's installed textures: assets/ships/<ship>/textures/<set>_<map>.png listed as pinned in
#      assets/ships/<ship>/textures/kit_textures.json (a file someone replaced by hand; builds never overwrite it),
#   2. the shared library: assets/textures/ship/<slot>/<slot>_<map>.png, where <slot> is the set's library slot
#      (assets/textures/ship/library.json "sets", or the ship's own SLOTS table),
#   3. the ship's generated texture: tools/blender/<ship>/tex/<set>_<map>.png (texgen.py / tinted colours).
# 1 and 2 are copied to out/slots/<set>_<map>.png first, so the exported glTF keeps the ship's own file names and the
# committed .import files (BC7) still match.
import os, json, hashlib, shutil

KIT = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(KIT, "..", "..", ".."))
LIBRARY = os.path.join(REPO, "assets", "textures", "ship")
DECALS = os.path.join(REPO, "assets", "textures", "ship_decals")
MAPS = ("albedo", "normal", "orm")

# Plain colours that most ships tint from their small-fittings texture (name, sRGB, roughness, metallic). A ship can
# pass its own list; these are the T-AOE values.
STANDARD_TINTS = (("black", (24, 24, 25), 0.75, 0.0), ("metal", (95, 97, 98), 0.45, 0.85), ("white", (226, 228, 224), 0.5, 0.0),
                  ("red", (168, 34, 28), 0.5, 0.0), ("bronze", (176, 141, 60), 0.35, 1.0), ("soot", (30, 28, 26), 0.85, 0.2),
                  ("yellow", (226, 180, 22), 0.6, 0.0), ("light", (250, 244, 225), 0.3, 0.0), ("fitdark", (40, 42, 44), 0.7, 0.2),
                  ("funnelblack", (24, 25, 26), 0.8, 0.0), ("rubber", (52, 56, 58), 0.8, 0.0), ("wire", (70, 70, 70), 0.6, 0.6),
                  ("chain", (60, 50, 44), 0.7, 0.6))

# Standard material table: material -> (texture set, normal set, uv mode, tile metres, alpha). A ship's MATS starts
# from this and adds or overrides its own (special decks, arrays, liveries).
STANDARD_MATS = {
    "M_Hull": ("hull", "hull", "box", 9.6, False),
    "M_Transom": ("hull", "hull", "box", 9.6, False),
    "M_BootTop": ("boottop", "boottop", "box", 9.6, False),
    "M_Antifoul": ("antifoul", "antifoul", "box", 9.6, False),
    "M_Bulwark": ("paint", "paint", "box", 7.2, False),
    "M_HullFit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_Super": ("paint", "paint", "box", 7.2, False),
    "M_Soffit": ("soffit", "paint", "box", 7.2, False),
    "M_Fit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_FitDark": ("fitdark", "paintfit", "box", 2.4, False),
    "M_Door": ("paintfit", "paintfit", "box", 2.4, False),
    "M_Deck": ("deck", "deck", "box", 4.8, False),
    "M_DeckTop": ("decktop", "decktop", "box", 4.8, False),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Radome": ("radome", "radome", "box", 4.0, False),
    "M_Louvre": ("louvre", "louvre", "box", 0.6, False),
    "M_Grating": ("grating", "grating", "box", 0.6, False),
    "M_Interior": ("interior", "interior", "box", 2.4, False),
    "M_Soot": ("soot", "paintfit", "box", 2.4, False),
    "M_Black": ("black", "paintfit", "box", 2.4, False),
    "M_Metal": ("metal", "paintfit", "box", 2.4, False),
    "M_Red": ("red", "paintfit", "box", 2.4, False),
    "M_Bronze": ("bronze", "paintfit", "box", 2.4, False),
    "M_White": ("white", "paintfit", "box", 2.4, False),
    "M_Yellow": ("yellow", "paintfit", "box", 2.4, False),
    "M_Light": ("light", "paintfit", "box", 2.4, False),
    "M_Rubber": ("rubber", "paintfit", "box", 2.4, False),
    "M_Wire": ("wire", "paintfit", "box", 2.4, False),
    "M_Chain": ("chain", "paintfit", "box", 2.4, False),
    "M_FunnelBlack": ("funnelblack", "paintfit", "box", 2.4, False),
}


def standard_mats(**extra):
    d = dict(STANDARD_MATS)
    d.update(extra)
    return d


# ------------------------------------------------------------------ library (assets/textures/ship/library.json)
def library():
    p = os.path.join(LIBRARY, "library.json")
    if not os.path.exists(p):
        return {"slots": {}, "sets": {}}
    with open(p) as f:
        return json.load(f)


def slot_of(tex_set, ship_slots=None):
    """Library slot for a ship texture set: the ship's SLOTS table wins, then library.json "sets"."""
    if ship_slots and tex_set in ship_slots:
        return ship_slots[tex_set]
    return library().get("sets", {}).get(tex_set)


def slot_tile(tex_set, ship_slots=None):
    """Tile size (metres) a library texture was made for, when the slot has a file; None = keep the ship's tile."""
    s = slot_of(tex_set, ship_slots)
    if not s or not os.path.exists(os.path.join(LIBRARY, s, "%s_albedo.png" % s)):
        return None
    return library().get("slots", {}).get(s, {}).get("tile_m")


# ------------------------------------------------------------------ pinned files (assets/ships/<ship>/textures/kit_textures.json)
def record_path(asset_dir):
    return os.path.join(asset_dir, "textures", "kit_textures.json")


def load_record(asset_dir):
    p = record_path(asset_dir)
    if os.path.exists(p):
        with open(p) as f:
            return json.load(f)
    return {"pinned": {}, "generated": {}}


def save_record(asset_dir, rec):
    os.makedirs(os.path.dirname(record_path(asset_dir)), exist_ok=True)
    with open(record_path(asset_dir), "w") as f:
        json.dump(rec, f, indent=1, sort_keys=True)
        f.write("\n")


def sha(p):
    with open(p, "rb") as f:
        return hashlib.sha1(f.read()).hexdigest()


class Resolver:
    """Finds the source file for <name>.png (name = <set>_<map>) for one ship, in the order at the top of this file."""

    def __init__(self, ship, tex_dir, out_dir, asset_dir=None, ship_slots=None, log=print):
        self.ship, self.tex, self.ship_slots, self.log = ship, tex_dir, ship_slots or {}, log
        self.asset = asset_dir or os.path.join(REPO, "assets", "ships", ship)
        self.pinned = load_record(self.asset).get("pinned", {})
        self.slots_dir = os.path.join(out_dir, "slots")
        shutil.rmtree(self.slots_dir, ignore_errors=True)
        self.used = {}

    def path(self, name):
        p = os.path.join(self.tex, name + ".png")
        if name.startswith("decal_") and name.endswith("_albedo"):
            src = decal_path(name[len("decal_"):-len("_albedo")])
            return self._stage(name, src, "decal") if src else p
        if name + ".png" in self.pinned:
            src = os.path.join(self.asset, "textures", name + ".png")
            if os.path.exists(src):
                return self._stage(name, src, "pinned")
        tex_set, _, mp = name.rpartition("_")
        s = slot_of(tex_set, self.ship_slots) if mp in MAPS else None
        if s:
            src = os.path.join(LIBRARY, s, "%s_%s.png" % (s, mp))
            if os.path.exists(src):
                return self._stage(name, src, "library:" + s)
        return p

    def _stage(self, name, src, why):
        os.makedirs(self.slots_dir, exist_ok=True)
        dst = os.path.join(self.slots_dir, name + ".png")
        if not os.path.exists(dst):
            shutil.copyfile(src, dst)
            self.used[name] = why
            self.log("slots: %-24s <- %s" % (name, why))
        return dst


# ------------------------------------------------------------------ decals (assets/textures/ship_decals)
def decal_path(name):
    """RGBA decal image for a named decal slot, or None when nobody has made it yet (decals.json lists the slots)."""
    p = os.path.join(DECALS, name + ".png")
    return p if os.path.exists(p) else None
