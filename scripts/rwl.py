#!/usr/bin/env python3
"""rwl.py: talk to a running RimWorldLLM game over its local bridge, without the keyboard.

  rwl.py say "build more beds"            a player line to the narrator
  rwl.py say "@Ana how are you?"          a player line to a colonist
  rwl.py say "..." --wait 90              then print what the game answers for up to 90 s
  rwl.py chat [--last 20]                 the recent chat
  rwl.py turns [--last 3] [--full]        the narrator's last turns from narrator-turns.jsonl (--full: the whole prompt it read)
  rwl.py control --play on --speed 3      turn the narrator on, set the speed (also --pause on|off)
  rwl.py control --play on --stress on    stress play: narrator only, dev mode, top speed, the narrator holds the game
  rwl.py goals                            the narrator's board: charter, lessons, goals, plan, chronicle
  rwl.py digest                           the colony digest as JSON
  rwl.py get /path                        any GET route

The bridge is found through bridge.json in RimWorld's config folder (or --bridge FILE)."""
import argparse, json, os, sys, time, uuid, urllib.request, urllib.error, glob


def config_dirs():
    h = os.path.expanduser("~")
    return [os.path.join(h, "Library/Application Support/RimWorld/Config"),
            os.path.join(h, ".config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Config"),
            os.path.join(h, "AppData/LocalLow/Ludeon Studios/RimWorld by Ludeon Studios/Config")]


def find_bridge(path):
    if path:
        return path
    for d in config_dirs():
        p = os.path.join(d, "RimWorldLLM", "bridge.json")
        if os.path.exists(p):
            return p
    sys.exit("bridge.json not found: is RimWorld running with the mod? (or pass --bridge FILE)")


class Bridge:
    def __init__(self, path):
        self.path = find_bridge(path)
        b = json.load(open(self.path))
        self.base = "http://%s:%s" % (b.get("bind") or "127.0.0.1", b["port"])
        self.token = b.get("token", "")

    def call(self, method, route, body=None):
        data = None
        if body is not None:
            body = dict(body, op_id=str(uuid.uuid4()))
            data = json.dumps(body).encode()
        req = urllib.request.Request(self.base + route, data=data, method=method,
                                     headers={"Authorization": "Bearer " + self.token, "Content-Type": "application/json"})
        try:
            raw = urllib.request.urlopen(req, timeout=30).read()
        except urllib.error.HTTPError as e:
            raw = e.read()
        except urllib.error.URLError as e:
            sys.exit("the bridge at %s did not answer: %s" % (self.base, e.reason))
        o = json.loads(raw)
        if isinstance(o, dict) and o.get("ok") is False:
            sys.exit("refused: " + json.dumps(o.get("error") or o))
        return o.get("data", o) if isinstance(o, dict) else o


def show(e):
    who = e.get("who", "?")
    name = e.get("name") or ""
    tag = who + (" " + name if name else "")
    print("[%s] %s: %s" % (e.get("seq"), tag, e.get("text", "")))


def turns_file(b, given):
    if given:
        return given
    c = b.call("GET", "/config")
    for k in ("data_dir", "agent_data_dir"):
        if isinstance(c, dict) and c.get(k):
            return os.path.join(c[k], "narrator-turns.jsonl")
    h = os.path.expanduser("~")
    hits = [p for p in (os.path.join(h, ".local/share/rimworldllm-agent", "narrator-turns.jsonl"),
                        os.path.join(h, "Library/Application Support/rimworldllm-agent", "narrator-turns.jsonl"),
                        os.path.join(os.environ.get("LOCALAPPDATA", h), "rimworldllm-agent", "narrator-turns.jsonl")) if os.path.exists(p)]
    if not hits:
        sys.exit("narrator-turns.jsonl not found (pass --file); it is written to the mind's data folder after the narrator's first turn")
    return max(hits, key=os.path.getmtime)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--bridge")
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("say"); s.add_argument("text"); s.add_argument("--wait", type=float, default=0)
    s = sub.add_parser("chat"); s.add_argument("--last", type=int, default=20)
    s = sub.add_parser("turns"); s.add_argument("--last", type=int, default=3); s.add_argument("--full", action="store_true"); s.add_argument("--file")
    sub.add_parser("goals"); sub.add_parser("digest")
    s = sub.add_parser("control", help="narrator switch, speed, pause")
    s.add_argument("--play", choices=["on", "off"]); s.add_argument("--speed", type=int); s.add_argument("--pause", choices=["on", "off"])
    s.add_argument("--stress", choices=["on", "off"]); s.add_argument("--save", help="save the game under this name (a fixed start for test runs)")
    s = sub.add_parser("get"); s.add_argument("route")
    s = sub.add_parser("load", help="load a save by name (a fixed start for test runs)"); s.add_argument("name")
    a = ap.parse_args()
    b = Bridge(a.bridge)

    if a.cmd == "say":
        r = b.call("POST", "/chat/player", {"text": a.text})
        seq = r.get("seq", 0)
        print("sent (seq %s)" % seq)
        end = time.time() + a.wait
        while time.time() < end:
            time.sleep(2)
            got = b.call("GET", "/chat?since=%s" % seq)
            for e in got.get("entries", []):
                show(e)
            seq = got.get("next_seq", seq)
    elif a.cmd == "chat":
        for e in b.call("GET", "/chat?since=0").get("entries", [])[-a.last:]:
            show(e)
    elif a.cmd == "goals":
        g = b.call("GET", "/goals")
        print("CHARTER:", g.get("charter") or "(default)")
        print("PLAN:", g.get("plan") or "(none)")
        for k in ("orders", "lessons", "goals"):
            for x in g.get(k, []):
                print("%s %s: %s" % (k[:-1].upper(), x.get("id"), x.get("text")) + (" [%s]" % x["status"] if "status" in x else ""))
        for x in g.get("log", []):
            print("LOG t%s: %s" % (x.get("tick"), x.get("text")))
    elif a.cmd == "control":
        body = {}
        if a.play: body["playing"] = a.play == "on"
        if a.speed: body["speed"] = a.speed
        if a.pause: body["pause"] = a.pause == "on"
        if a.stress: body["stress"] = a.stress == "on"
        if a.save: body["save"] = a.save
        print(json.dumps(b.call("POST", "/test/control", body)))
    elif a.cmd == "digest":
        print(json.dumps(b.call("GET", "/digest"), indent=1))
    elif a.cmd == "load":
        print(json.dumps(b.call("POST", "/test/load", {"name": a.name})))
    elif a.cmd == "get":
        print(json.dumps(b.call("GET", a.route), indent=1))
    elif a.cmd == "turns":
        lines = open(turns_file(b, a.file), encoding="utf-8").read().splitlines()[-a.last:]
        for ln in lines:
            t = json.loads(ln)
            print("=" * 100)
            print("%s  woke: %s  game %s  outcome %s (%s)  %ss  steps %s  history %s turns  prompt %s+%s chars" % (
                t.get("ts"), t.get("reason"), t.get("game"), t.get("outcome"), t.get("reason_ended"), t.get("elapsed_s"),
                t.get("steps"), t.get("history_turns"), t.get("system_chars"), t.get("user_chars")))
            for c in t.get("chat", []):
                print("  PLAYER:", c)
            for e in t.get("events", []):
                print("  EVENT:", e)
            if t.get("review"):
                print("  REVIEW already:", t["review"].get("already")); print("  REVIEW now:    ", t["review"].get("now"))
            for ex in t.get("executed", []):
                print("  CALL %s %s\n     -> %s" % (ex[0], json.dumps(ex[1]), str(ex[2])[:300]))
            for f in t.get("failures", []):
                print("  REJECTED:", f)
            for r in t.get("refused", []):
                print("  REFUSED:", r)
            for e in t.get("board_edits", []):
                print("  BOARD:", e)
            if t.get("check_back_hours"):
                print("  CHECK BACK in %s h" % t["check_back_hours"])
            if t.get("line"):
                print("  SAID:", t["line"])
            if t.get("error"):
                print("  ERROR:", t["error"])
            if a.full and t.get("user"):
                print("-" * 40 + " what it read " + "-" * 40); print(t["user"])


if __name__ == "__main__":
    main()
