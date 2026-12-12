# Checks that cartel goons Siesta paused in the deep tier stay visible and keep their schedule paused once they are
# set on the player. The slot must run a save with a Debug build of Siesta (session.ps1 -Build _wt-Siesta-...).
#
#     python -I tests/goon_wake_check.py --slot mptest2            # the fixed wake, every check must pass
#     python -I tests/goon_wake_check.py --slot mptest2 --old      # the wake of 1.3.3, reproduces the bug
#
# 1. "siesta ambush 2 12 0": two goons spawn 12 m behind the player without a target and walk their exit event.
# 2. "siesta deep" pins them in the deep tier (Siesta pauses their schedule), then "siesta goonattack" sets them on
#    the player and "siesta auto" lets the normal loop wake them (they stand inside the cosmetic distance).
# 3. "siesta goons" every 2 s for 30 s. A goon whose combat behaviour runs must stay visible and must not have its
#    schedule enabled (the schedule walks it into the exit building, where the game hides it).
# 4. Pooled goons (hidden by the game) stay out of the deep tier.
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

LINE = re.compile(r"goons: #(?P<id>-?\d+) spawned=(?P<spawned>\w+) visible=(?P<visible>\w+) inBuilding=(?P<inb>\w+) "
                  r"dist=(?P<dist>\d+) schedule=(?P<sched>\w+) action=(?P<action>\S+) behaviour=(?P<beh>.*?) \| (?P<lod>.*)$")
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


def goons(game):
    out = {}
    for line in siesta(game, "goons"):
        m = LINE.search(line)
        if m:
            out[m.group("id")] = m.groupdict()
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=None)
    ap.add_argument("--old", action="store_true", help="use the wake of 1.3.3 (reproduces the bug)")
    a = ap.parse_args()
    game = s1.Game(a.slot)

    print("  " + " ".join(siesta(game, "oldwake " + ("on" if a.old else "off"))), flush=True)
    print("  " + " ".join(siesta(game, "ambush 2 12 0")), flush=True)
    time.sleep(2)
    siesta(game, "deep")
    deep = {}
    deadline = time.time() + 15
    while time.time() < deadline:
        deep = {k: v for k, v in goons(game).items() if v["spawned"] == "True" and " schedOff=True" in v["lod"]}
        if len(deep) >= 2:
            break
        time.sleep(1)
    for v in deep.values():
        print("  deep #%s schedule=%s action=%s | %s" % (v["id"], v["sched"], v["action"], v["lod"]), flush=True)
    check("spawned goons reach the deep tier with their schedule paused by Siesta", deep, "%d goon(s)" % len(deep))

    print("  " + " ".join(siesta(game, "goonattack")), flush=True)
    siesta(game, "auto")

    attacked = set()
    ghosts, sched_on = [], []
    end = time.time() + 30
    last = {}
    while time.time() < end:
        last = goons(game)
        for v in last.values():
            fighting = "combat" in v["beh"].lower()
            if fighting:
                attacked.add(v["id"])
            if v["id"] in attacked and fighting and v["visible"] == "False":
                ghosts.append("#%s dist=%s inBuilding=%s spawned=%s action=%s" % (v["id"], v["dist"], v["inb"], v["spawned"], v["action"]))
            if fighting and v["sched"] == "True":
                sched_on.append("#%s action=%s" % (v["id"], v["action"]))
        time.sleep(2)
    for k in sorted(attacked):
        v = last.get(k)
        if v:
            print("  end #%s spawned=%s visible=%s inBuilding=%s schedule=%s behaviour=%s | %s"
                  % (k, v["spawned"], v["visible"], v["inb"], v["sched"], v["beh"], v["lod"]), flush=True)

    check("the goons attack the player", attacked, "%d goon(s) in combat" % len(attacked))
    check("attacking goons stay visible", not ghosts, "; ".join(sorted(set(ghosts))) or "no invisible attacker")
    check("attacking goons keep their schedule paused", not sched_on, "; ".join(sorted(set(sched_on))) or "schedule off in every sample")

    pooled = [v for v in last.values() if v["spawned"] == "False" and v["id"] not in attacked]
    pooled_deep = [v for v in pooled if " deep=True" in v["lod"]]
    if not a.old:
        check("pooled goons stay out of the deep tier", not pooled_deep,
              "%d deep of %d pooled" % (len(pooled_deep), len(pooled)))

    failed = [r for r in results if not r["ok"]]
    print("RESULT " + json.dumps({"mode": "old" if a.old else "fixed", "passed": len(results) - len(failed), "failed": len(failed)}))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
