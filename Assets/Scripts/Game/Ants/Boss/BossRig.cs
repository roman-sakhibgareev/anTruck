using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

// Procedural animation of a boss model (Docs/Blender/BOSS_MODELS_BRIEF.md): the model is a hierarchy of rigid parts with identity
// rotations, so a leg is swung about the world-ish axes of its hip. Gait (stance/swing with footfalls, stepping in place on turns),
// body bob / lean / flinch, breathing, head look, jaws, forearms, wings, sacs, attack poses and the death curl all come from here;
// BossActor feeds speed, turn rate, look direction and the attack pose.
public class BossRig
{
    class Leg
    {
        public Transform hip, knee;
        public Quaternion hipRest, kneeRest;
        public Vector3 liftAxis;      // positive angle about it lowers the foot
        public Vector3 footLocal;     // foot tip in knee space
        public float phase;
        public float reach;           // horizontal hip -> foot distance, model units
        public float yawSign;         // sign that moves the foot forward (+Z) for a positive swing
        public bool front;
        public bool swinging;
        public float fidget;          // 1 -> 0 while the leg taps in place
    }

    class Part
    {
        public Transform t;
        public Quaternion rest;
        public Vector3 restPos, restScale;
        public float sign = 1f;
        public Part low;              // forearm ("_Low" child) of an arm
    }

    readonly List<Leg> legs = new List<Leg>();
    readonly List<Part> jaws = new List<Part>(), arms = new List<Part>(), wings = new List<Part>(), necks = new List<Part>(),
        eyes = new List<Part>(), sacs = new List<Part>();
    Part body, head, gaster, tongue;
    Transform root;
    float walkPhase, idleT, walkAmt, turnAmt;
    float poseBlend, strikeBlend;
    AtkPose pose;
    Vector3 bodyBase;
    float headYaw, glanceYaw, glanceT, fidgetT;
    float lastSpeed, accelS, turnS, gasterYaw;
    Vector2 flinch, flinchV;          // x = pitch, y = roll (degrees), damped spring
    float dip, dipV;                  // body drop spring (footfalls of heavy legs, flinch)
    float turnRadius = 2f;
    float dieT = -1f;

    static readonly Regex LegName = new Regex(@"^(?:Mod_)?Leg_?([LR])(\d)$");
    const float SwingFrac = 0.38f;    // share of the step cycle a foot spends in the air

    public float BodyHeight { get; private set; }
    public Transform BodyT => body != null ? body.t : null;
    public Transform HeadT => head != null ? head.t : null;
    // A foot came down: world position, 0..1 weight (leg size relative to the biggest leg).
    public System.Action<Vector3, float> OnFootfall;

    public Transform Find(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Part MakePart(Transform t, float sign = 1f) => new Part { t = t, rest = t.localRotation, restPos = t.localPosition, restScale = t.localScale, sign = sign };

    public void Init(Transform root)
    {
        this.root = root;
        legs.Clear(); jaws.Clear(); arms.Clear(); wings.Clear(); necks.Clear(); eyes.Clear(); sacs.Clear();
        body = head = gaster = tongue = null;
        dieT = -1f;
        var all = root.GetComponentsInChildren<Transform>(true);
        foreach (var t in all)
        {
            string n = t.name;
            if (n == "Body") body = MakePart(t);
            else if (n == "Head" || (n == "Mod_Head" && (t.parent == null || t.parent.name != "Head"))) head = MakePart(t);
            else if (n == "Gaster") gaster = MakePart(t);
            else if (n == "Tongue") tongue = MakePart(t);
            else if (n.StartsWith("Neck")) necks.Add(MakePart(t));
            else if (n.StartsWith("Mandible_") || n.StartsWith("Fang_") || n.StartsWith("Mod_Fang")) jaws.Add(MakePart(t, t.localPosition.x >= 0f ? 1f : -1f));
            else if ((n.StartsWith("Arm_") || n.StartsWith("Blade_") || n.StartsWith("Mod_Blade")) && !n.EndsWith("_Low")
                && (t.parent == null || !t.parent.name.EndsWith("_Low")))
            {
                var a = MakePart(t, t.localPosition.x >= 0f ? 1f : -1f);
                foreach (Transform c in t) if (c.name == n + "_Low") a.low = MakePart(c);
                arms.Add(a);
            }
            else if (n.StartsWith("Wing_") || n.StartsWith("Mod_Wing")) wings.Add(MakePart(t, t.localPosition.x >= 0f ? 1f : -1f));
            else if (n.StartsWith("Eye_")) eyes.Add(MakePart(t));
            else if (n.StartsWith("Mod_Sac") || n.StartsWith("Mod_Spin") || n == "Mod_Brood") sacs.Add(MakePart(t));
        }
        // Legs: hips are named, knees are the "_Low" child.
        float maxReach = 0.01f, sumR = 0f;
        foreach (var t in all)
        {
            var m = LegName.Match(t.name);
            if (!m.Success) continue;
            Transform knee = null;
            foreach (Transform c in t) if (c.name == t.name + "_Low") knee = c;
            if (knee == null) continue;
            var leg = new Leg { hip = t, knee = knee, hipRest = t.localRotation, kneeRest = knee.localRotation };
            Vector3 foot = FootTip(knee);
            leg.footLocal = knee.InverseTransformPoint(foot);
            // Horizontal direction the leg points to, in model space (every node has an identity-rotated frame).
            Vector3 d = root.InverseTransformPoint(foot) - root.InverseTransformPoint(t.position);
            d.y = 0f;
            leg.reach = Mathf.Max(0.5f, d.magnitude);
            if (d.sqrMagnitude < 0.0001f) d = new Vector3(t.localPosition.x >= 0f ? 1f : -1f, 0f, 0f);
            d.Normalize();
            leg.liftAxis = Vector3.Cross(Vector3.up, d);
            leg.yawSign = d.x >= 0f ? -1f : 1f;
            int side = m.Groups[1].Value == "L" ? 0 : 1;
            int idx = int.Parse(m.Groups[2].Value);
            leg.front = idx == 1;
            // Alternating groups, plus a small wave from front to back so the feet do not land in one frame.
            leg.phase = (((idx + side) & 1) == 0 ? 0f : 0.5f) + (idx - 1) * 0.05f;
            maxReach = Mathf.Max(maxReach, leg.reach);
            Vector3 hp = root.InverseTransformPoint(t.position); hp.y = 0f;
            sumR += hp.magnitude + leg.reach;
            legs.Add(leg);
        }
        foreach (var l in legs) l.reach = Mathf.Max(l.reach, 0.5f);
        legWeightRef = maxReach;
        if (legs.Count > 0) turnRadius = sumR / legs.Count;
        if (body != null) bodyBase = body.restPos;
        BodyHeight = body != null ? Mathf.Max(1f, body.restPos.y) : 2f;
    }

    float legWeightRef = 1f;

    // Lowest point of the lower leg: the claw tip (meshes are readable; bounds as the fallback).
    static Vector3 FootTip(Transform knee)
    {
        Vector3 best = knee.position; float y = float.MaxValue;
        foreach (var mf in knee.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null) continue;
            if (mesh.isReadable)
            {
                var v = mesh.vertices; var tr = mf.transform;
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 w = tr.TransformPoint(v[i]);
                    if (w.y < y) { y = w.y; best = w; }
                }
            }
            else
            {
                var r = mf.GetComponent<Renderer>();
                if (r != null && r.bounds.min.y < y) { y = r.bounds.min.y; best = new Vector3(r.bounds.center.x, y, r.bounds.center.z); }
            }
        }
        return best;
    }

    // A module broke off as a physics gib: stop animating it and everything under it.
    public void Release(Transform node)
    {
        if (node == null) return;
        legs.RemoveAll(l => l.hip == null || l.hip.IsChildOf(node));
        Prune(jaws, node); Prune(arms, node); Prune(wings, node); Prune(necks, node); Prune(eyes, node); Prune(sacs, node);
        foreach (var a in arms) if (a.low != null && (a.low.t == null || a.low.t.IsChildOf(node))) a.low = null;
        if (head != null && head.t != null && head.t.IsChildOf(node)) head = null;
        if (gaster != null && gaster.t != null && gaster.t.IsChildOf(node)) gaster = null;
        if (tongue != null && tongue.t != null && tongue.t.IsChildOf(node)) tongue = null;
    }

    static void Prune(List<Part> list, Transform node) => list.RemoveAll(p => p.t == null || p.t.IsChildOf(node));

    public void SetPose(AtkPose p)
    {
        pose = p;
    }

    // A hit that the boss feels: it rocks away from the blow (world direction the blow travels) and sags for a moment.
    public void Flinch(Vector3 worldDir, float strength)
    {
        if (root == null) return;
        Vector3 l = root.InverseTransformDirection(worldDir); l.y = 0f;
        if (l.sqrMagnitude < 0.0001f) l = Vector3.back;
        l.Normalize();
        flinchV += new Vector2(-l.z, -l.x) * (95f * strength);
        dipV -= 2.2f * strength;
    }

    // speed: forward m/s; turn: deg/s; look: world direction the head follows (zero = nothing to look at);
    // windup 0..1 (attack wind-up progress), strike 0..1 (decaying kick after the blow); mood 0..1 = rage/hurt twitch.
    public void Tick(float dt, float speed, float turn, Vector3 look, float windup, float strike, float mood)
    {
        if (dt <= 0f) return;
        idleT += dt;
        poseBlend = Mathf.MoveTowards(poseBlend, windup, dt * 5f);
        strikeBlend = Mathf.MoveTowards(strikeBlend, strike, dt * 14f);
        float w = poseBlend * poseBlend * (3f - 2f * poseBlend), s = strikeBlend;

        // Gait: the legs step for forward motion and for turning on the spot.
        float stride = Mathf.Max(1.2f, BodyHeight * 1.1f);
        float turnSpeed = Mathf.Abs(turn) * Mathf.Deg2Rad * turnRadius * 0.5f;
        float eff = Mathf.Max(Mathf.Abs(speed), turnSpeed);
        walkPhase += eff * dt / stride;
        walkAmt = Mathf.MoveTowards(walkAmt, Mathf.Clamp01(eff / 1.2f), dt * 4f);
        float fwdAmt = Mathf.Clamp01(Mathf.Abs(speed) / 1.2f);
        turnAmt = Mathf.MoveTowards(turnAmt, Mathf.Clamp01(turnSpeed / 1.2f) * (1f - 0.6f * fwdAmt) * Mathf.Sign(turn), dt * 5f);
        float k6 = 1f - Mathf.Exp(-6f * dt);
        accelS = Mathf.Lerp(accelS, (speed - lastSpeed) / dt, k6);
        lastSpeed = speed;
        turnS = Mathf.Lerp(turnS, turn, k6);

        // Springs: flinch rock and body dip.
        flinchV += (-flinch * 90f - flinchV * 9f) * dt;
        flinch += flinchV * dt;
        dipV += (-dip * 70f - dipV * 10f) * dt;
        dip += dipV * dt;

        float bodyPitch = 0f, bodyRaise = 0f, bodyFwd = 0f, headPitch = 0f, armLift = 0f, armYaw = 0f, foreArm = 0f, jawOpen = 0f, neckPitch = 0f,
            gasterScale = 1f, bodyYaw = 0f, sacSwell = 0f, wingSpread = 0f, gasterPitch = 0f;
        switch (pose)
        {
            case AtkPose.RearUp: bodyPitch = -20f * w + 16f * s; bodyRaise = 0.5f * w - 0.4f * s; headPitch = -14f * w + 22f * s; jawOpen = w; wingSpread = 20f * w; break;
            case AtkPose.Lunge: bodyPitch = -7f * w + 15f * s; bodyFwd = -0.6f * w + 1.6f * s; headPitch = -10f * w + 20f * s; jawOpen = w - s; armLift = 25f * w - 30f * s; foreArm = -20f * w + 35f * s; break;
            case AtkPose.ArmsUp: armLift = 60f * w - 40f * s; foreArm = 20f * w; headPitch = -10f * w; bodyRaise = 0.3f * w; jawOpen = w * 0.7f; wingSpread = 28f * w; gasterPitch = -8f * w; break;
            case AtkPose.Crouch: bodyRaise = -0.45f * w + 0.3f * s; bodyPitch = 4f * w - 10f * s; headPitch = 6f * w; gasterPitch = -14f * w + 10f * s; sacSwell = 0.1f * w - 0.15f * s; break;
            case AtkPose.Spit: neckPitch = -26f * w + 24f * s; headPitch = -22f * w + 26f * s; gasterScale = 1f + 0.16f * w - 0.2f * s; jawOpen = Mathf.Max(w, s); bodyPitch = -6f * w + 6f * s; sacSwell = 0.14f * w - 0.2f * s; bodyFwd = -0.25f * w + 0.4f * s; break;
            case AtkPose.Sweep: armLift = 25f * w; armYaw = -60f * w + 90f * s; foreArm = -30f * w + 50f * s; bodyYaw = -14f * w + 22f * s; headPitch = -6f * w; jawOpen = w * 0.6f; break;
        }

        // Body: bob with the gait, breathing, weight shift at rest, lean into acceleration and turns, flinch.
        float idle = 1f - walkAmt;
        float bob = Mathf.Sin(walkPhase * Mathf.PI * 4f) * 0.07f * walkAmt;
        float breath = Mathf.Sin(idleT * 1.6f) * 0.04f;
        float bodyDy = bob + breath + bodyRaise + dip * 0.25f * BodyHeight;
        if (body != null && body.t != null)
        {
            float shiftX = Mathf.Sin(idleT * 0.55f) * 0.05f * BodyHeight * idle;
            body.t.localPosition = bodyBase + new Vector3(shiftX, bodyDy, bodyFwd);
            float roll = Mathf.Sin(walkPhase * Mathf.PI * 2f) * 2.4f * walkAmt + Mathf.Sin(idleT * 0.55f) * 1.4f * idle
                         - Mathf.Clamp(turnS * 0.05f, -6f, 6f) * fwdAmt;
            float lean = Mathf.Clamp(accelS * 0.9f, -6f, 6f);
            float shake = mood * Mathf.Sin(idleT * 40f) * 1.2f;
            float sway = Mathf.Sin(walkPhase * Mathf.PI * 2f + 0.8f) * 1.6f * walkAmt;
            body.t.localRotation = body.rest * Quaternion.Euler(bodyPitch + lean + flinch.x, bodyYaw + shake + sway, roll + flinch.y);
        }
        // Gaster / tail: lags behind a turn, sways, breathes.
        if (gaster != null && gaster.t != null)
        {
            gasterYaw = Mathf.Lerp(gasterYaw, Mathf.Clamp(-turnS * 0.16f, -20f, 20f), 1f - Mathf.Exp(-3f * dt));
            float sway = Mathf.Sin(idleT * 1.3f + 1f) * 3f + Mathf.Sin(walkPhase * Mathf.PI * 2f + 1.6f) * 3.5f * walkAmt;
            float bounce = Mathf.Sin(walkPhase * Mathf.PI * 4f + 1.2f) * 1.6f * walkAmt;
            gaster.t.localRotation = gaster.rest * Quaternion.Euler(-bodyPitch * 0.3f + gasterPitch + bounce - flinch.x * 0.5f, sway + gasterYaw, 0f);
            float pulse = gasterScale + Mathf.Sin(idleT * 1.6f) * 0.025f + mood * 0.04f * Mathf.Sin(idleT * 12f);
            gaster.t.localScale = gaster.restScale * pulse;
        }
        // Head follows the target (yaw limited) or glances around when there is nothing to look at; the necks share the turn.
        float neckYaw = 0f;
        if (head != null && head.t != null)
        {
            float targetYaw;
            if (look.sqrMagnitude > 0.01f && head.t.parent != null)
            {
                Vector3 local = root.InverseTransformDirection(look);
                targetYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55f, 55f);
            }
            else
            {
                glanceT -= dt;
                if (glanceT <= 0f) { glanceT = Random.Range(1.6f, 4.5f); glanceYaw = Random.Range(-38f, 38f); }
                targetYaw = glanceYaw;
            }
            headYaw = Mathf.Lerp(headYaw, targetYaw, 1f - Mathf.Exp(-5f * dt));
            float share = necks.Count > 0 ? 0.6f : 1f;
            neckYaw = necks.Count > 0 ? headYaw * 0.4f / necks.Count : 0f;
            float nod = Mathf.Sin(walkPhase * Mathf.PI * 4f + 0.6f) * 2.5f * walkAmt;
            head.t.localRotation = head.rest * Quaternion.Euler(headPitch + nod + Mathf.Sin(idleT * 0.9f) * 2f - flinch.x * 0.6f, headYaw * share + Mathf.Sin(idleT * 1.7f) * 3f, -flinch.y * 0.5f);
        }
        for (int i = 0; i < necks.Count; i++)
        {
            float k = i == 0 ? 1f : 0.6f;
            necks[i].t.localRotation = necks[i].rest * Quaternion.Euler(neckPitch * k + Mathf.Sin(idleT * 1.1f + i) * 2.5f + Mathf.Sin(walkPhase * Mathf.PI * 4f - i) * 2f * walkAmt,
                neckYaw + Mathf.Sin(idleT * 0.8f + i) * 4f, 0f);
        }
        if (tongue != null && tongue.t != null) tongue.t.localRotation = tongue.rest * Quaternion.Euler(Mathf.Sin(idleT * 5f) * 8f + jawOpen * 10f, Mathf.Sin(idleT * 3f) * 10f, 0f);
        // Jaws gape on a wind-up, snap shut on the blow, chatter at rest.
        for (int i = 0; i < jaws.Count; i++)
        {
            float chatter = Mathf.Max(0f, Mathf.Sin(idleT * 3f + i * 1.7f)) * 5f + mood * Mathf.Max(0f, Mathf.Sin(idleT * 17f + i)) * 6f;
            jaws[i].t.localRotation = jaws[i].rest * Quaternion.Euler(0f, jaws[i].sign * (Mathf.Max(0f, jawOpen) * 30f + chatter - s * 6f), 0f);
        }
        // Arms / blades / claws, with the forearm.
        for (int i = 0; i < arms.Count; i++)
        {
            var a = arms[i];
            float swing = Mathf.Sin(idleT * 1.2f + i * 2f) * 4f + Mathf.Sin(walkPhase * Mathf.PI * 2f + i * Mathf.PI) * 7f * walkAmt;
            a.t.localRotation = a.rest * Quaternion.Euler(-armLift + swing * 0.4f - flinch.x * 0.4f, a.sign * armYaw + swing * 0.5f, 0f);
            if (a.low != null && a.low.t != null)
            {
                float flex = Mathf.Sin(idleT * 0.9f + i * 1.3f) * 5f + Mathf.Max(0f, Mathf.Sin(idleT * 0.37f + i * 2.1f) - 0.93f) * 260f;   // rare claw snap
                a.low.t.localRotation = a.low.rest * Quaternion.Euler(-foreArm - flex, 0f, 0f);
            }
        }
        for (int i = 0; i < wings.Count; i++)
        {
            float buzz = (mood + w) * Mathf.Sin(idleT * 55f + i) * 3f;
            float flap = Mathf.Sin(idleT * 3f + i * 0.7f) * 4f;
            wings[i].t.localRotation = wings[i].rest * Quaternion.Euler(-wingSpread * 0.5f, 0f, wings[i].sign * (flap + buzz + wingSpread));
        }
        for (int i = 0; i < eyes.Count; i++)
        {
            float pulse = 1f + Mathf.Sin(idleT * 2.2f + i * 0.9f) * 0.08f + w * 0.2f + mood * 0.15f;
            eyes[i].t.localScale = eyes[i].restScale * pulse;
        }
        for (int i = 0; i < sacs.Count; i++)
        {
            float pulse = 1f + Mathf.Sin(idleT * 2f + i * 1.9f) * 0.035f + sacSwell + mood * 0.03f * Mathf.Sin(idleT * 9f + i);
            sacs[i].t.localScale = sacs[i].restScale * pulse;
            sacs[i].t.localRotation = sacs[i].rest * Quaternion.Euler(Mathf.Sin(walkPhase * Mathf.PI * 4f + i) * 3f * walkAmt, 0f, Mathf.Sin(idleT * 1.4f + i * 2f) * 2f);
        }

        // Legs. At rest one leg now and then lifts and taps.
        fidgetT -= dt;
        if (fidgetT <= 0f && legs.Count > 0)
        {
            fidgetT = Random.Range(1.8f, 5f);
            if (walkAmt < 0.1f) legs[Random.Range(0, legs.Count)].fidget = 1f;
        }
        float fwdSign = speed >= 0f ? 1f : -1f;
        for (int i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            if (leg.hip == null || leg.knee == null) continue;
            float ph = Mathf.Repeat(walkPhase + leg.phase, 1f);
            float sw, lift;
            bool swinging = ph < SwingFrac;
            if (swinging) { float t = ph / SwingFrac; sw = -1f + 2f * (t * t * (3f - 2f * t)); lift = Mathf.Sin(t * Mathf.PI); }
            else { sw = 1f - 2f * (ph - SwingFrac) / (1f - SwingFrac); lift = 0f; }
            if (leg.swinging && !swinging && walkAmt > 0.35f)
            {
                float weight = leg.reach / legWeightRef;
                OnFootfall?.Invoke(leg.knee.TransformPoint(leg.footLocal), weight);
                dipV -= 0.25f * weight * walkAmt;
            }
            leg.swinging = swinging;

            float yaw = sw * (22f * fwdAmt * fwdSign * leg.yawSign + 13f * turnAmt);
            float up = lift * 24f * walkAmt;
            float knee = lift * 30f * walkAmt;
            if (leg.fidget > 0f)
            {
                leg.fidget = Mathf.Max(0f, leg.fidget - dt * 2.2f);
                float f = Mathf.Sin(leg.fidget * Mathf.PI) * (1f - walkAmt);
                up += 16f * f; knee += 22f * f;
            }
            // Pose: front legs rear up / crouch bends all legs.
            if (pose == AtkPose.RearUp && leg.front) { up += 40f * w - 25f * s; knee += 30f * w; }
            if (pose == AtkPose.Crouch) knee += 12f * w;
            // The body moved up or down: the legs reach so the feet stay near the ground.
            float comp = Mathf.Atan2(bodyDy, leg.reach) * Mathf.Rad2Deg;
            leg.hip.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-up + comp, leg.liftAxis) * leg.hipRest;
            leg.knee.localRotation = Quaternion.AngleAxis(knee - comp * 0.5f, leg.liftAxis) * leg.kneeRest;
        }
    }

    public void ResetPose()
    {
        poseBlend = strikeBlend = 0f;
        pose = AtkPose.None;
    }

    // Death: the legs buckle and curl over the body, the head and jaws drop, the gaster deflates; a few last twitches.
    public void TickDeath(float dt)
    {
        if (dieT < 0f) dieT = 0f;
        dieT += dt;
        idleT += dt;
        float k = Mathf.Clamp01(dieT / 1.6f);
        float e = 1f - (1f - k) * (1f - k);                         // ease out
        float twitch = Mathf.Max(0f, 1f - dieT / 4f);
        if (body != null && body.t != null)
            body.t.localRotation = Quaternion.Slerp(body.t.localRotation, body.rest * Quaternion.Euler(6f, 0f, 0f), 1f - Mathf.Exp(-4f * dt));
        if (head != null && head.t != null)
            head.t.localRotation = Quaternion.Slerp(head.t.localRotation, head.rest * Quaternion.Euler(28f, 12f, 8f), 1f - Mathf.Exp(-3f * dt));
        for (int i = 0; i < necks.Count; i++)
            necks[i].t.localRotation = Quaternion.Slerp(necks[i].t.localRotation, necks[i].rest * Quaternion.Euler(16f, 0f, 0f), 1f - Mathf.Exp(-3f * dt));
        if (gaster != null && gaster.t != null)
        {
            gaster.t.localScale = Vector3.Lerp(gaster.t.localScale, gaster.restScale * 0.86f, 1f - Mathf.Exp(-2f * dt));
            gaster.t.localRotation = Quaternion.Slerp(gaster.t.localRotation, gaster.rest * Quaternion.Euler(10f, 0f, 0f), 1f - Mathf.Exp(-3f * dt));
        }
        for (int i = 0; i < jaws.Count; i++)
            jaws[i].t.localRotation = jaws[i].rest * Quaternion.Euler(0f, jaws[i].sign * (26f * e + twitch * Mathf.Sin(idleT * 23f + i) * 5f), 0f);
        for (int i = 0; i < arms.Count; i++)
        {
            arms[i].t.localRotation = Quaternion.Slerp(arms[i].t.localRotation, arms[i].rest * Quaternion.Euler(30f, 0f, 0f), 1f - Mathf.Exp(-3f * dt));
            if (arms[i].low != null && arms[i].low.t != null)
                arms[i].low.t.localRotation = Quaternion.Slerp(arms[i].low.t.localRotation, arms[i].low.rest * Quaternion.Euler(25f, 0f, 0f), 1f - Mathf.Exp(-3f * dt));
        }
        for (int i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            if (leg.hip == null || leg.knee == null) continue;
            float tw = twitch * Mathf.Sin(idleT * (19f + i * 3f) + i) * 5f;
            // Buckle first (knees give way), then curl up.
            float up = -18f * Mathf.Sin(k * Mathf.PI) + 38f * e * e + tw;
            float knee = 62f * e + tw;
            leg.hip.localRotation = Quaternion.AngleAxis(-up, leg.liftAxis) * leg.hipRest;
            leg.knee.localRotation = Quaternion.AngleAxis(knee, leg.liftAxis) * leg.kneeRest;
        }
    }
}
