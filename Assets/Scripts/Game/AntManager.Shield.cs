using UnityEngine;

// The shield ant's part of AntManager (Docs/Design/SHIELD_ANT.md). The wall itself (who stands where,
// when it forms and falls) is AnthillSystem.Shield; this is what one ant does with its slot: walk
// there as a normal ant, then be posed by code (like the sitting queen) while the clip plays:
// Raise -> Hold_Low (bottom row), Climb_Up along a curve onto the backs of the ants below ->
// Hold_High (upper rows), Lower / Climb_Down to come off the wall, Break (stunned) when it falls.
public enum ShieldPhase { Free = 0, Raise = 1, Hold = 2, Lower = 3, ClimbUp = 4, ClimbDown = 5, Break = 6 }

public partial class AntManager
{
    const float RaiseTime = 0.8f, LowerTime = 0.8f;

    // Hill ants of this kind never leave their hill: the wall's slot, or a stroll at the door.
    // False = fight like an ordinary soldier (the hill is in all-hands defence).
    bool ShieldIntent(Ant a, Anthill hill, float dt, TruckEntity nearest, out Intent intent)
    {
        intent = default;
        if (hill.system.WallDissolved(hill)) return false;
        var slot = a.shieldSlot;
        if (slot != null && hill.wall != null && hill.wall.phase >= WallPhase.Form)
        {
            Vector3 goal = slot.row == 0 ? slot.pos : slot.staging;
            Vector3 to = Flat(goal - a.position);
            float dist = to.magnitude;
            if (dist > 0.3f)
            {
                float speed = Mathf.Min(a.role.RunSpeed, 0.6f + dist * 1.2f);
                intent = new Intent { move = to / dist * speed };
            }
            else
            {
                // Waiting for the ants below: face the shooter.
                TurnTowards(a, slot.dir, a.role.TurnSpeed * dt);
            }
            return true;
        }
        float guard = hill.radius + settings.guardRadius * 0.6f;
        intent = new Intent { move = Wander(a, dt, hill.position, guard) };
        return true;
    }

    // One posed ant. Returns true when it was handled (the normal update is skipped).
    bool UpdateShieldPose(Ant a, float dt)
    {
        var slot = a.shieldSlot;
        if (slot == null)
        {
            a.shieldPhase = 0;
            return false;
        }
        var s = settings;
        Vector3 pivot;
        a.shieldTimer += dt;
        float t = a.shieldDuration > 0f ? Mathf.Clamp01(a.shieldTimer / a.shieldDuration) : 1f;
        switch ((ShieldPhase)a.shieldPhase)
        {
            case ShieldPhase.Raise:
                pivot = slot.pos;
                SetState(a, StateShieldRaise);
                if (t >= 1f) { a.shieldPhase = (int)ShieldPhase.Hold; SetState(a, StateHoldLow); }
                break;
            case ShieldPhase.Hold:
                pivot = slot.Pivot(s.rowRise);
                if (slot.moving && slot.row == 0)
                {
                    // The wall is on the move: the bottom row walks (the others ride on it).
                    SetState(a, StateLoco);
                    a.animator.SetFloat(GaitParam, 1f);
                    a.animator.SetFloat(MoveSpeedParam, s.wallMoveSpeed / Mathf.Max(0.1f, a.role.NativeWalk));
                    a.lastGait = a.lastMoveSpeed = -1f;
                }
                else SetState(a, slot.row == 0 ? StateHoldLow : StateHoldHigh);
                break;
            case ShieldPhase.Lower:
                pivot = slot.pos;
                SetState(a, StateShieldLower);
                if (t >= 1f) EndShieldPose(a);
                break;
            case ShieldPhase.ClimbUp:
                pivot = Vector3.Lerp(a.shieldFrom, slot.Pivot(s.rowRise), t * t * (3f - 2f * t));
                SetState(a, StateClimbUp);
                if (t >= 1f) { a.shieldPhase = (int)ShieldPhase.Hold; SetState(a, StateHoldHigh); }
                break;
            case ShieldPhase.ClimbDown:
                pivot = Vector3.Lerp(a.shieldFrom, a.shieldTo, t * t * (3f - 2f * t));
                SetState(a, StateClimbDown);
                if (t >= 1f) EndShieldPose(a);
                break;
            default:   // Break: stunned; the ones high up drop in the first half second
                pivot = Vector3.Lerp(a.shieldFrom, a.shieldTo, Mathf.Clamp01(a.shieldTimer / 0.5f));
                SetState(a, StateShieldBreak);
                if (t >= 1f) EndShieldPose(a);
                break;
        }
        a.velocity = Vector3.zero;
        a.speed = a.moveSpeed = a.angularSpeed = 0f;
        a.heading = slot.dir;
        float ground = GroundHeight(pivot);
        a.position = new Vector3(pivot.x, ground, pivot.z);
        a.yOffset = Mathf.Max(0f, pivot.y - ground);
        a.up = Vector3.up;
        a.transform.SetPositionAndRotation(a.position + Vector3.up * a.yOffset, Quaternion.LookRotation(a.heading));
        UpdateAnimatorRate(a, dt);
        UpdateFlash(a, dt);
        return true;
    }

    void EndShieldPose(Ant a)
    {
        a.shieldPhase = 0;
        a.yOffset = 0f;
        a.animState = -1;   // back to Locomotion on the next Animate
    }

    // Wall system calls (the ant must be alive and in this slot).
    public void ShieldRaise(Ant a)
    {
        a.shieldPhase = (int)ShieldPhase.Raise;
        a.shieldTimer = 0f;
        a.shieldDuration = RaiseTime;
    }

    public void ShieldClimbUp(Ant a, Vector3 from, Vector3 to, float seconds)
    {
        a.shieldPhase = (int)ShieldPhase.ClimbUp;
        a.shieldTimer = 0f;
        a.shieldDuration = seconds;
        a.shieldFrom = from;
        a.shieldTo = to;
    }

    // Off the wall: the bottom row lowers its disc, the others climb down the way they came up.
    public void ShieldLower(Ant a, Vector3 stagingGround, float climbSeconds)
    {
        var slot = a.shieldSlot;
        if (slot == null) return;
        a.shieldTimer = 0f;
        if (slot.row == 0)
        {
            a.shieldPhase = (int)ShieldPhase.Lower;
            a.shieldDuration = LowerTime;
            return;
        }
        a.shieldPhase = (int)ShieldPhase.ClimbDown;
        a.shieldDuration = climbSeconds;
        a.shieldFrom = slot.Pivot(settings.rowRise);
        a.shieldTo = stagingGround;
    }

    // The wall broke: stunned for 'seconds' (the ones up in the pyramid fall to the ground first).
    public void ShieldBreak(Ant a, float seconds)
    {
        var slot = a.shieldSlot;
        if (slot == null) return;
        a.shieldTimer = 0f;
        a.shieldDuration = seconds;
        a.shieldFrom = a.shieldPhase == (int)ShieldPhase.Free ? slot.pos : a.position + Vector3.up * a.yOffset;
        a.shieldTo = slot.pos;
        a.shieldPhase = (int)ShieldPhase.Break;
    }

    // Back to ordinary life at once (the wall was given up).
    public void ShieldRelease(Ant a)
    {
        a.shieldSlot = null;
        if (a.shieldPhase != 0) EndShieldPose(a);
    }

    // A shot hit the ant's disc: a flash.
    public void HitFlash(Ant a)
    {
        if (!HitFlashEnabled || a == null || !a.alive) return;
        a.flashTimer = 0.08f;
        SetFlash(a, true);
    }

    // One hit on a shield ant's disc. True = the disc shatters now (after shieldHitsToShatter hits, or one hit of
    // shieldShatterHpMult x max health); the caller lets that hit through in full.
    public bool ShieldDiscHit(Ant a, float rawDamage, int hits = 1)
    {
        if (a == null || !a.alive || a.role.type != AntRoleType.Shield || a.discBroken || rawDamage <= 0f) return false;
        a.discHits += Mathf.Max(0, hits);
        bool shatter = a.discHits >= settings.shieldHitsToShatter || rawDamage >= a.maxHealth * settings.shieldShatterHpMult;
        if (shatter) SetDiscBroken(a);
        else if (!a.discCracked && a.discHits * 2 >= settings.shieldHitsToShatter) SetDisc(a, true);
        return shatter;
    }

    // The disc only covers the front: a hit from the sides or the back (source more than ShieldFrontHalfAngle
    // off the ant's heading) goes straight into the body at full damage and does not wear the disc down.
    const float ShieldFrontHalfAngle = 60f;
    bool ShieldFlanked(Ant a, int sourceId)
    {
        var src = sourceId != 0 ? TruckEntity.Find(sourceId) : null;
        if (src == null) return false;
        Vector3 to = src.transform.position - a.position;
        to.y = 0f;
        Vector3 fwd = a.heading;
        fwd.y = 0f;
        if (to.sqrMagnitude < 0.01f || fwd.sqrMagnitude < 0.01f) return false;
        return Vector3.Angle(fwd, to) > ShieldFrontHalfAngle;
    }

    public static bool IsShield(Ant a) => a.alive && a.role.type == AntRoleType.Shield;

    // The disc: whole or cracked (the model carries both, LODGroup picks the detail).
    void SetDisc(Ant a, bool cracked)
    {
        a.discCracked = cracked;
        if (a.renderers == null) return;
        for (int i = 0; i < a.renderers.Length; i++)
        {
            var r = a.renderers[i];
            if (r == null) continue;
            string n = r.name;
            if (n.StartsWith("Shield_Disc_Cracked")) r.enabled = cracked && !a.discBroken;
            else if (n.StartsWith("Shield_Disc")) r.enabled = !cracked && !a.discBroken;
        }
    }

    // The wall broke: the disc is gone for good (this ant is a plain soldier from now on).
    public void SetDiscBroken(Ant a)
    {
        if (!a.alive || a.role.type != AntRoleType.Shield || a.discBroken) return;
        a.discBroken = true;
        SetDisc(a, a.discCracked);
        BlastFx.Spawn(a.position + Vector3.up * 2f, 2.5f, new Color(0.6f, 0.55f, 0.45f));
    }

    public void SetDiscCracked(Ant a, bool cracked)
    {
        if (a.alive && a.role.type == AntRoleType.Shield && a.discCracked != cracked) SetDisc(a, cracked);
    }
}
