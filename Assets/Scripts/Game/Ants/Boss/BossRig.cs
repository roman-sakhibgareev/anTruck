using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

// Procedural animation of a boss model (Docs/Blender/BOSS_MODELS_BRIEF.md): the model is a hierarchy of rigid parts with identity
// rotations, so a leg is swung about the world-ish axes of its hip. Gait (alternating tripods), body bob, breathing, head look,
// jaws, wings and attack poses all come from here; BossActor feeds speed, look direction and the attack pose.
public class BossRig
{
    class Leg
    {
        public Transform hip, knee;
        public Quaternion hipRest, kneeRest;
        public Vector3 liftAxis;      // positive angle about it lowers the foot
        public float phase;
        public float length;
    }

    class Part
    {
        public Transform t;
        public Quaternion rest;
        public Vector3 restPos, restScale;
        public float sign = 1f;
    }

    readonly List<Leg> legs = new List<Leg>();
    readonly List<Part> jaws = new List<Part>(), arms = new List<Part>(), wings = new List<Part>(), necks = new List<Part>(), eyes = new List<Part>();
    Part body, head, gaster, tongue;
    float walkPhase, idleT;
    float poseBlend, strikeBlend;
    AtkPose pose;
    Vector3 bodyBase;
    float headYaw;

    static readonly Regex LegName = new Regex(@"^(?:Mod_)?Leg_?([LR])(\d)$");

    public float BodyHeight { get; private set; }
    public Transform BodyT => body != null ? body.t : null;
    public Transform HeadT => head != null ? head.t : null;
    public Transform Find(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    static Part MakePart(Transform t, float sign = 1f) => new Part { t = t, rest = t.localRotation, restPos = t.localPosition, restScale = t.localScale, sign = sign };

    public void Init(Transform root)
    {
        legs.Clear(); jaws.Clear(); arms.Clear(); wings.Clear(); necks.Clear(); eyes.Clear();
        body = head = gaster = tongue = null;
        var all = root.GetComponentsInChildren<Transform>(true);
        foreach (var t in all)
        {
            string n = t.name;
            if (n == "Body") body = MakePart(t);
            else if (n == "Head" || n == "Mod_Head") head = MakePart(t);
            else if (n == "Gaster") gaster = MakePart(t);
            else if (n == "Tongue") tongue = MakePart(t);
            else if (n.StartsWith("Neck")) necks.Add(MakePart(t));
            else if (n.StartsWith("Mandible_") || n.StartsWith("Fang_") || n.StartsWith("Mod_Fang")) jaws.Add(MakePart(t, t.localPosition.x >= 0f ? 1f : -1f));
            else if ((n.StartsWith("Arm_") || n.StartsWith("Blade_") || n.StartsWith("Mod_Blade")) && !n.EndsWith("_Low")) arms.Add(MakePart(t, t.localPosition.x >= 0f ? 1f : -1f));
            else if (n.StartsWith("Wing_") || n.StartsWith("Mod_Wing")) wings.Add(MakePart(t, t.localPosition.x >= 0f ? 1f : -1f));
            else if (n.StartsWith("Eye_")) eyes.Add(MakePart(t));
        }
        // Legs: hips are named, knees are the "_Low" child.
        foreach (var t in all)
        {
            var m = LegName.Match(t.name);
            if (!m.Success) continue;
            Transform knee = null;
            foreach (Transform c in t) if (c.name == t.name + "_Low") knee = c;
            if (knee == null) continue;
            var leg = new Leg { hip = t, knee = knee, hipRest = t.localRotation, kneeRest = knee.localRotation };
            // Horizontal direction the leg points to (in the hip's parent space, which has an identity-rotated frame like the hip itself).
            Vector3 d = knee.localPosition;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0001f) d = new Vector3(t.localPosition.x >= 0f ? 1f : -1f, 0f, 0f);
            d.Normalize();
            leg.liftAxis = Vector3.Cross(Vector3.up, d);
            leg.length = Mathf.Max(1f, knee.localPosition.magnitude + 1f);
            int side = m.Groups[1].Value == "L" ? 0 : 1;
            int idx = int.Parse(m.Groups[2].Value);
            leg.phase = ((idx + side) & 1) == 0 ? 0f : 0.5f;
            legs.Add(leg);
        }
        if (body != null) bodyBase = body.restPos;
        BodyHeight = body != null ? Mathf.Max(1f, body.restPos.y) : 2f;
    }

    public void SetPose(AtkPose p)
    {
        pose = p;
    }

    // speed: forward m/s; turn: deg/s; look: world direction the head follows (zero = straight);
    // windup 0..1 (attack wind-up progress), strike 0..1 (decaying kick after the blow); mood 0..1 = rage/hurt twitch.
    public void Tick(float dt, float speed, float turn, Vector3 look, float windup, float strike, float mood)
    {
        idleT += dt;
        poseBlend = Mathf.MoveTowards(poseBlend, windup, dt * 5f);
        strikeBlend = Mathf.MoveTowards(strikeBlend, strike, dt * 14f);
        float w = poseBlend, s = strikeBlend;

        // Gait.
        float stride = Mathf.Max(1.2f, BodyHeight * 1.1f);
        walkPhase += speed * dt / stride;
        float walkAmt = Mathf.Clamp01(speed / 1.2f);

        float bodyPitch = 0f, bodyRaise = 0f, bodyFwd = 0f, headPitch = 0f, armLift = 0f, armYaw = 0f, jawOpen = 0f, neckPitch = 0f, gasterScale = 1f, bodyYaw = 0f;
        switch (pose)
        {
            case AtkPose.RearUp: bodyPitch = -20f * w + 16f * s; bodyRaise = 0.5f * w - 0.4f * s; headPitch = -14f * w + 22f * s; jawOpen = w; break;
            case AtkPose.Lunge: bodyPitch = -7f * w + 15f * s; bodyFwd = -0.6f * w + 1.6f * s; headPitch = -10f * w + 20f * s; jawOpen = w; armLift = 25f * w - 30f * s; break;
            case AtkPose.ArmsUp: armLift = 60f * w - 40f * s; headPitch = -10f * w; bodyRaise = 0.3f * w; jawOpen = w * 0.7f; break;
            case AtkPose.Crouch: bodyRaise = -0.45f * w + 0.3f * s; bodyPitch = 4f * w - 10f * s; headPitch = 6f * w; break;
            case AtkPose.Spit: neckPitch = -26f * w + 24f * s; headPitch = -22f * w + 26f * s; gasterScale = 1f + 0.16f * w - 0.2f * s; jawOpen = Mathf.Max(w, s); bodyPitch = -6f * w + 6f * s; break;
            case AtkPose.Sweep: armLift = 25f * w; armYaw = -60f * w + 90f * s; bodyYaw = -14f * w + 22f * s; headPitch = -6f * w; jawOpen = w * 0.6f; break;
        }

        // Body: bob with the gait, breathing, pose.
        if (body != null && body.t != null)
        {
            float bob = Mathf.Sin(walkPhase * Mathf.PI * 4f) * 0.06f * walkAmt;
            float breath = Mathf.Sin(idleT * 1.6f) * 0.04f;
            body.t.localPosition = bodyBase + new Vector3(0f, bob + breath + bodyRaise, bodyFwd);
            float roll = Mathf.Sin(walkPhase * Mathf.PI * 2f) * 2.2f * walkAmt;
            float tilt = Mathf.Clamp(-speed * 0.15f, -3f, 0f) * 0f;
            float shake = mood * Mathf.Sin(idleT * 40f) * 1.2f;
            body.t.localRotation = body.rest * Quaternion.Euler(bodyPitch + tilt, bodyYaw + shake, roll);
        }
        if (gaster != null && gaster.t != null)
        {
            float sway = Mathf.Sin(idleT * 1.3f + 1f) * 3f + Mathf.Sin(walkPhase * Mathf.PI * 2f) * 2f * walkAmt;
            gaster.t.localRotation = gaster.rest * Quaternion.Euler(-bodyPitch * 0.3f, sway, 0f);
            float pulse = gasterScale + Mathf.Sin(idleT * 1.6f) * 0.025f + mood * 0.04f * Mathf.Sin(idleT * 12f);
            gaster.t.localScale = gaster.restScale * pulse;
        }
        // Head follows the target (yaw limited), plus pose pitch.
        if (head != null && head.t != null)
        {
            float targetYaw = 0f;
            if (look.sqrMagnitude > 0.01f && head.t.parent != null)
            {
                Vector3 local = head.t.parent.InverseTransformDirection(look);
                targetYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55f, 55f);
            }
            headYaw = Mathf.MoveTowards(headYaw, targetYaw, 220f * dt);
            head.t.localRotation = head.rest * Quaternion.Euler(headPitch + Mathf.Sin(idleT * 0.9f) * 2f, headYaw + Mathf.Sin(idleT * 1.7f) * 3f, 0f);
        }
        for (int i = 0; i < necks.Count; i++)
        {
            float k = i == 0 ? 1f : 0.6f;
            necks[i].t.localRotation = necks[i].rest * Quaternion.Euler(neckPitch * k + Mathf.Sin(idleT * 1.1f + i) * 2.5f, Mathf.Sin(idleT * 0.8f + i) * 4f, 0f);
        }
        if (tongue != null) tongue.t.localRotation = tongue.rest * Quaternion.Euler(Mathf.Sin(idleT * 5f) * 8f + jawOpen * 10f, Mathf.Sin(idleT * 3f) * 10f, 0f);
        // Jaws snap open on a wind-up and idle-chatter.
        for (int i = 0; i < jaws.Count; i++)
        {
            float chatter = Mathf.Max(0f, Mathf.Sin(idleT * 3f + i * 1.7f)) * 5f;
            jaws[i].t.localRotation = jaws[i].rest * Quaternion.Euler(0f, jaws[i].sign * (jawOpen * 28f + chatter), 0f);
        }
        // Arms / blades / claws.
        for (int i = 0; i < arms.Count; i++)
        {
            var a = arms[i];
            float swing = Mathf.Sin(idleT * 1.2f + i * 2f) * 4f + Mathf.Sin(walkPhase * Mathf.PI * 2f + i * Mathf.PI) * 6f * walkAmt;
            a.t.localRotation = a.rest * Quaternion.Euler(-armLift + swing * 0.4f, a.sign * armYaw + swing * 0.5f, 0f);
        }
        for (int i = 0; i < wings.Count; i++)
        {
            float flap = Mathf.Sin(idleT * (3f + mood * 14f)) * (4f + mood * 10f);
            wings[i].t.localRotation = wings[i].rest * Quaternion.Euler(0f, 0f, wings[i].sign * (flap + w * 14f));
        }
        for (int i = 0; i < eyes.Count; i++)
        {
            float pulse = 1f + Mathf.Sin(idleT * 2.2f + i * 0.9f) * 0.08f + w * 0.2f + mood * 0.15f;
            eyes[i].t.localScale = eyes[i].restScale * pulse;
        }

        // Legs.
        for (int i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            float ph = (walkPhase + leg.phase) % 1f;
            float swingCycle = Mathf.Sin(ph * Mathf.PI * 2f);           // -1..1: forward / back
            float lift = Mathf.Max(0f, Mathf.Cos(ph * Mathf.PI * 2f));   // foot up while it swings forward
            float yaw = swingCycle * 24f * walkAmt;
            float up = lift * 26f * walkAmt;
            float knee = lift * 34f * walkAmt;
            // Pose: front legs rear up / crouch bends all legs.
            if (pose == AtkPose.RearUp && i < 2) { up += 40f * w; knee += 30f * w; }
            if (pose == AtkPose.Crouch) { knee += 12f * w; up -= 6f * w; }
            leg.hip.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-up, leg.liftAxis) * leg.hipRest;
            leg.knee.localRotation = Quaternion.AngleAxis(knee, leg.liftAxis) * leg.kneeRest;
        }
    }

    public void ResetPose()
    {
        poseBlend = strikeBlend = 0f;
        pose = AtkPose.None;
    }
}
