#!/usr/bin/env python3
"""Pre-merge check: run before any merge to main (docs/workflows/premerge-check.md).

    python3 tools/premerge_check.py [BRANCH] [--base origin/main] [--no-fetch] [--no-build]
                                    [--assets changed|all|none|PATH...] [--report FILE] [--write-baseline]

BRANCH defaults to HEAD. Nothing in the working folder, the index or any branch is changed: the merge is done
in memory (git merge-tree) and the merged files are checked out into a temp folder.

1. merge      the branch merges into main without conflicts
2. build      `dotnet build` of the MERGED tree from committed files only, so a file that exists only on one
              machine (MissionEditorUiSelfTest.cs, PestoTypes.cs) fails here instead of on main. On a compile
              error it looks for the missing type in untracked files of this folder and names them.
3. refs       every res:// path the branch adds (code, scenes, resources, glTF image/buffer uris) exists in the
              merged tree; new importable files (png, gltf, wav...) carry a .import, new .cs/.gdshader a .uid
4. imports    tools/godot_imports.py check over the merged tree (complete .import files, no shared uids)
5. assets     tools/gltf_checks.py on every model the branch touches: BC7 + mipmaps, baked AO, far LOD,
              triangle budget (tools/asset_budgets.json), coplanar overlaps, floating pieces, waterline
              Issues already on main are listed in tools/asset_baseline.json: they show as KNOWN and do not
              block; anything new or worse fails.
6. pc-steps   reminds which steps only the PC can do (FPS check, in-game look via game_ship_review)

Exit 0 = PASS (merge allowed), 1 = FAIL, 2 = could not run.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(ROOT, "tools"))

BASELINE = os.path.join(ROOT, "tools", "asset_baseline.json")
CODE_EXT = (".cs", ".csproj", ".props", ".targets", ".sln", ".json")
REF_TEXT_EXT = (".cs", ".tscn", ".tres", ".gdshader", ".gdshaderinc", ".gd", ".json", ".cfg", ".godot")
IMPORTABLE = (".png", ".jpg", ".jpeg", ".webp", ".exr", ".hdr", ".svg", ".tga", ".gltf", ".glb", ".obj", ".fbx",
              ".blend", ".wav", ".ogg", ".mp3", ".ttf", ".otf", ".woff2")
NEEDS_UID = (".cs", ".gdshader", ".gdshaderinc", ".gd")
MODEL_EXT = (".gltf", ".glb")
VISUAL_DIRS = ("assets/", "ships/", "ocean/", "shaders/", "world/", "vehicles/", "aircraft/", "weapons/")


def git(*args, check=True, cwd=ROOT, env=None, inp=None):
    p = subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, env=env, input=inp,
                       encoding="utf-8", errors="replace")
    if check and p.returncode != 0:
        raise RuntimeError("git %s failed: %s" % (" ".join(args), p.stderr.strip()))
    return p


class Report:
    def __init__(self):
        self.rows = []          # (level, step, message)

    def add(self, level, step, msg):
        self.rows.append((level, step, msg))
        print(f"  {level:5} {step:8} {msg}", flush=True)

    @property
    def failed(self):
        return any(r[0] == "FAIL" for r in self.rows)


# ------------------------------------------------------------------ 1. merge
def merge_tree(base, head, rep):
    p = git("merge-tree", "--write-tree", "--name-only", "--no-messages", base, head, check=False)
    lines = p.stdout.strip().split("\n")
    if p.returncode == 1:
        rep.add("FAIL", "merge", "conflicts with %s in: %s" % (base[:7], ", ".join(lines[1:][:20])))
        return None
    if p.returncode != 0:
        raise RuntimeError("git merge-tree failed (needs git 2.38+): " + p.stderr.strip())
    tree = lines[0]
    behind = git("rev-list", "--count", f"{head}..{base}").stdout.strip()
    ahead = git("rev-list", "--count", f"{base}..{head}").stdout.strip()
    rep.add("PASS", "merge", f"merges cleanly ({ahead} commits to bring in, main has {behind} the branch lacks)")
    return tree


def checkout_tree(tree, dest, paths):
    """Write the given paths of a tree into dest using a private index (no worktree, no change to ours)."""
    env = dict(os.environ, GIT_INDEX_FILE=os.path.join(dest, ".premerge-index"))
    git("read-tree", tree, env=env)
    os.makedirs(os.path.join(dest, "src"), exist_ok=True)
    git("checkout-index", "--stdin", "-f", "--prefix=" + os.path.join(dest, "src") + os.sep, env=env,
        inp="\n".join(paths) + "\n")
    os.remove(os.path.join(dest, ".premerge-index"))
    return os.path.join(dest, "src")


# ------------------------------------------------------------------ 2. build
def untracked_defining(types):
    """Untracked files in this folder that declare one of the missing types (the 'only on my PC' case)."""
    hits = {}
    files = git("ls-files", "--others", "--exclude-standard", "--", "*.cs").stdout.split("\n")
    for f in filter(None, files):
        try:
            text = open(os.path.join(ROOT, f), encoding="utf-8", errors="ignore").read()
        except OSError:
            continue
        for t in types:
            if re.search(r"\b(class|struct|enum|interface|record)\s+%s\b" % re.escape(t), text):
                hits.setdefault(t, []).append(f)
    return hits


def build(src, rep):
    if not shutil.which("dotnet"):
        rep.add("FAIL", "build", "dotnet not found (cloud: apt-get install -y dotnet-sdk-8.0)")
        return
    t0 = time.time()
    p = subprocess.run(["dotnet", "build", "NavalWargame.csproj", "-nologo", "-v", "q", "-clp:ErrorsOnly;NoSummary"],
                       cwd=src, capture_output=True, text=True, encoding="utf-8", errors="replace")
    out = (p.stdout + p.stderr).replace(src + os.sep, "").replace(src, "")
    errs = sorted(set(l.strip() for l in out.split("\n") if ": error " in l))
    if p.returncode == 0 and not errs:
        rep.add("PASS", "build", f"merged tree compiles from committed files only ({time.time() - t0:.0f} s)")
        return
    missing = sorted(set(re.findall(r"error CS0(?:246|103|234): [^']*'(\w+)'", out)))
    msg = f"{len(errs)} compile errors in the merged tree: " + " | ".join(errs[:8])
    rep.add("FAIL", "build", msg if errs else "dotnet build failed: " + out.strip()[-800:])
    if missing:
        local = untracked_defining(missing)
        for t, fs in local.items():
            rep.add("FAIL", "build", f"'{t}' exists only in this folder, uncommitted: {', '.join(fs)} (commit it)")


# ------------------------------------------------------------------ 3. refs
RES_RE = re.compile(r"res://[^\s\"'`<>(){}\[\],;|*]+")


def clean_ref(r):
    r = r.rstrip(".:`'")
    if any(c in r for c in "{}*$&") or r.startswith(("res://captures", "res://.godot")):
        return None
    if r in ("res://", "res:///"):
        return None
    return r


def added_refs(base, head, files):
    """res:// paths on lines the branch adds (code/resources), with file and line."""
    out = []
    p = git("diff", "-U0", "--no-color", f"{base}...{head}", "--", *files)
    cur = None
    for line in p.stdout.split("\n"):
        if line.startswith("+++ "):
            cur = line[6:] if line.startswith("+++ b/") else None
            continue
        if not line.startswith("+") or cur is None:
            continue
        body = line[1:].strip()
        if "premerge: optional" in body:       # path loaded only if present (ResourceLoader.Exists)
            continue
        if cur.endswith(".cs"):
            # code: only paths inside string literals count (not ones in comments or XML docs)
            if body.startswith(("//", "*", "/*")):
                continue
            body = " ".join(re.findall(r'"((?:[^"\\]|\\.)*)"', body))
        for m in RES_RE.findall(body):
            r = clean_ref(m)
            if r:
                out.append((r, cur))
    return out


def refs_check(base, head, tree, tree_files, changed, rep):
    tf = set(tree_files)
    dirs = set()
    for f in tree_files:
        parts = f.split("/")
        for i in range(1, len(parts)):
            dirs.add("/".join(parts[:i]))
    untracked = set(filter(None, git("ls-files", "--others", "--exclude-standard").stdout.split("\n")))

    def exists(path):
        return path in tf or path.rstrip("/") in dirs

    bad = []
    text_changed = [f for f in changed if f.endswith(REF_TEXT_EXT) and f in tf]
    for r, f in added_refs(base, head, text_changed):
        p = r[len("res://"):]
        if p and not exists(p):
            bad.append((r, f, p in untracked))
    # scenes/resources the branch touches must load completely, not only their new lines
    for f in [x for x in changed if x.endswith((".tscn", ".tres")) and x in tf]:
        text = git("show", f"{tree}:{f}").stdout
        for m in re.finditer(r'\[ext_resource[^\]]*path="(res://[^"]+)"', text):
            p = m.group(1)[len("res://"):]
            if not exists(p):
                bad.append((m.group(1), f, p in untracked))
    # glTF image and buffer files
    for f in [x for x in changed if x.endswith(".gltf") and x in tf]:
        try:
            j = json.loads(git("show", f"{tree}:{f}").stdout)
        except ValueError:
            rep.add("FAIL", "refs", f"{f} is not valid JSON")
            continue
        d = os.path.dirname(f)
        for item in j.get("images", []) + j.get("buffers", []):
            u = item.get("uri")
            if u and not u.startswith("data:"):
                p = os.path.normpath(os.path.join(d, u)).replace("\\", "/")
                if p not in tf:
                    bad.append((u, f, p in untracked))
    seen = set()
    for r, f, local in bad:
        if (r, f) in seen:
            continue
        seen.add((r, f))
        rep.add("FAIL", "refs", f"{f} refers to {r}, not in the merged tree"
                + (" (exists here uncommitted: commit it)" if local else ""))
    if not bad:
        rep.add("PASS", "refs", f"every res:// path the branch adds exists ({len(text_changed)} changed text files)")

    # new importable files need a committed .import, new scripts/shaders a .uid (else every PC import churns)
    added = set(filter(None, git("diff", "--name-only", "--diff-filter=A", f"{base}...{head}").stdout.split("\n")))
    # Godot skips any folder holding a .gdignore (and everything under it), so its files never get a .import
    ignored = [os.path.dirname(f) + "/" for f in tf if f.endswith("/.gdignore") or f == ".gdignore"]
    def gd_ignored(f):
        return any(f.startswith(d) for d in ignored)
    no_imp = [f for f in added if f.lower().endswith(IMPORTABLE) and f + ".import" not in tf and f in tf
              and not gd_ignored(f)]
    no_uid = [f for f in added if f.endswith(NEEDS_UID) and f + ".uid" not in tf and f in tf
              and not f.startswith("tools/")]
    if no_imp:
        rep.add("FAIL", "refs", f"{len(no_imp)} new files without .import: {', '.join(sorted(no_imp)[:8])} "
                "(import once with Godot, then python3 tools/godot_imports.py fix <dir>, commit the .import)")
    if no_uid:
        rep.add("FAIL", "refs", f"{len(no_uid)} new scripts/shaders without .uid: {', '.join(sorted(no_uid)[:8])} "
                "(open/import once with Godot and commit the .uid files)")
    if not no_imp and not no_uid:
        rep.add("PASS", "refs", f"{len(added)} added files all carry their .import/.uid")


# ------------------------------------------------------------------ 4. imports
def imports_check(src, rep):
    script = os.path.join(src, "tools", "godot_imports.py")
    if not os.path.exists(script):            # older trees: use this folder's copy, rooted at the temp tree
        os.makedirs(os.path.dirname(script), exist_ok=True)
        shutil.copy(os.path.join(ROOT, "tools", "godot_imports.py"), script)
    p = subprocess.run([sys.executable, script, "check", src],
                       cwd=src, capture_output=True, text=True)
    lines = [l for l in p.stdout.strip().split("\n") if l]
    if p.returncode == 0:
        rep.add("PASS", "imports", lines[-1] if lines else "ok")
    else:
        rep.add("FAIL", "imports", f"{lines[-1] if lines else p.stderr.strip()[-300:]}: "
                + ", ".join(l for l in lines[:-1][:10]) + " (python3 tools/godot_imports.py fix <paths>)")


# ------------------------------------------------------------------ 5. assets
def models_for(changed, tree_files):
    """Models whose own folder the branch touched (the gltf, its bin, textures or .import files)."""
    models = [f for f in tree_files if f.endswith(MODEL_EXT) and f.startswith("assets/")]
    out = set()
    for m in models:
        d = os.path.dirname(m) + "/"
        if any(c == m or (c.startswith(d) and not c.endswith(MODEL_EXT)) for c in changed):
            out.add(m)
    return sorted(out)


def load_baseline():
    if os.path.exists(BASELINE):
        with open(BASELINE, encoding="utf-8") as f:
            return json.load(f)
    return {}


def assets_check(src, models, rep, write_baseline):
    import gltf_checks
    base = load_baseline()
    new_base = dict(base)
    t0 = time.time()
    for m in models:
        try:
            res = gltf_checks.check_model(os.path.join(src, m), rel=m)
        except Exception as e:   # a broken file is a failure, not a crash
            rep.add("FAIL", "assets", f"{m}: could not read ({e})")
            continue
        known = base.get(m, {})
        sums = {}
        for lvl, chk, msg, metric in res:
            if lvl == "FAIL":
                sums[chk] = sums.get(chk, 0) + (1 if metric is None else metric)
        cur = {}
        for lvl, chk, msg, metric in res:
            if lvl == "FAIL":
                cur[chk] = sums[chk]
                if chk in known and sums[chk] <= known[chk] * 1.02 + 1e-9:   # 2% slack for float noise on rebuilds
                    lvl = "KNOWN"
                    msg += f" [on main before; baseline {known[chk]}]"
            if lvl != "PASS":
                rep.add(lvl, "assets", f"{m}: {chk}: {msg}")
        better = [c for c in known if cur.get(c, 0) < known[c] - 1e-9]
        if better:
            rep.add("INFO", "assets", f"{m}: better than baseline in {', '.join(better)} "
                    "(run with --write-baseline after merge to lock it in)")
        n_pass = sum(1 for r in res if r[0] == "PASS")
        rep.add("PASS" if not any(r[0] == "FAIL" for r in res) else "INFO", "assets",
                f"{m}: {n_pass}/{len(res)} checks pass")
        if cur:
            new_base[m] = cur
        else:
            new_base.pop(m, None)
    if models:
        rep.add("INFO", "assets", f"{len(models)} models checked in {time.time() - t0:.0f} s")
    else:
        rep.add("PASS", "assets", "no models touched")
    if write_baseline:
        with open(BASELINE, "w", encoding="utf-8", newline="\n") as f:
            json.dump(dict(sorted(new_base.items())), f, indent=1, sort_keys=True)
            f.write("\n")
        print(f"baseline written: {os.path.relpath(BASELINE, ROOT)} ({len(new_base)} models with known issues)")


# ------------------------------------------------------------------ main
def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("branch", nargs="?", default="HEAD")
    ap.add_argument("--base", default="origin/main")
    ap.add_argument("--no-fetch", action="store_true")
    ap.add_argument("--no-build", action="store_true", help="skip dotnet build (asset-only quick look)")
    ap.add_argument("--assets", nargs="*", default=["changed"],
                    help="changed (default) | all | none | model paths")
    ap.add_argument("--report", help="also write the result as markdown to this file")
    ap.add_argument("--write-baseline", action="store_true",
                    help="record the current asset failures as known (only with Takeru's OK, or after a fix)")
    ap.add_argument("--keep", action="store_true", help="keep the temp folder")
    a = ap.parse_args()

    rep = Report()
    t0 = time.time()
    if not a.no_fetch and a.base.startswith("origin/"):
        git("fetch", "-q", "origin", a.base.split("/", 1)[1], check=False)
    head = git("rev-parse", "--verify", a.branch + "^{commit}").stdout.strip()
    base = git("rev-parse", "--verify", a.base + "^{commit}").stdout.strip()
    name = git("rev-parse", "--abbrev-ref", a.branch, check=False).stdout.strip() or a.branch
    print(f"Pre-merge check: {name} ({head[:7]}) into {a.base} ({base[:7]})")

    if a.branch == "HEAD":
        dirty = [l for l in git("status", "--porcelain", "--untracked-files=no").stdout.split("\n") if l.strip()]
        if dirty:
            rep.add("WARN", "folder", f"{len(dirty)} uncommitted changes in this folder are NOT part of the check: "
                    + ", ".join(l[3:] for l in dirty[:6]))

    tree = merge_tree(base, head, rep)
    if tree is None:
        return finish(rep, a, t0)
    tree_files = git("ls-tree", "-r", "--name-only", tree).stdout.split("\n")
    tree_files = [f for f in tree_files if f]
    changed = [f for f in git("diff", "--name-only", f"{base}...{head}").stdout.split("\n") if f]

    if a.assets == ["all"]:
        models = sorted(f for f in tree_files if f.endswith(MODEL_EXT) and f.startswith("assets/"))
    elif a.assets == ["none"]:
        models = []
    elif a.assets == ["changed"]:
        models = models_for(changed, tree_files)
    else:
        models = [m.replace("\\", "/") for m in a.assets]

    tmp = tempfile.mkdtemp(prefix="premerge-")
    try:
        want = [f for f in tree_files if f.endswith(CODE_EXT) and not f.startswith(("assets/", "captures/"))
                or f.endswith((".import", ".uid")) or f in ("project.godot", "tools/godot_imports.py")
                or f.startswith(("tools/GameMcp/", "tools/BlenderMcp/"))]
        for m in models:
            d = os.path.dirname(m) + "/"
            want += [f for f in tree_files if f.startswith(d)]
        src = checkout_tree(tree, tmp, sorted(set(want)))
        if a.no_build:
            rep.add("WARN", "build", "skipped (--no-build): not a merge gate result")
        else:
            build(src, rep)
        refs_check(base, head, tree, tree_files, changed, rep)
        imports_check(src, rep)
        assets_check(src, models, rep, a.write_baseline)
    finally:
        if a.keep:
            print("temp folder kept:", tmp)
        else:
            shutil.rmtree(tmp, ignore_errors=True)

    visual = [f for f in changed if f.startswith(VISUAL_DIRS) and not f.endswith((".md", ".json"))]
    if visual:
        rep.add("TODO", "pc-steps", "PC only, before Takeru's merge: FPS check in a release build (rule 10)"
                + (" and an in-game look through game_ship_review (rule 16)" if models else "")
                + f" - {len(visual)} visual files changed")
    return finish(rep, a, t0)


def finish(rep, a, t0):
    verdict = "FAIL" if rep.failed else "PASS"
    counts = {}
    for lvl, _, _ in rep.rows:
        counts[lvl] = counts.get(lvl, 0) + 1
    summary = ", ".join(f"{v} {k}" for k, v in sorted(counts.items()))
    print(f"\nRESULT {verdict} ({summary}; {time.time() - t0:.0f} s)")
    if a.report:
        with open(a.report, "w", encoding="utf-8", newline="\n") as f:
            f.write(f"# Pre-merge check: {verdict}\n\n| Level | Step | Detail |\n|---|---|---|\n")
            for lvl, step, msg in rep.rows:
                f.write(f"| {lvl} | {step} | {msg.replace('|', '/')} |\n")
    return 1 if rep.failed else 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except RuntimeError as e:
        print("could not run:", e)
        sys.exit(2)
