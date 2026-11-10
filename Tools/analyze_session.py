#!/usr/bin/env python
"""Summarise an anTruck session log (SessionLog.cs, *.jsonl).

Usage: python Tools/analyze_session.py <file.jsonl> [--base-zone 80] [--near-zone 400] [--svg map.svg]
The files live in SessionLogs/ next to the .exe.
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
    st = next((e for e in ev if e["e"] == "start"), {})
    if "save" in st:
        print(f"save {st['save']} (seed {st['seed']}, slot {st['slot']}), session starts at game time {st['gameTime'] / 60:.1f} min, v{st['version']}, {st['wall']}")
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
            extra = ""
            if "perf" in w:
                extra = (f"  left {w['left']:4} breached {w['breached']} dur {w['dur']:4}s  killed {w['killedFrac']:.2f} damage {w['damage']:.2f} "
                         f"ease {w['ease']:.2f} -> perf {w['perf']:.2f}: gap x{w['gapMul']:.2f} = {w['gap'] / 60:.1f} min, growth x{w['growth']:.2f}")
            print(f"  t={w['t'] / 60:6.1f} min  size {w['size']:4}  {w['outcome']}" + extra)
    musters = [e for e in ev if e["e"].startswith("muster_")]
    if musters:
        print("\nRAIDS (muster events)")
        for e in musters:
            extra = " ".join(f"{k}={v}" for k, v in e.items() if k not in ("e", "t"))
            print(f"  t={e['t'] / 60:6.1f} min  {e['e']:15} {extra}")
    dirs = [e for e in ev if e["e"] == "dir"]
    if dirs:
        print("\nDIRECTOR (every ~60 s: pressure terms, gate)")
        print("   min  press   dom  rate camp style  poi night kHeat hurt stress budget  out gate")
        last = -999
        for e in dirs:
            if e["t"] - last < 60: continue
            last = e["t"]
            print(f"  {e['t'] / 60:4.0f} {e['press']:6.2f} {e['dom']:5.2f} {e['rate']:5.2f} {e['camp']:4.2f} {e['style']:5.2f} {e['poi']:4.2f} "
                  f"{e['night']:5.2f} {e['killHeat']:5.0f} {e['hurt']:4.2f} {e['stress']:6.2f} {e['budget']:6.0f} {e['out']:4} {e['gate']}")
        print("  gate time share: " + ", ".join(f"{k} {v * 100 // len(dirs)}%" for k, v in Counter(e['gate'] for e in dirs).most_common()))
    if deaths:
        print("\nDEATHS")
        for d in deaths:
            print(f"  t={d['t'] / 60:6.1f} min  at distance {d['d']:.0f} m from the base")
    if unloads:
        print(f"\nUNLOADS  {len(unloads)} visits, {sum(u['amount'] for u in unloads)} bio brought to the base")
    # trips: a trip starts when the truck leaves the base zone and ends when it is back
    trips, cur = [], None
    for sn in snaps:
        out = sn["d"] >= base_zone
        if out and cur is None:
            cur = {"t0": sn["t"], "far": 0.0, "bio0": sn["bioTot"], "k0": sn["kills"], "xp0": sn["xpTot"]}
        if cur is not None:
            cur["far"] = max(cur["far"], sn["d"])
            if not out:
                cur.update(t1=sn["t"], bio=sn["bioTot"] - cur["bio0"], xp=sn["xpTot"] - cur["xp0"], k=sn["kills"] - cur["k0"])
                trips.append(cur)
                cur = None
    if trips:
        print("\nTRIPS (left the base zone and came back)")
        for tr in trips:
            print(f"  {tr['t0'] / 60:6.1f}-{tr['t1'] / 60:6.1f} min  {tr['t1'] - tr['t0']:5.0f} s  max {tr['far']:5.0f} m  kills {tr['k']:4}  bio {tr['bio']:5}  xp {tr['xp']:5}")
    if "--svg" in sys.argv:
        write_svg(opts.get("--svg", "session_map.svg"), ev, base_zone)


def write_svg(path, ev, base_zone):
    """Top-down map: truck path (blue -> red over time), kills (dots), hills (squares), deaths (X), base circle."""
    pts = [(e["x"], e["z"], e["t"]) for e in ev if e["e"] == "snap"]
    if not pts:
        return
    allp = [(x, z) for x, z, _ in pts] + [(e["x"], e["z"]) for e in ev if e["e"] in ("kill", "hill", "pickup", "death")]
    minx, maxx = min(p[0] for p in allp) - 60, max(p[0] for p in allp) + 60
    minz, maxz = min(p[1] for p in allp) - 60, max(p[1] for p in allp) + 60
    w, h = 1000.0, 1000.0 * (maxz - minz) / max(1.0, maxx - minx)
    h = max(200.0, min(h, 1600.0))
    sx, sz = w / (maxx - minx), h / (maxz - minz)
    sc = min(sx, sz)
    X = lambda x: (x - minx) * sc
    Y = lambda z: h - (z - minz) * sc
    tmax = max(t for _, _, t in pts) or 1.0
    o = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{w:.0f}" height="{h:.0f}" style="background:#16181a">']
    o.append(f'<circle cx="{X(0):.1f}" cy="{Y(0):.1f}" r="{base_zone * sc:.1f}" fill="none" stroke="#6a8" stroke-dasharray="4 4"/>')
    for e in ev:
        if e["e"] == "kill":
            col = "#ffd24a" if e.get("mine") else "#ff5a5a"   # yellow = player's truck, red = towers / skills
            o.append(f'<circle cx="{X(e["x"]):.1f}" cy="{Y(e["z"]):.1f}" r="1.6" fill="{col}" opacity="0.6"/>')
        elif e["e"] == "pickup" and e["kind"] == "bio":
            o.append(f'<circle cx="{X(e["x"]):.1f}" cy="{Y(e["z"]):.1f}" r="1.2" fill="#6f6" opacity="0.5"/>')
    for i in range(1, len(pts)):
        x0, z0, t0 = pts[i - 1]
        x1, z1, t1 = pts[i]
        if (x1 - x0) ** 2 + (z1 - z0) ** 2 > 400 ** 2:   # teleport / respawn: do not draw a line
            continue
        k = t1 / tmax
        col = f"rgb({int(60 + 195 * k)},{int(140 - 80 * k)},{int(255 - 200 * k)})"
        o.append(f'<line x1="{X(x0):.1f}" y1="{Y(z0):.1f}" x2="{X(x1):.1f}" y2="{Y(z1):.1f}" stroke="{col}" stroke-width="2"/>')
    for e in ev:
        if e["e"] == "hill":
            o.append(f'<rect x="{X(e["x"]) - 5:.1f}" y="{Y(e["z"]) - 5:.1f}" width="10" height="10" fill="#c8f" stroke="#fff"/>')
        elif e["e"] == "death":
            cx, cy = X(e["x"]), Y(e["z"])
            o.append(f'<path d="M{cx - 6:.1f} {cy - 6:.1f}L{cx + 6:.1f} {cy + 6:.1f}M{cx + 6:.1f} {cy - 6:.1f}L{cx - 6:.1f} {cy + 6:.1f}" stroke="#fff" stroke-width="3"/>')
    o.append('<text x="8" y="16" fill="#ccc" font-size="12" font-family="monospace">path blue->red = time; yellow = kills by the truck; red = kills by towers etc.; green = bio pickups; purple = hills destroyed; X = death; dashed = base zone</text>')
    o.append('</svg>')
    with open(path, "w", encoding="utf-8") as f:
        f.write(chr(10).join(o))
    print(f"map written to {path}")


if __name__ == "__main__":
    main()
