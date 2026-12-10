#!/usr/bin/env python3
"""End-to-end check of the game bridge: starts GameMcp over stdio like Claude Code does, launches the game,
then exercises the tools. Usage (from the repo root, after dotnet build):

    GODOT_EXE=/path/to/godot python3 -I tools/GameMcp/test_bridge.py [game args...]

Prints each tool's text answer (images are saved next to the PNG as <name>.returned.jpg for a look)."""
import base64, json, os, subprocess, sys, time

root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
dll = os.path.join(root, "tools", "GameMcp", "bin", "GameMcp.dll")
p = subprocess.Popen(["dotnet", dll], stdin=subprocess.PIPE, stdout=subprocess.PIPE, cwd=root, text=True, bufsize=1)
_id = 0


def rpc(method, params=None):
    global _id
    _id += 1
    p.stdin.write(json.dumps({"jsonrpc": "2.0", "id": _id, "method": method, "params": params or {}}) + "\n")
    p.stdin.flush()
    while True:
        line = p.stdout.readline()
        if not line:
            raise SystemExit("bridge closed stdout")
        msg = json.loads(line)  # any non-JSON line here would mean the game wrote into the MCP pipe
        if msg.get("id") == _id:
            return msg


def call(tool, **args):
    t = time.time()
    r = rpc("tools/call", {"name": tool, "arguments": args})["result"]
    texts = [c["text"] for c in r["content"] if c["type"] == "text"]
    imgs = [c for c in r["content"] if c["type"] == "image"]
    print(f"--- {tool} {json.dumps(args)} ({time.time() - t:.1f} s){' ERROR' if r.get('isError') else ''}")
    print("\n".join(texts)[:1500])
    for c in imgs:
        data = base64.b64decode(c["data"])
        out = f"/tmp/game_mcp_{args.get('name', 'shot')}.returned.jpg"
        open(out, "wb").write(data)
        print(f"[image {c['mimeType']} {len(data)} bytes -> {out}]")
    return r


rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}})
p.stdin.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"}) + "\n")
print("tools:", [t["name"] for t in rpc("tools/list")["result"]["tools"]])

game_args = " ".join(sys.argv[1:]) or "--sandbox"
r = call("game_launch", args=game_args, tag="bridgetest", timeout_sec=180)
if r.get("isError"):
    call("game_log", lines=40)
    raise SystemExit(1)
call("game_ships")
call("game_camera")
ships = json.loads(call("game_ships")["content"][0]["text"].rsplit("\n(time-out", 1)[0])
if ships:
    call("game_camera", ship=ships[0]["name"], bearing=135, distance=220, pitch=-20)
call("game_screenshot", name="bt_a_ship", folder="bridgetest", hide_ui=True, max_width=640)
call("game_camera", focus=[0, 0, 0], **{"from": [300, 200, 300]})
call("game_screenshot", name="bt_b_from", folder="bridgetest", max_width=640)
call("game_get", path=f"ship:{ships[0]['name']}" if ships else "/root", props=["Speed", "HeadingDeg", "global_position", "DisplayName"])
call("game_settings_find", query="spread", max=3)
call("game_time_scale", value=0.5)
call("game_time_scale", value=1)
call("game_key", key="M")
call("game_wait", seconds=3)
call("game_status")
call("game_tree", path="/root", depth=1)
call("game_stop")
call("game_status")
p.stdin.close()
p.wait(10)
print("bridge exit", p.returncode)
