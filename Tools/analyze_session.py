#!/usr/bin/env python
"""Summarise an untruck session log (SessionLog.cs, *.jsonl).

Usage: python Tools/analyze_session.py <file.jsonl> [--base-zone 80] [--near-zone 400] [--svg map.svg]
The files live in SessionLogs/ next to the .exe.
"""
import argparse
import json
import sys
from collections import Counter, defaultdict


def zone(d, base_zone, near_zone):
    return "base" if d < base_zone else "near" if d < near_zone else "far"


def pct(a, b):
    return f"{100.0 * a / b:.0f}%" if b else "-"


def read_events(path):
    events, bad = [], 0
    with open(path, encoding="utf-8-sig") as stream:
        for line in stream:
            if not line.strip():
                continue
            try:
                event = json.loads(line)
                if not isinstance(event, dict) or not isinstance(event.get("e"), str):
                    raise ValueError("not an event")
                events.append(event)
            except (ValueError, TypeError):
                bad += 1
    return events, bad


def session_bounds(events):
    start = next((e for e in events if e["e"] == "start"), {})
    times = [e["t"] for e in events if isinstance(e.get("t"), (int, float))]
    begin = start.get("gameTime", start.get("t", min(times, default=0)))
    return begin, max(times + [begin])


def balance_report(events, begin, duration):
    start = next((e for e in events if e["e"] == "start"), {})
    print(f"BALANCE  {start.get('balance', 'legacy/unknown')}, schema {start.get('schema', 1)}, difficulty {start.get('difficulty', 'unknown')}")
    if start.get("buildGuid"):
        print(f"  executable build {start['buildGuid']}; Unity {start.get('unity', 'unknown')}")
    conditions = [e for e in events if e["e"] == "conditions"]
    debug = start.get("test") or any(e["e"] == "test" and e.get("active") for e in events)
    debug = debug or any(e.get("test") or e.get("freeUpgrade") or e.get("invulnerable") or e.get("noLevelUps") or any(e.get(k) for k in ("infiniteFuel", "antsIgnorePlayer", "baseInvincible", "antsIgnoreBase", "towersHoldFire", "turretIgnoresAnts"))
                             or e.get("forcedTier", -1) >= 0 or e.get("anger", 1) != 1 or e.get("prices", 1) != 1 for e in conditions)
    if debug:
        print("WARNING: TEST/DEBUG session; do not treat its rates as normal balance evidence.")
    if not any(e["e"] == "end" for e in events) and start.get("schema", 1) >= 2:
        print("WARNING: session has no end marker; buffered data may be missing.")
    for e in conditions:
        print(f"  conditions at +{(e['t'] - begin)/60:.1f}m: difficulty {e.get('difficulty')}, forced tier {e.get('forcedTier')}, anger {e.get('anger')}, prices {e.get('prices')}")
        if "extermination" in e:
            print(f"    extermination {e['extermination']}; quest active {e.get('questActive')}, kill quest open {e.get('killQuestOpen')}, all done {e.get('questAllDone')}")
    for e in events:
        if e["e"] == "evolution":
            print(f"  evolution notification at +{(e['t'] - begin)/60:.1f}m: tier {e.get('tier')} {e.get('name')}; raw/effective kills {e.get('rawKills')}/{e.get('effectiveKills')}, hills {e.get('hillKills')}; {e.get('message', '')}")
    builds = [e for e in events if e["e"] == "build"]
    print(f"  {len(builds)} build snapshots/changes")
    for e in builds:
        d = e.get("data", {})
        guns = [g for g in (d.get("weapons") or []) + (d.get("trailerWeapons") or []) if g]
        cards = d.get("cards", [])
        print(f"  +{(e['t'] - begin)/60:.1f}m truck {d.get('model')} guns {','.join(guns) or '-'} engine {d.get('engine')} skills mask {d.get('skills')} cards {sum(c.get('count', 0) for c in cards)}")
    progress = [e for e in events if e["e"] == "progress"]
    if progress:
        first, last = progress[0], progress[-1]
        print(f"  level {first['level']} -> {last['level']}; XP {last['xp']}/{last['nextXp']}; XP multiplier {last['xpGain']:.2f}; Luck {last['luck']:.2f}; evolution {first['evolution']} -> {last['evolution']}")
        print(f"  regen {last['regen']:.4f}/s, damage multiplier {last['damage']:.2f}, damage taken {last['damageTaken']:.2f}")
        if "evolutionName" in last:
            print(f"  evolution name {first.get('evolutionName', '?')} -> {last['evolutionName']}; raw/effective kills {last.get('rawKills')}/{last.get('effectiveKills')}; held {last.get('evolutionHeld')}")
    gains = [e for e in events if e["e"] == "xp_gain"]
    if gains:
        print(f"  XP actually granted {sum(e.get('granted',0) for e in gains):.0f} from {sum(e.get('raw',0) for e in gains):.0f} raw XP (includes global/card multipliers)")
    rewards = defaultdict(Counter)
    for e in events:
        if e["e"] == "kill" and e.get("hpMax", 0) > 0:
            total = rewards[(e.get("role"), e.get("tier"))]
            for key in ("bio", "xp", "hpMax"):
                total[key] += e.get(key, 0)
            total["kills"] += 1
    if rewards:
        print("REWARD EFFICIENCY  drops per 100 max HP of killed ants (before pickup bonuses; excludes shell/mitigation)")
        for (role, tier), total in sorted(rewards.items(), key=lambda pair: -pair[1]["kills"]):
            print(f"  {role} tier {tier}: {total['kills']} kills, bio {100*total['bio']/total['hpMax']:.2f}, XP {100*total['xp']/total['hpMax']:.2f}")
    offers = {e["offer"]: e for e in events if e["e"] == "card_offer"}
    choices = [e for e in events if e["e"] == "card_choice"]
    if offers or choices:
        offered, selected, types = Counter(), Counter(), Counter()
        for e in offers.values():
            offered.update(c.get("tier", "unknown") for c in e.get("data", {}).get("cards", []) if not c.get("super"))
        for choice in choices:
            cards = offers.get(choice.get("offer"), {}).get("data", {}).get("cards", [])
            i = choice.get("index", -1)
            if 0 <= i < len(cards):
                c = cards[i]
                types["super:" + str(c["super"]) if c.get("super") else c.get("type", "unknown")] += 1
                if not c.get("super"):
                    selected[c.get("tier", "unknown")] += 1
        print(f"CARDS  {len(offers)} offers, {len(choices)} choices ({sum(bool(e.get('auto')) for e in choices)} automatic)")
        print("  offered tiers:", dict(offered), "chosen tiers:", dict(selected))
        print("  chosen types:", dict(types))
        print("  card gains (all sources):", dict(Counter(e.get("type") for e in events if e["e"] == "card_gain")))
    buys = [e for e in events if e["e"] == "buy"]
    if buys:
        spending = Counter()
        for e in buys:
            spending[(e.get("what", "unknown"), e.get("item") or "unspecified")] += e.get("price", 0)
        print(f"SPENDING  {sum(e.get('price', 0) for e in buys):.0f} bio, {len(buys)} transactions")
        for (what, item), price in spending.most_common():
            print(f"  {what} {item}: {price:.0f}")
    combat = [e for e in events if e["e"] == "combat"]
    casts = Counter(e.get("skill") for e in events if e["e"] == "skill_cast")
    targets = Counter()
    for e in events:
        if e["e"] == "skill_effect":
            targets[e.get("skill")] += e.get("targets", 0)
    if combat:
        totals = defaultdict(Counter)
        roles = defaultdict(Counter)
        for e in combat:
            k = (e.get("kind", "other"), e.get("source", "unknown"), e.get("owner", 0))
            for field in ("hp", "shell", "overkill", "hits", "kills"):
                totals[k][field] += e.get(field, 0)
                roles[(e.get("role"), e.get("tier"))][field] += e.get(field, 0)
        print("COMBAT  effective ant HP damage; excludes boss modules and blocked shield damage; hits include DoT ticks")
        for (kind, source, owner), total in sorted(totals.items(), key=lambda pair: -pair[1]["hp"]):
            print(f"  {kind}:{source} owner {owner}: HP {total['hp']:.1f}, shell {total['shell']:.1f}, overkill {total['overkill']:.1f}, hits {total['hits']}, kills {total['kills']}")
        print("  damage by enemy role/tier:")
        for (role, tier), total in sorted(roles.items(), key=lambda pair: -pair[1]["hp"]):
            print(f"    {role} tier {tier}: HP {total['hp']:.1f}, kills {total['kills']}")
    if casts:
        print("SKILLS  cast counts; control/fire targets are applications, not unique ants across casts")
        for skill, n in casts.most_common():
            damage = sum(e.get("hp", 0) for e in combat if e.get("kind") == "skill" and e.get("source") == skill)
            kills = sum(e.get("kills", 0) for e in combat if e.get("kind") == "skill" and e.get("source") == skill)
            print(f"  {skill}: casts {n}, effect targets {targets[skill]}, HP {damage:.1f}, kills {kills}, HP/cast {damage/max(1,n):.1f}")
    hurt = [e for e in events if e["e"] == "hurt"]
    if hurt:
        print("INCOMING  raw damage before truck mitigation:", {k: round(sum(e.get(k, 0) for e in hurt), 1) for k in ("total", "ram", "bite", "spike", "impact", "other")})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file")
    parser.add_argument("--base-zone", type=float, default=80)
    parser.add_argument("--near-zone", type=float, default=400)
    parser.add_argument("--svg")
    args = parser.parse_args()
    base_zone, near_zone = args.base_zone, args.near_zone
    ev, bad = read_events(args.file)
    if not ev:
        print("No valid events.")
        return
    if bad:
        print(f"WARNING: ignored {bad} malformed/non-event lines (possibly an interrupted final write).")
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
    begin, end = session_bounds(ev)
    dur = max(end - begin, 0)
    mins = max(dur, 1) / 60.0
    print(f"== {args.file}\nlength {dur / 60:.1f} min of game time, {len(snaps)} snapshots, {len(kills)} kills, "
          f"{len(hills)} hills destroyed, {len(deaths)} deaths, {len(waves)} waves\n")

    balance_report(ev, begin, dur)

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
    print(f"  by the player's truck {mine} ({pct(mine, len(kills))}), by other sources {len(kills) - mine}")
    base_world = sum(1 for k in kills if not k.get("mine") and zone(k["d"], base_zone, near_zone) == "base")
    print(f"  killed at the base by something other than the truck (source unknown in legacy logs): {base_world} ({pct(base_world, len(kills))})")
    groups = Counter(k.get("group", "unknown (legacy)") for k in kills)
    print("  by group at death:", ", ".join(f"{g} {n}" for g, n in groups.most_common()))
    base_groups = Counter(k.get("group", "unknown (legacy)") for k in kills if k["d"] <= base_zone)
    print("  groups killed near base:", ", ".join(f"{g} {n}" for g, n in base_groups.most_common()) or "none")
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
    skips = [e for e in ev if e["e"] == "raid_skip"]
    if skips:
        reasons = Counter()
        for e in skips:
            for item in e.get("why", "").split():
                key, count = item.split("=")
                reasons[key] += int(count)
        print("\nRAID CHECKS (repeated hill checks, not distinct raids): " + ", ".join(f"{k} {v}" for k, v in reasons.most_common()))
        blocked = [e for e in skips if e.get("requiredMin", 0) > 0]
        if blocked:
            print(f"  director-blocked attempts: required {min(e['requiredMin'] for e in blocked)}..{max(e['requiredMax'] for e in blocked)} ants; available room {min(e['roomMin'] for e in blocked):.1f}..{max(e['roomMax'] for e in blocked):.1f}")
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
    if args.svg:
        write_svg(args.svg, ev, base_zone)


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
    tmin = min(t for _, _, t in pts)
    tmax = max(t for _, _, t in pts)
    tspan = max(1.0, tmax - tmin)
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
        k = (t1 - tmin) / tspan
        col = f"rgb({int(60 + 195 * k)},{int(140 - 80 * k)},{int(255 - 200 * k)})"
        o.append(f'<line x1="{X(x0):.1f}" y1="{Y(z0):.1f}" x2="{X(x1):.1f}" y2="{Y(z1):.1f}" stroke="{col}" stroke-width="2"/>')
    for e in ev:
        if e["e"] == "hill":
            o.append(f'<rect x="{X(e["x"]) - 5:.1f}" y="{Y(e["z"]) - 5:.1f}" width="10" height="10" fill="#c8f" stroke="#fff"/>')
        elif e["e"] == "death":
            cx, cy = X(e["x"]), Y(e["z"])
            o.append(f'<path d="M{cx - 6:.1f} {cy - 6:.1f}L{cx + 6:.1f} {cy + 6:.1f}M{cx + 6:.1f} {cy - 6:.1f}L{cx - 6:.1f} {cy + 6:.1f}" stroke="#fff" stroke-width="3"/>')
    o.append('<text x="8" y="16" fill="#ccc" font-size="12" font-family="monospace">path blue->red = time; yellow = kills by the truck; red = kills by other sources; green = bio pickups; purple = hills destroyed; X = death; dashed = base zone</text>')
    o.append('</svg>')
    with open(path, "w", encoding="utf-8") as f:
        f.write(chr(10).join(o))
    print(f"map written to {path}")


if __name__ == "__main__":
    main()
