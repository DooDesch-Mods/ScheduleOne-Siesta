# Checks that Siesta's on-screen guard looks through the player's camera, also when another mod adds a camera
# tagged MainCamera (a minimap camera above the player). The slot must run a save with a Debug build of Siesta.
#
#     python -I tests/camera_guard_check.py --slot mptest2            # the fixed guard, every check must pass
#     python -I tests/camera_guard_check.py --slot mptest2 --old      # Camera.main as in 1.3.3, reproduces the bug
#
# 1. Noon, the player stands in town and turns until NPCs stand 45-85 m away inside the player's view.
# 2. "siesta fakecam on" adds a top-down camera tagged MainCamera, as a minimap mod does.
# 3. After a few seconds of normal LOD work, "siesta inview" counts the NPCs in view that Siesta keeps hidden,
#    and "siesta status" counts the culled ones: a top-down camera puts the whole town in its cone, so the old
#    lookup culls next to nothing.
#    Every one of them is on the player's screen, so the count must be 0.
# Prints PASS or FAIL per check, ends with "RESULT {json}" and exits 1 when any check fails.
import argparse
import json
import os
import re
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "Workspace", "tools", "bridge"))
import s1  # noqa: E402

STAND = (58.0, 1.0, 18.0)   # in front of the town hall
INVIEW = re.compile(r"inview: (\d+) NPC\(s\) 45-85 m in view, (\d+) hidden by Siesta(.*)")
results = []


def check(name, ok, detail=""):
    results.append({"check": name, "ok": bool(ok), "detail": detail})
    print("%s %s%s" % ("PASS" if ok else "FAIL", name, " - " + detail if detail else ""), flush=True)


def strings(node):
    if isinstance(node, str):
        return [node]
    if isinstance(node, list):
        return [s for x in node for s in strings(x)]
    if isinstance(node, dict):
        return [s for x in node.values() for s in strings(x)]
    return []


def siesta(game, sub):
    answer = game.run("siesta " + sub, settle_ms=800)
    return [s.split("[siesta] ", 1)[1] for s in strings(answer.get("result", answer)) if "[siesta] " in s]


def inview(game):
    for line in siesta(game, "inview"):
        m = INVIEW.search(line)
        if m:
            return int(m.group(1)), int(m.group(2)), m.group(3).strip()
    return 0, 0, "no inview line"


def tiers(game):
    for line in siesta(game, "status"):
        m = re.search(r"full=(\d+) cosmetic=(\d+) deep=(\d+)", line)
        if m:
            return {"full": int(m.group(1)), "cosmetic": int(m.group(2)), "deep": int(m.group(3))}
    return {}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=None)
    ap.add_argument("--old", action="store_true", help="use Camera.main as 1.3.3 does (reproduces the bug)")
    a = ap.parse_args()
    game = s1.Game(a.slot)

    game.world("set_time", {"time": "1200"})
    siesta(game, "auto")
    print("  " + " ".join(siesta(game, "oldcam " + ("on" if a.old else "off"))), flush=True)

    best = None
    for yaw in range(0, 360, 45):
        game.world("teleport", {"x": STAND[0], "y": STAND[1], "z": STAND[2], "yaw": yaw}, 8000)
        time.sleep(3)
        seen, hidden, names = inview(game)
        print("  yaw %d: %d in view, %d hidden" % (yaw, seen, hidden), flush=True)
        if best is None or seen > best[1]:
            best = (yaw, seen)
    yaw = best[0]
    game.world("teleport", {"x": STAND[0], "y": STAND[1], "z": STAND[2], "yaw": yaw}, 8000)
    time.sleep(3)
    seen0, hidden0, names0 = inview(game)
    check("NPCs stand in view without the extra camera", seen0 > 0 and hidden0 == 0,
          "yaw %d: %d in view, %d hidden %s" % (yaw, seen0, hidden0, names0))

    before = tiers(game)
    print("  " + " ".join(siesta(game, "fakecam on")), flush=True)
    time.sleep(5)
    cam = " ".join(siesta(game, "cam"))
    print("  " + cam, flush=True)
    seen, hidden, names = inview(game)
    after = tiers(game)
    siesta(game, "fakecam off")
    print("  tiers before %s, with the minimap camera %s" % (before, after), flush=True)
    check("NPCs in view stay drawn with a minimap camera", seen > 0 and hidden == 0, "%d in view, %d hidden %s" % (seen, hidden, names))
    culled = after.get("cosmetic", 0) + after.get("deep", 0)
    if a.old:
        check("a minimap camera switches the culling off (old lookup)", culled < 5, "%d culled" % culled)
    else:
        check("the guard looks through the player camera", "guard='Camera'" in cam, cam)
        check("far NPCs out of view stay culled with a minimap camera", culled >= 20, "%d culled" % culled)

    failed = [r for r in results if not r["ok"]]
    print("RESULT " + json.dumps({"mode": "old" if a.old else "fixed", "passed": len(results) - len(failed), "failed": len(failed)}))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
