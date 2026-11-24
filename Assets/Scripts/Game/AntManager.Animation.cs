using UnityEngine;

public partial class AntManager
{
    // ---------- Visuals and animation ----------

    void PlaceVisual(Ant a, float dt)
    {
        Vector3 n = GroundNormal(a.position);
        Vector3 flatHead = Vector3.ProjectOnPlane(a.heading, Vector3.up);
        if (a.lifted && flatHead.sqrMagnitude > 1e-4f)
        {
            // Climbing over an obstacle: pitch the body along the real path (nose up going up, nose down coming off), up to a
            // near-vertical wall climb; the slerp below blends it in and out so level -> vertical is never a snap.
            flatHead.Normalize();
            float vy = a.velocity.y, h = Mathf.Max(Mathf.Sqrt(a.velocity.x * a.velocity.x + a.velocity.z * a.velocity.z), 1.5f);
            float pitch = Mathf.Clamp(Mathf.Atan2(vy, h) * Mathf.Rad2Deg, -75f, 75f);
            n = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flatHead)) * Vector3.up;
        }
        a.up = Vector3.Slerp(a.up, n, Mathf.Min(1f, 10f * dt));
        Vector3 fwd = Vector3.ProjectOnPlane(a.heading, a.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = a.heading;
        a.transform.SetPositionAndRotation(a.position + Vector3.up * a.yOffset, Quaternion.LookRotation(fwd, a.up));
    }

    // Locomotion blend by the real speed so the feet don't slide: Gait 0 idle, 1 walk, 2 run,
    // 3 sprint (if the model has one); MoveSpeed plays the clip faster / slower between and
    // beyond the native speeds. Turning
    // on the spot plays Turn_L / Turn_R at the real angular speed. Hurt / dying ants crawl
    // (Gait 0 idle, 1 crawl, clips built for Walk x 0.7 / x 0.4); a worker with loot uses the
    // Carry set.
    void Animate(Ant a, float dt)
    {
        if (a.animator == null) return;
        UpdateAnimatorRate(a, dt);
        if (a.actionTimer > 0f) return;
        var role = a.role;
        float v = a.speed;
        float w = a.angularSpeed;
        bool turning = v < 0.1f && Mathf.Abs(w) > 4f;
        bool carry = a.carryReady && a.condition == 0;
        if (turning && a.condition == 0 && !carry)
        {
            SetState(a, w > 0f ? StateTurnR : StateTurnL);
            a.animator.SetFloat(TurnSpeedParam, Mathf.Abs(w) / role.nativeTurnSpeed);
            return;
        }
        SetState(a, StateLoco);
        float walk = role.NativeWalk, run = role.NativeRun;
        float sprint = a.condition == 0 ? role.NativeSprint : 0f;
        if (a.condition > 0) walk = run = NativeCrawl(a);
        float gait, mul;
        if (turning) { gait = 1f; mul = 0.5f; }              // hurt / carrying: shuffle on the spot
        else if (v < 0.05f) { gait = 0f; mul = 1f; }
        else if (v < walk * 0.3f) { gait = v / (walk * 0.3f); mul = 0.3f; }
        else if (v <= walk) { gait = 1f; mul = v / walk; }
        else if (v < run) { gait = 1f + (v - walk) / (run - walk); mul = 1f; }
        else if (sprint <= run) { gait = a.condition > 0 ? 1f : 2f; mul = v / run; }
        else if (v < sprint) { gait = 2f + (v - run) / (sprint - run); mul = 1f; }
        else { gait = 3f; mul = v / sprint; }
        // The animator parameters are only pushed when they really changed (each call crosses into native code).
        if (Mathf.Abs(gait - a.lastGait) > 0.01f) { a.lastGait = gait; a.animator.SetFloat(GaitParam, gait); }
        if (Mathf.Abs(mul - a.lastMoveSpeed) > 0.02f) { a.lastMoveSpeed = mul; a.animator.SetFloat(MoveSpeedParam, mul); }
    }

    // Near ants: the Animator updates itself (and skips itself off screen, CullCompletely).
    // Far ants (LOD2 range): the Animator is disabled and advanced by hand every few frames
    // with the accumulated time, staggered by id; not at all while off screen.
    void UpdateAnimatorRate(Ant a, float dt)
    {
        bool far = false;
        Vector3 camPos = default;
        float dist = 0f;
        if (viewCamera != null && farAnimationInterval > 1)
        {
            if (animCamFrame != Time.frameCount) { animCamFrame = Time.frameCount; animCamPos = viewCamera.transform.position; }   // one native read per frame, not per ant
            camPos = animCamPos;
            dist = Vector3.Distance(camPos, a.position);
            far = a.role.Length * screenHeightFactor / Mathf.Max(dist, 0.1f) < farAnimationScreenHeight;
        }
        if (far != a.animFar)
        {
            a.animFar = far;
            // CullCompletely also vetoes the manual Update(dt) of a disabled Animator (renderers
            // of a LOD-swapped ant count as hidden): far ants froze in their first pose and slid.
            // Far ants are gated by the isVisible check below instead.
            a.animator.cullingMode = far ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullCompletely;
            a.animator.enabled = !far;
            a.animPending = 0f;
        }
        if (!far) return;
        a.animPending += dt;
        // The farther the ant, the rarer its manual animation step (a few pixels tall at 150 m+).
        int interval = Mathf.Min(farAnimationMaxInterval, farAnimationInterval + (int)(dist * farAnimationDistanceStep));
        if ((frame + a.id) % interval != 0) return;
        bool visible = false;
        for (int i = 0; i < a.renderers.Length && !visible; i++) visible = a.renderers[i].isVisible;
        if (visible) a.animator.Update(a.animPending);
        a.animPending = 0f;
    }

    // Speed of the hurt / dying clips (no sliding feet at it): a cripple walk, or Walk x factor.
    static float NativeCrawl(Ant a)
    {
        if (a.condition == 1 && a.cripple > 0) return a.role.NativeCripple;
        return a.role.NativeWalk * (a.condition == 1 ? HurtSpeedFactor : DyingSpeedFactor);
    }

    // Locomotion / attack come in sets: 0 whole, 1 hurt, 2 dying, 3 carrying (locomotion only),
    // 4.. hurt with a cripple walk (the attack is Attack_Hurt).
    int LocoKind(Ant a) => a.condition == 1 && a.cripple > 0 ? 3 + a.cripple : a.condition > 0 ? a.condition : a.carryReady ? 3 : 0;

    int StateKey(Ant a, int state) => state == StateLoco || state == StateAttack ? state | (LocoKind(a) << 8) : state;

    void SetState(Ant a, int state)
    {
        int key = StateKey(a, state);
        if (a.animState == key) return;
        a.animState = key;
        if (a.animator == null) return;
        int kind = LocoKind(a);
        int hash;
        switch (state)
        {
            case StateTurnL: hash = TurnLHash; break;
            case StateTurnR: hash = TurnRHash; break;
            case StateAttack: hash = a.condition == 0 ? AttackHash : a.condition == 1 ? AttackHurtHash : AttackDyingHash; break;
            case StateDeath: hash = DeathHash; break;
            case StateGrab: hash = GrabHash; break;
            case StateDrop: hash = DropHash; break;
            case StateJumpWindup: hash = JumpWindupHash; break;
            case StateJumpAir: hash = JumpAirHash; break;
            case StateJumpLand: hash = JumpLandHash; break;
            case StateAlert: hash = AlertHash; break;
            case StateShieldRaise: hash = ShieldRaiseHash; break;
            case StateHoldLow: hash = HoldLowHash; break;
            case StateHoldHigh: hash = HoldHighHash; break;
            case StateShieldLower: hash = ShieldLowerHash; break;
            case StateClimbUp: hash = ClimbUpHash; break;
            case StateClimbDown: hash = ClimbDownHash; break;
            case StateShieldBreak: hash = ShieldBreakHash; break;
            default: hash = kind == 0 ? LocomotionHash : kind == 1 ? HurtHash : kind == 2 ? DyingHash : kind == 3 ? CarryHash : CrippleHashes[kind - 4]; break;
        }
        a.animator.speed = state == StateAttack ? 1f / GiantAttackAnimSlow(a.role) : 1f;   // giants swing slower the bigger they are
        a.animator.CrossFadeInFixedTime(hash, crossFade, 0);
    }

    // Giants: Brute / Titan / Horror wait longer between bites and play the attack clip slower (bigger = slower).
    static float GiantAttackAnimSlow(AntRole r) => r.type == AntRoleType.Giant ? 1.4f : r.type == AntRoleType.GiantTitan ? 1.9f : r.type == AntRoleType.GiantHorror ? 2.5f : 1f;
    void PlayAttack(Ant a)
    {
        // Fighting drops the loot.
        if (a.carrying)
        {
            DropLootNow(a);
            a.carryLock = 6f;
        }
        a.actionTimer = (a.condition == 0 ? AttackClipLength : HurtAttackClipLength) * GiantAttackAnimSlow(a.role);
        a.moveSpeed = 0f;
        a.animState = -1;
        SetState(a, StateAttack);
        // Attack returns to Locomotion by itself: remember that (Attack_Hurt goes back to
        // Locomotion_Hurt: a cripple crossfades to its own walk afterwards).
        a.animState = a.condition == 1 && a.cripple > 0 ? -1 : StateKey(a, StateLoco);
        if (a.animator != null) { a.animator.SetFloat(GaitParam, 0f); a.lastGait = -1f; }
    }

    // A group noticed a truck (or was called in to help): the ant nearest to it and a couple of
    // others rear up and sound the alarm (Alert clip, on the spot, facing the truck) before
    // they run in.
    public void AlertGroup(AntGroup g, Vector3 towards)
    {
        Ant first = null;
        float best = float.MaxValue;
        for (int i = 0; i < g.ants.Count; i++)
        {
            Ant a = g.ants[i];
            if (!CanAlert(a)) continue;
            float d = FlatDistanceSq(a.position, towards);
            if (d < best)
            {
                best = d;
                first = a;
            }
        }
        if (first == null) return;
        PlayAlert(first);
        int extra = Mathf.Min(2, g.ants.Count / 6);
        for (int k = 0; k < extra; k++)
        {
            Ant o = g.ants[rng.Next(g.ants.Count)];
            if (CanAlert(o)) PlayAlert(o);
        }
    }

    static bool CanAlert(Ant a) => a.alive && a.animator != null && a.role.alertLength > 0f && a.condition == 0
        && a.emergeTimer <= 0f && a.jumpPhase == 0 && a.actionTimer <= 0f && !a.carrying;

    void PlayAlert(Ant a)
    {
        a.actionTimer = a.role.alertLength;
        a.moveSpeed = 0f;
        a.animState = -1;
        SetState(a, StateAlert);
        // Alert returns to Locomotion by itself: remember that.
        a.animState = StateKey(a, StateLoco);
        a.animator.SetFloat(GaitParam, 0f); a.lastGait = -1f;
    }

    void SetFlash(Ant a, bool on)
    {
        if (a.cube)
        {
            a.renderers[0].sharedMaterial = on ? cubeHitMaterial : cubeMaterials[(int)a.Role];
            if (!on) ApplyTint(a);
            return;
        }
        ApplyTint(a, on);
    }

    // Evolution colour (or the white hit flash) on the model.
    void ApplyTint(Ant a, bool flash = false)
    {
        if (a.renderers == null) return;
        if (a.cube)
        {
            if (a.tier > 0 && !flash) a.renderers[0].SetPropertyBlock(TierBlock(a));
            else a.renderers[0].SetPropertyBlock(null);
            return;
        }
        // Stripes are baked into per-tier textures (AntStripes): a material swap, the block only carries colour tints.
        if (!flash) AntStripes.Apply(a.renderers, a.tier, (a.GetHashCode() & 0x7fffffff) % StripeVariants);
        if (a.guard != null) { BossGuardLook.ApplyBody(a, a.eliteBlock, flash ? flashBlock : null); return; }
        var block = flash ? flashBlock : a.eliteBlock;
        foreach (var r in a.renderers) r.SetPropertyBlock(block);
    }

    // Exploder / leafcutter / burrower / spitter paint the whole model with a role colour (shared block); an evolved one
    // needs its tier stripes on top of that, so a (role block, tier, variant) copy is cached.
    MaterialPropertyBlock RoleStripeBlock(Ant a)
    {
        var src = a.eliteBlock;
        if (a.tier <= 0 || a.cube) return src;
        Color baseCol;
        if (src == exploderBlock) baseCol = new Color(1f, 0.6f, 0.2f);
        else if (src == leafBlock) baseCol = new Color(0.6f, 0.95f, 0.45f);
        else if (src == burrowerBlock) baseCol = new Color(0.8f, 0.6f, 0.4f);
        else if (src == spitterBlock) baseCol = new Color(0.75f, 1f, 0.3f);
        else return src;   // elite blocks already carry their stripes
        int variant = (a.GetHashCode() & 0x7fffffff) % StripeVariants;
        long key = ((long)(int)a.Role * 16 + a.tier) * 16 + variant;
        if (!roleStripeBlocks.TryGetValue(key, out var b))
        {
            b = new MaterialPropertyBlock();
            b.SetColor(BaseColorId, baseCol);
            SetStripes(b, a.tier, variant);
            roleStripeBlocks[key] = b;
        }
        return b;
    }

}
