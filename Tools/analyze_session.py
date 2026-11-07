#!/usr/bin/env python
"""Summarise an anTruck session log (SessionLog.cs, *.jsonl).

Usage: python Tools/analyze_session.py <file.jsonl> [--base-zone 80] [--near-zone 400]
The files live in %USERPROFILE%/AppData/LocalLow/<company>/anTruck/sessions/.
"""
import json
import sys
from collections import Counter, defaultdict


def zone(d, base_zone, near_zone):
    return "base" if d < base_zone else "near" if d < near_zone else "far"


def pct(a, b):
    return f"{100.0 * a / b:.0f}%" if b else "-"


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    opts = dict(zip(sys.argv[1:], sys.argv[2:]))
    base_zone = float(opts.get("--base-zone", 80))
    near_zone = float(opts.get("--near-zone", 400))
    if not args:
        print(__doc__)
        return
    ev = []
    with open(args[0], encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if line:
                try:
                    ev.append(json.loads(line))
                except ValueError:
                    pass
    snaps = [e for e in ev if e["e"] == "snap"]
    kills = [e for e in ev if e["e"] == "kill"]
    picks = [e for e in ev if e["e"] == "pickup"]
    hills = [e for e in ev if e["e"] == "hill"]
    waves = [e for e in ev if e["e"] == "wave"]
    deaths = [e for e in ev if e["e"] == "death"]
    unloads = [e for e in ev if e["e"] == "unload"]
    dur = max([e.get("t", 0) for e in ev] + [1])
    mins = dur / 60.0
    print(f"== {args[0]}\nlength {dur / 60:.1f} min of game time, {len(snaps)} snapshots, {len(kills)} kills, "
          f"{len(hills)} hills destroyed, {len(deaths)} deaths, {len(waves)} waves\n")

    # --- income by source and zone ---
    bio = defaultdict(float)
    xp = defaultdict(float)
    for p in picks:
        key = (p.get("src", "other"), zone(p["d"], base_zone, near_zone))
        (bio if p["kind"] == "bio" else xp)[key] += p["amount"]
    tb, tx = sum(bio.values()), sum(xp.values())
    print(f"INCOME  bio {tb:.0f} ({tb / mins:.1f}/min)   xp {tx:.0f} ({tx / mins:.1f}/min)")
    for name, d, tot in (("bio", bio, tb), ("xp", xp, tx)):
        for (src, z), v in sorted(d.items(), key=lambda kv: -kv[1]):
            print(f"  {name:3} {src:6} {z:5} {v:8.0f}  {pct(v, tot)}")
    zone_tot = Counter()
    for (src, z), v in bio.items():
        zone_tot[z] += v
    print("  bio by zone:", ", ".join(f"{z} {pct(zone_tot[z], tb)}" for z in ("base", "near", "far")))

    # --- kills ---
    print(f"\nKILLS  {len(kills)} ({len(kills) / mins:.1f}/min)")
    by_zone = Counter(zone(k["d"], base_zone, near_zone) for k in kills)
    mine = sum(1 for k in kills if k.get("mine"))
    print("  by zone:", ", ".join(f"{z} {by_zone[z]} ({pct(by_zone[z], len(kills))})" for z in ("base", "near", "far")))
    print(f"  by the player's truck {mine} ({pct(mine, len(kills))}), by others/towers/skills {len(kills) - mine}")
    base_world = sum(1 for k in kills if not k.get("mine") and zone(k["d"], base_zone, near_zone) == "base")
    print(f"  killed at the base by something other than the truck (towers): {base_world} ({pct(base_world, len(kills))})")
    roles = Counter(k["role"] for k in kills)
    print("  by role:", ", ".join(f"{r} {n}" for r, n in roles.most_common()))
    bk = sum(k["bio"] for k in kills)
    xk = sum(k["xp"] for k in kills)
    print(f"  loot dropped by kills: bio {bk:.0f} ({bk / max(1, len(kills)):.1f}/kill), xp {xk:.0f} ({xk / max(1, len(kills)):.1f}/kill)")
    for z in ("base", "near", "far"):
        ks = [k for k in kills if zone(k["d"], base_zone, near_zone) == z]
        if ks:
            print(f"    {z:5} {len(ks):5} kills, bio {sum(k['bio'] for k in ks):7.0f}, xp {sum(k['xp'] for k in ks):7.0f}")

    # --- where the player spends time ---
    if len(snaps) > 1:
        tz = Counter(zone(s["d"], base_zone, near_zone) for s in snaps)
        print("\nTIME  " + ", ".join(f"{z} {pct(tz[z], len(snaps))}" for z in ("base", "near", "far")))
        print("  avg speed %.1f m/s, avg fuel %.0f, max level %d" % (
            sum(s["spd"] for s in snaps) / len(snaps), sum(s["fuel"] for s in snaps) / len(snaps), max(s["level"] for s in snaps)))

    # --- progression per 10 minutes ---
    print("\nPROGRESS (per 10 min of game time)")
    print("  min  lvl  dps   press stress att/budget hills ants  kills  bioTot  xpTot")
    last = -1
    for s in snaps:
        m = int(s["t"] // 600)
        if m != last:
            last = m
            print(f"  {s['t'] / 60:4.0f} {s['level']:4} {s['dps']:5.0f} {s['press']:5.2f} {s['stress']:5.2f} "
                  f"{s['att']:4}/{s['budget']:<5.0f} {s['hills']:4} {s['ants']:5} {s['kills']:6} {s['bioTot']:7} {s['xpTot']:6}")

    # --- waves and deaths ---
    if waves:
        print("\nWAVES")
        for w in waves:
            print(f"  t={w['t'] / 60:6.1f} min  size {w['size']:4}  {w['outcome']}")
    if deaths:
        print("\nDEATHS")
        for d in deaths:
            print(f"  t={d['t'] / 60:6.1f} min  at distance {d['d']:.0f} m from the base")
    if unloads:
        print(f"\nUNLOADS  {len(unloads)} visits, {sum(u['amount'] for u in unloads)} bio brought to the base")


if __name__ == "__main__":
    main()
