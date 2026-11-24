using System.Collections.Generic;
using UnityEngine;

// Boss attack state machine: pick -> telegraph (windup) -> strike -> recover. Every attack shows its landing zone first
// (BossFx telegraphs); damage is a share of the target truck's max health.
public partial class BossActor
{
    BossAttack curAtk;
    bool attackActive;
    float attackT;
    float recoverT;
    bool struck;
    float[] cooldowns;
    float globalGap;

    class Circle { public Vector3 c; public float r; public BossFx.Telegraph tg; public float flight; public bool launched; }
    readonly List<Circle> circles = new List<Circle>();
    // Visible projectiles of the current attack (cancelled with it); markers found on the model in Init.
    readonly List<GameObject> inFlight = new List<GameObject>();
    Transform mouthT, topT, broodT;
    int jetN;
    bool strandShot;
    BossFx.Telegraph areaTg;
    Vector3 atkDir, atkFrom, atkTargetPos;
    // Charge / leap / ring runtime
    float travelled, leapT, leapDur, ringR;
    Vector3 leapFrom, leapTo;
    readonly HashSet<int> hitSet = new HashSet<int>();
    bool blinkMoved;

    void SetupCooldowns()
    {
        cooldowns = new float[def.attacks.Length];
        EnterCooldownAll(4f);
    }

    void EnterCooldownAll(float t)
    {
        if (cooldowns == null) return;
        for (int i = 0; i < cooldowns.Length; i++) cooldowns[i] = Mathf.Max(cooldowns[i], t * Random.Range(0.6f, 1.2f));
        globalGap = Mathf.Max(globalGap, t * 0.5f);
    }

    void UpdateCooldowns(float dt)
    {
        if (cooldowns == null) return;
        for (int i = 0; i < cooldowns.Length; i++) cooldowns[i] -= dt;
        globalGap -= dt;
    }

    bool ModuleOk(string node)
    {
        if (string.IsNullOrEmpty(node)) return true;
        foreach (var m in modules) if (m.def.node == node) return !m.broken;
        return true;
    }

    // Returns true while an attack owns the boss (movement is suspended).
    bool UpdateAttack(float dt)
    {
        if (transitionT > 0f || stunT > 0f) return false;
        if (!attackActive)
        {
            if (recoverT > 0f) { recoverT -= dt; return true; }
            if (!(WorldCreature ? CombatReady : ArenaActive) || target == null || globalGap > 0f) return false;
            ChooseAttack();
            return attackActive;
        }
        attackT += dt;
        switch (curAtk.shape)
        {
            case AtkShape.Charge: return TickCharge(dt);
            case AtkShape.Leap: return TickLeap(dt);
            case AtkShape.Ring: return TickRing(dt);
            case AtkShape.Burrow: return TickBurrow(dt);
            default: return TickInstant(dt);
        }
    }

    void ChooseAttack()
    {
        float dist = Flat(target.transform.position - Pos).magnitude;
        float total = 0f;
        var pool = new List<int>();
        for (int i = 0; i < def.attacks.Length; i++)
        {
            var a = def.attacks[i];
            if (a.minPhase > Phase || cooldowns[i] > 0f) continue;
            if (dist < a.minRange || dist > a.maxRange) continue;
            if (!ModuleOk(a.needModule)) continue;
            pool.Add(i); total += a.weight;
        }
        if (pool.Count == 0) { globalGap = 0.6f; return; }
        float roll = Random.value * total;
        int pick = pool[0];
        foreach (int i in pool) { roll -= def.attacks[i].weight; if (roll <= 0f) { pick = i; break; } }
        StartAttack(pick);
    }

    void StartAttack(int index)
    {
        curAtk = def.attacks[index];
        float speedUp = 1f - 0.07f * Phase;
        cooldowns[index] = curAtk.cooldown * speedUp;
        attackActive = true; attackT = 0f; struck = false;
        hitSet.Clear(); circles.Clear();
        travelled = 0f; leapT = 0f; ringR = 0f; blinkMoved = false;
        jetN = 0; strandShot = false;
        inFlight.Clear();
        atkTargetPos = target.transform.position;
        Vector3 toT = Flat(atkTargetPos - Pos);
        atkDir = toT.sqrMagnitude > 0.01f ? toT.normalized : heading;
        atkFrom = Pos;
        rig.SetPose(curAtk.pose);
        ShowWarning(curAtk.name, curAtk.windup + 0.6f);
        Color col = Color.Lerp(new Color(1f, 0.2f, 0.1f), def.tint, 0.25f);
        float w = curAtk.windup;
        switch (curAtk.shape)
        {
            case AtkShape.Circles: MakeCircles(col); break;
            case AtkShape.Line:
                areaTg = BossFx.LineTelegraph(Pos, atkDir, curAtk.length, curAtk.radius, w, col); break;
            case AtkShape.Cone:
                areaTg = BossFx.ConeTelegraph(Pos, atkDir, curAtk.angle, curAtk.length, w, col); break;
            case AtkShape.Ring:
                areaTg = BossFx.DiscTelegraph(Pos, curAtk.length, w, col); break;
            case AtkShape.Roar:
                areaTg = BossFx.DiscTelegraph(Pos, curAtk.radius, w, col); break;
            case AtkShape.Charge:
                areaTg = BossFx.LineTelegraph(Pos, atkDir, curAtk.length, curAtk.radius, w, col); break;
            case AtkShape.Leap:
                circles.Add(new Circle { c = atkTargetPos, r = curAtk.radius, tg = BossFx.DiscTelegraph(atkTargetPos, curAtk.radius, w, col) }); break;
            case AtkShape.Blink:
                break;   // the cone appears after the boss reappears
            case AtkShape.Summon:
                for (int i = 0; i < 3; i++) BossFx.Column(Pos + Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * (def.collisionRadius + 4f), 1.2f, 14f, w, def.tint);
                break;
        }
    }

    void MakeCircles(Color col)
    {
        int n = Mathf.Max(1, curAtk.count);
        Vector3 t = atkTargetPos;
        Vector3 vel = target.Velocity; vel.y = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector3 c;
            switch (curAtk.pattern)
            {
                case AtkPattern.Leading: c = t + vel * (curAtk.windup + 0.2f) * (i == 0 ? 1f : 0.6f) + (i == 0 ? Vector3.zero : Random.insideUnitSphere * 10f); break;
                case AtkPattern.Around: { float a = i / (float)n * 360f * Mathf.Deg2Rad; c = t + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (curAtk.radius * 1.6f); break; }
                case AtkPattern.Ring: { float a = i / (float)n * 360f * Mathf.Deg2Rad; c = Pos + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (def.collisionRadius + 12f); break; }
                case AtkPattern.OnBoss: c = Pos + atkDir * (def.collisionRadius + curAtk.radius * 0.5f); break;
                case AtkPattern.Cross: { float a = i * 90f * Mathf.Deg2Rad; c = t + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * (i == 0 ? 0f : curAtk.radius * 1.4f); break; }
                default: c = i == 0 ? t : t + Random.insideUnitSphere * 14f; break;
            }
            c.y = 0f;
            if (ArenaActive)
            {
                Vector3 off = Flat(c - ArenaCenter);
                if (off.magnitude > ArenaRadius - 4f) c = ArenaCenter + off.normalized * (ArenaRadius - 4f);
            }
            circles.Add(new Circle { c = c, r = curAtk.radius, tg = BossFx.DiscTelegraph(c, curAtk.radius, curAtk.windup, col) });
        }
    }

    void FinishAttack()
    {
        attackActive = false;
        recoverT = curAtk != null ? curAtk.recover : 0.5f;
        globalGap = Mathf.Lerp(1.0f, 0.4f, Mathf.Clamp01(Phase / 2f));
        rig.SetPose(AtkPose.None);
        modelLift = 0f;
    }

    public void CancelAttack()
    {
        foreach (var c in circles) if (c.tg != null) Destroy(c.tg.gameObject);
        circles.Clear();
        if (areaTg != null) Destroy(areaTg.gameObject);
        areaTg = null;
        DropProjectiles();
        attackActive = false;
        modelLift = 0f;
        CancelBurrow();
        if (rig != null) rig.SetPose(AtkPose.None);
        // A hidden (blinking) boss must come back.
        SetModelVisible(true);
    }

    void SetModelVisible(bool on)
    {
        if (model == null) return;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }

    // ---------- resolve helpers ----------

    bool InCircle(TruckEntity t, Vector3 c, float r) => Flat(t.transform.position - c).magnitude <= r + 1.8f;

    bool InStrip(TruckEntity t, Vector3 from, Vector3 dir, float len, float hw)
    {
        Vector3 l = Flat(t.transform.position - from);
        float along = Vector3.Dot(l, dir);
        float across = Mathf.Abs(Vector3.Dot(l, Vector3.Cross(Vector3.up, dir)));
        return along >= -1.5f && along <= len + 1.5f && across <= hw + 1.8f;
    }

    bool InCone(TruckEntity t, Vector3 from, Vector3 dir, float ang, float len)
    {
        Vector3 l = Flat(t.transform.position - from);
        float d = l.magnitude;
        if (d > len + 1.8f) return false;
        if (d < def.collisionRadius + 1.5f) return true;
        return Vector3.Angle(dir, l) <= ang * 0.5f + Mathf.Atan2(1.8f, d) * Mathf.Rad2Deg;
    }

    void Strike(Vector3 at, float radiusFx, bool big)
    {
        Sfx.Play(big ? Sfx.Id.ExplosionBig : Sfx.Id.ExplosionSmall, at, 0.9f);
        BossFx.Puff(at + Vector3.up * 0.5f, new Color(0.55f, 0.45f, 0.35f), (int)(radiusFx * 5f), radiusFx * 0.9f, 1.1f, 1f);
        BossFx.Shockwave(at, radiusFx * 1.15f, 0.45f, Color.Lerp(def.tint, Color.white, 0.4f));
        var cam = GameManager.Instance.cameraFollow;
        if (cam != null)
        {
            var lt = GameManager.Instance.localTruck;
            float d = lt != null ? Flat(lt.transform.position - at).magnitude : 99f;
            cam.Shake(Mathf.Clamp01((big ? 0.5f : 0.3f) * (1f - d / 70f)));
        }
    }

    void Residue(Vector3 at, float r)
    {
        if (curAtk.effect == AtkEffect.Acid || curAtk.effect == AtkEffect.Web || curAtk.effect == AtkEffect.Poison)
            BossFx.SpawnZone(at, r, curAtk.effectTime, curAtk.effect, puppet.id, curAtk.effect == AtkEffect.Web ? 0f : 0.025f);
    }

    // ---------- projectiles (visual; damage still resolves at the strike time) ----------

    void FindMarkers()
    {
        mouthT = rig.Find(model.transform, "Mark_Mouth");
        topT = rig.Find(model.transform, "Mod_Hill");
        if (topT == null) topT = rig.Find(model.transform, "Mark_Top");
        broodT = rig.Find(model.transform, "Mod_Brood");
        if (broodT == null) broodT = rig.Find(model.transform, "Gaster");
    }

    // A marker on a module that was shot off flies away with it: it no longer counts.
    bool Attached(Transform t) => t != null && model != null && t.IsChildOf(model.transform);

    Vector3 MouthPos()
    {
        if (Attached(mouthT)) return mouthT.position;
        if (Attached(rig.HeadT)) return rig.HeadT.position;
        return Pos + Vector3.up * def.centerHeight * 1.5f;
    }

    // Ground-zone attacks thrown by the boss: every Circles attack that leaves acid, web or spores.
    bool Lobbed => curAtk.shape == AtkShape.Circles
        && (curAtk.effect == AtkEffect.Acid || curAtk.effect == AtkEffect.Web || curAtk.effect == AtkEffect.Poison);

    BossFx.LobStyle LobStyleNow => curAtk.effect == AtkEffect.Acid ? BossFx.LobStyle.Acid
        : curAtk.effect == AtkEffect.Web ? BossFx.LobStyle.Web
        : def.kind == BossKind.Matron ? BossFx.LobStyle.Egg : BossFx.LobStyle.Spore;

    Vector3 LobOrigin(BossFx.LobStyle s)
    {
        if (s == BossFx.LobStyle.Spore && Attached(topT)) return topT.position + Vector3.up * 1.5f;
        if (s == BossFx.LobStyle.Egg && Attached(broodT)) return broodT.position + Vector3.up * 1f;
        return MouthPos();
    }

    // One blob per circle, launched so it lands exactly at the end of the windup (later circles leave a bit earlier).
    void LaunchLobs()
    {
        var s = LobStyleNow;
        Color col = BossFx.EffectColor(curAtk.effect);
        if (s == BossFx.LobStyle.Egg) col = new Color(1f, 0.93f, 0.7f);
        for (int i = 0; i < circles.Count; i++)
        {
            var c = circles[i];
            if (c.launched) continue;
            if (c.flight <= 0f)
            {
                float d = Flat(c.c - Pos).magnitude;
                c.flight = Mathf.Min(Mathf.Clamp(0.55f + d / 45f, 0.6f, 1.2f) + i * 0.06f, curAtk.windup - 0.05f);
            }
            if (attackT < curAtk.windup - c.flight) continue;
            c.launched = true;
            Vector3 o = LobOrigin(s);
            float size = Mathf.Clamp(c.r * 0.22f, 0.8f, 2.2f) * (s == BossFx.LobStyle.Egg ? 0.75f : 1f);
            inFlight.Add(BossFx.LobTo(o, c.c, curAtk.windup - attackT, s, col, size));
            BossFx.Muzzle(o, c.c - o, col, size);
            if (i == circles.Count - 1 || i == 0) Sfx.Play(Sfx.Id.SplashSmall, o, 0.7f, 0.6f);
        }
    }

    // Acid jet: a fan of droplets along the line, the near ones land first; web: a silk strand to the line's end.
    void LaunchLineFx()
    {
        if (curAtk.effect == AtkEffect.Acid)
        {
            const int drops = 12;
            float start = curAtk.windup - 0.5f;
            if (attackT < start) return;
            int want = Mathf.Min(drops, Mathf.FloorToInt((attackT - start) / 0.3f * drops) + 1);
            Color col = BossFx.EffectColor(AtkEffect.Acid);
            Vector3 side = Vector3.Cross(Vector3.up, atkDir);
            while (jetN < want)
            {
                float k = (jetN + 0.5f) / drops;
                Vector3 land = Pos + atkDir * curAtk.length * k + side * Random.Range(-1f, 1f) * curAtk.radius * 0.7f;
                float landAt = curAtk.windup - 0.05f + k * 0.2f;
                Vector3 o = MouthPos();
                inFlight.Add(BossFx.LobTo(o, land, Mathf.Max(0.15f, landAt - attackT), BossFx.LobStyle.Acid, col, Random.Range(0.6f, 1f), 0.35f));
                if (jetN % 3 == 0) BossFx.Muzzle(o, atkDir, col, 1f);
                if (jetN == 0) Sfx.Play(Sfx.Id.SplashBig, o, 0.8f, 0.6f);
                jetN++;
            }
        }
        else if (curAtk.effect == AtkEffect.Web && !strandShot && attackT >= curAtk.windup - 0.18f)
        {
            strandShot = true;
            BossFx.ShootStrand(MouthPos(), Pos + atkDir * curAtk.length);
        }
    }

    void DropProjectiles()
    {
        foreach (var g in inFlight) if (g != null) Destroy(g);
        inFlight.Clear();
    }

    // ---------- shapes ----------

    bool TickInstant(float dt)
    {
        if (curAtk.shape == AtkShape.Blink) return TickBlink(dt);
        if (!struck)
        {
            if (Lobbed) LaunchLobs();
            else if (curAtk.shape == AtkShape.Line) LaunchLineFx();
        }
        if (!struck && attackT >= curAtk.windup)
        {
            struck = true;
            strikeFlash = 1f;
            switch (curAtk.shape)
            {
                case AtkShape.Circles:
                    bool lobbed = Lobbed;
                    foreach (var c in circles)
                    {
                        if (c.tg != null) c.tg.Flash();
                        // A thrown blob splashes by itself (BossFx.Lob); slams keep the dust + quake.
                        if (!lobbed) Strike(c.c, c.r, c.r > 6f);
                        Residue(c.c, c.r);
                        foreach (var t in TruckEntity.All)
                            if (t != null && t.IsAlive && InCircle(t, c.c, c.r) && hitSet.Add(t.Id * 100 + circles.IndexOf(c)))
                                HurtTruck(t, curAtk.damage, c.c, curAtk.effect, curAtk.effectTime);
                    }
                    circles.Clear();
                    break;
                case AtkShape.Line:
                    if (areaTg != null) areaTg.Flash();
                    if (curAtk.effect == AtkEffect.Acid)
                    {
                        // The jet's droplets splash on their own; the line leaves a trail of acid puddles.
                        for (int k = 1; k <= 3; k++) Residue(Pos + atkDir * curAtk.length * (k - 0.4f) / 3f, curAtk.radius * 1.3f);
                    }
                    else if (curAtk.effect == AtkEffect.Web)
                    {
                        for (float d = 6f; d < curAtk.length; d += 12f) BossFx.Puff(Pos + atkDir * d + Vector3.up * 0.5f, Color.white, 6, 3f, 0.8f, 0.8f, 0.2f);
                    }
                    else for (float d = 0f; d < curAtk.length; d += 6f) Strike(Pos + atkDir * d, curAtk.radius, false);
                    foreach (var t in TruckEntity.All)
                        if (t != null && t.IsAlive && InStrip(t, Pos, atkDir, curAtk.length, curAtk.radius)) HurtTruck(t, curAtk.damage, Pos, curAtk.effect, curAtk.effectTime);
                    break;
                case AtkShape.Cone:
                    if (areaTg != null) areaTg.Flash();
                    Strike(Pos + atkDir * curAtk.length * 0.5f, curAtk.length * 0.45f, true);
                    foreach (var t in TruckEntity.All)
                        if (t != null && t.IsAlive && InCone(t, Pos, atkDir, curAtk.angle, curAtk.length)) HurtTruck(t, curAtk.damage, Pos, curAtk.effect, curAtk.effectTime);
                    break;
                case AtkShape.Roar:
                    if (areaTg != null) areaTg.Flash();
                    Strike(Pos, curAtk.radius, true);
                    foreach (var t in TruckEntity.All)
                        if (t != null && t.IsAlive && InCircle(t, Pos, curAtk.radius)) HurtTruck(t, curAtk.damage, Pos, curAtk.effect == AtkEffect.None ? AtkEffect.Knock : curAtk.effect, curAtk.effectTime);
                    break;
                case AtkShape.Summon:
                    Sfx.Play(Sfx.Id.Evolve, Pos, 0.8f, 0.9f);
                    SpawnEscorts(curAtk.count);
                    break;
            }
            areaTg = null;
        }
        if (struck && attackT >= curAtk.windup + 0.25f) { FinishAttack(); return true; }
        return true;
    }

    bool TickRing(float dt)
    {
        if (!struck && attackT >= curAtk.windup)
        {
            struck = true; strikeFlash = 1f; ringR = 0f;
            if (areaTg != null) { areaTg.Flash(); areaTg = null; }
            BossFx.Shockwave(Pos, curAtk.length, curAtk.length / curAtk.speed, Color.Lerp(def.tint, Color.white, 0.3f), 0.05f);
            Sfx.Play(Sfx.Id.ExplosionBig, Pos, 0.8f, 0.8f);
            atkFrom = Pos;
        }
        if (!struck) return true;
        float prev = ringR;
        ringR += curAtk.speed * dt;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive) continue;
            float d = Flat(t.transform.position - atkFrom).magnitude;
            if (d + 1.6f >= prev && d - 1.6f <= ringR && Mathf.Abs(d - ringR) <= curAtk.radius + 2f && hitSet.Add(t.Id))
                HurtTruck(t, curAtk.damage, atkFrom, curAtk.effect == AtkEffect.None ? AtkEffect.Knock : curAtk.effect, curAtk.effectTime);
        }
        if (ringR >= curAtk.length) FinishAttack();
        return true;
    }

    bool TickCharge(float dt)
    {
        if (attackT < curAtk.windup)
        {
            // Wind-up: turn to the line (it was fixed when the telegraph appeared).
            SteerTo(atkDir, 240f, dt);
            return true;
        }
        if (!struck)
        {
            struck = true; strikeFlash = 1f;
            if (areaTg != null) { areaTg.Flash(); areaTg = null; }
            Sfx.Play(Sfx.Id.LaunchWhoosh, Pos, 1f, 0.7f);
        }
        heading = atkDir;
        float step = curAtk.speed * dt;
        MoveBy(atkDir * step, dt);
        walkSpeedNow = curAtk.speed;
        travelled += step;
        if (Random.value < 0.5f) BossFx.Puff(Pos, new Color(0.55f, 0.45f, 0.35f), 4, 4f, 0.9f, 0.7f);
        bool hitAny = false;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive) continue;
            if (Flat(t.transform.position - Pos).magnitude <= curAtk.radius + def.collisionRadius * 0.6f)
            {
                hitAny = true;
                if (hitSet.Add(t.Id)) { Strike(t.transform.position, 8f, true); HurtTruck(t, curAtk.damage, Pos, curAtk.effect, curAtk.effectTime); }
            }
        }
        bool hitWall = ArenaActive && Flat(Pos - ArenaCenter).magnitude >= ArenaRadius - def.collisionRadius - 2.5f;
        if (curAtk.stunsSelf && ChargeHitsPillar())
        {
            stunT = 4.2f;
            ShowWarning(def.nameRu + " врезался в колонну — бейте сбоку и сзади!", 3.6f);
            Strike(Pos + heading * def.collisionRadius, 12f, true);
            walkSpeedNow = 0f;
            FinishAttack();
            return true;
        }
        if (travelled >= curAtk.length || hitWall)
        {
            if (curAtk.stunsSelf && hitWall && hitSet.Count == 0)
            {
                stunT = 2.6f;
                ShowWarning(def.nameRu + " оглушён!", 2.6f);
                Strike(Pos + heading * def.collisionRadius, 12f, true);
                BossFx.Puff(Pos + heading * def.collisionRadius + Vector3.up * 2f, new Color(1f, 0.9f, 0.5f), 60, 10f, 1f, 1f);
            }
            walkSpeedNow = 0f;
            FinishAttack();
        }
        return true;
    }

    bool TickLeap(float dt)
    {
        if (attackT < curAtk.windup)
        {
            // The mark follows the target until the last moment, then locks.
            if (attackT < curAtk.windup * 0.6f && circles.Count > 0 && target != null)
            {
                Vector3 np = Vector3.Lerp(circles[0].c, target.transform.position, 3f * dt);
                circles[0].c = np;
                if (circles[0].tg != null) circles[0].tg.transform.position = new Vector3(np.x, GameManager.Instance.ants.GroundHeight(np), np.z);
            }
            Vector3 d = Flat((circles.Count > 0 ? circles[0].c : atkTargetPos) - Pos);
            if (d.sqrMagnitude > 0.1f) SteerTo(d.normalized, 240f, dt);
            return true;
        }
        if (!struck)
        {
            struck = true; strikeFlash = 1f;
            leapFrom = Pos; leapTo = circles.Count > 0 ? circles[0].c : atkTargetPos;
            leapDur = Mathf.Clamp(Flat(leapTo - leapFrom).magnitude / Mathf.Max(8f, curAtk.speed), 0.5f, 1.4f);
            leapT = 0f;
            Sfx.Play(Sfx.Id.LaunchWhoosh, Pos, 1f, 0.6f);
        }
        leapT += dt;
        float k = Mathf.Clamp01(leapT / leapDur);
        Vector3 p = Vector3.Lerp(leapFrom, leapTo, k);
        p.y = GameManager.Instance.ants.GroundHeight(p);
        puppet.position = p;
        modelLift = Mathf.Sin(k * Mathf.PI) * (6f + def.centerHeight);
        heading = Flat(leapTo - leapFrom).sqrMagnitude > 0.1f ? Flat(leapTo - leapFrom).normalized : heading;
        if (k >= 1f)
        {
            modelLift = 0f;
            if (circles.Count > 0 && circles[0].tg != null) circles[0].tg.Flash();
            Strike(leapTo, curAtk.radius, true);
            Residue(leapTo, curAtk.radius * 0.8f);
            foreach (var t in TruckEntity.All)
                if (t != null && t.IsAlive && InCircle(t, leapTo, curAtk.radius)) HurtTruck(t, curAtk.damage, leapTo, curAtk.effect, curAtk.effectTime);
            circles.Clear();
            FinishAttack();
        }
        return true;
    }

    bool TickBlink(float dt)
    {
        float vanishAt = curAtk.windup * 0.45f;
        if (attackT >= vanishAt && !blinkMoved)
        {
            blinkMoved = true;
            SetModelVisible(false);
            BossFx.Puff(Pos + Vector3.up * 2f, def.tint, 40, 8f, 1f, 0.8f, 0f, 1.5f);
            if (target != null)
            {
                Vector3 tf = target.transform.forward; tf.y = 0f; tf.Normalize();
                Vector3 np = target.transform.position - tf * 16f;
                if (ArenaActive)
                {
                    Vector3 off = Flat(np - ArenaCenter);
                    if (off.magnitude > ArenaRadius - def.collisionRadius - 3f) np = ArenaCenter + off.normalized * (ArenaRadius - def.collisionRadius - 3f);
                }
                np = ConstrainWorldPosition(np);
                TeleportTo(np);
                atkDir = Flat(target.transform.position - np).normalized;
                heading = atkDir;
                atkFrom = np;
                areaTg = BossFx.ConeTelegraph(np, atkDir, curAtk.angle, curAtk.length, curAtk.windup - attackT, new Color(1f, 0.2f, 0.1f));
            }
        }
        if (blinkMoved && !struck && attackT >= curAtk.windup * 0.75f && !model.GetComponentInChildren<Renderer>(true).enabled)
        {
            SetModelVisible(true);
            BossFx.Puff(Pos + Vector3.up * 2f, def.tint, 40, 8f, 1f, 0.8f, 0f, 1.5f);
        }
        if (!struck && attackT >= curAtk.windup)
        {
            struck = true; strikeFlash = 1f;
            SetModelVisible(true);
            if (areaTg != null) { areaTg.Flash(); areaTg = null; }
            Strike(Pos + atkDir * curAtk.length * 0.5f, curAtk.length * 0.4f, true);
            foreach (var t in TruckEntity.All)
                if (t != null && t.IsAlive && InCone(t, Pos, atkDir, curAtk.angle, curAtk.length)) HurtTruck(t, curAtk.damage, Pos, curAtk.effect, curAtk.effectTime);
        }
        if (struck && attackT >= curAtk.windup + 0.3f) FinishAttack();
        return true;
    }
}
