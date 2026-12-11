#!/usr/bin/env python3
"""End-to-end check of the Blender bridge: starts BlenderMcp over stdio like Claude Code does, launches Blender in the
background and exercises the tools (exec, scene, save/open, run_script, render, a ship build job, stop). Usage from the
repo root after `dotnet build`:

    BLENDER_EXE=/path/to/blender python3 -I tools/BlenderMcp/test_bridge.py [ship]

In a cloud session without a Blender binary, BLENDER_EXE can be a wrapper that runs tools/blender/bpy_cli.py.
Returned images are written to /tmp/blender_mcp_<name>.jpg for a look."""
import base64, json, os, socket, subprocess, sys, time

root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
dll = os.path.join(root, "tools", "BlenderMcp", "bin", "BlenderMcp.dll")
p = subprocess.Popen(["dotnet", dll], stdin=subprocess.PIPE, stdout=subprocess.PIPE, cwd=root, text=True, bufsize=1)
_id = 0
fails = []


def rpc(method, params=None):
    global _id
    _id += 1
    p.stdin.write(json.dumps({"jsonrpc": "2.0", "id": _id, "method": method, "params": params or {}}) + "\n")
    p.stdin.flush()
    while True:
        line = p.stdout.readline()
        if not line:
            raise SystemExit("bridge closed stdout")
        msg = json.loads(line)  # any non-JSON line here would mean Blender wrote into the MCP pipe
        if msg.get("id") == _id:
            return msg


def call(tool, expect_error=False, **args):
    t = time.time()
    r = rpc("tools/call", {"name": tool, "arguments": args})["result"]
    texts = "\n".join(c["text"] for c in r["content"] if c["type"] == "text")
    print(f"--- {tool} {json.dumps(args)[:160]} ({time.time() - t:.1f} s){' ERROR' if r.get('isError') else ''}")
    print(texts[:1500])
    for c in r["content"]:
        if c["type"] == "image":
            out = f"/tmp/blender_mcp_{args.get('name', 'shot')}.jpg"
            open(out, "wb").write(base64.b64decode(c["data"]))
            print("image ->", out)
    if bool(r.get("isError")) != expect_error:
        fails.append(tool)
    return texts


rpc("initialize", {"protocolVersion": "2025-06-18"})
tools = [t["name"] for t in rpc("tools/list")["result"]["tools"]]
print("tools:", tools)
call("blender_exec", expect_error=True, code="1")          # not running yet
txt = call("blender_launch", background=True, tag="selftest", idle_timeout_min=5)
call("blender_status")
call("blender_exec", code="import bpy\nfor o in list(bpy.data.objects): bpy.data.objects.remove(o)\n"
     "bpy.ops.mesh.primitive_monkey_add(location=(0,0,1))\nx = 41\nprint('made', bpy.context.object.name)\nresult = len(bpy.data.objects)")
call("blender_exec", code="result = x + 1")                # namespace persists
call("blender_exec", expect_error=True, code="raise ValueError('expected test error')")
call("blender_scene", filter="Suz*")
call("blender_save", path="captures/blender/selftest/t.blend", copy=False)
call("blender_open", path="captures/blender/selftest/t.blend")
call("blender_open", expect_error=True, path="../outside.blend")
call("blender_render", name="cyc", folder="selftest", engine="CYCLES", samples=4, resolution="320x180", bearing=90, pitch=-15)
call("blender_screenshot", expect_error=True, name="nowindow")
call("blender_run_script", path="tools/blender/mcp/selftest_script.py", args=["a", "b"])

# a raw connection without the token must get no answer
log = call("blender_log", lines=200, grep="listening")
port = int(log.split("127.0.0.1:")[1].split()[0])
s = socket.create_connection(("127.0.0.1", port)); s.sendall(b'{"tool":"status","token":"wrong"}\n'); s.settimeout(3)
try:
    got = s.recv(100)
except socket.timeout:
    got = b"(timeout)"
print("wrong token answer:", got)
if got not in (b"", b"(timeout)"):
    fails.append("token")

# textured preview: the exported glTF in a fresh scene, auto lighting and fitted framing (side and quarter)
call("blender_open", path="assets/ships/militia/militia.gltf")
call("blender_render", name="gltf090", folder="selftest", engine="CYCLES", samples="8", resolution="800x450", bearing=90, pitch=-8)
call("blender_render", name="gltf135", folder="selftest", engine="CYCLES", samples=8, resolution="800x450", bearing=135, pitch=-20)

if len(sys.argv) > 1:
    call("blender_build", ship=sys.argv[1], ao_size=256, ao_samples=4, wait_sec=5)
    call("blender_job", wait_sec=600)
call("blender_stop")
p.stdin.close(); p.wait(30)
print("FAILED:" if fails else "ALL OK", fails)
sys.exit(1 if fails else 0)
