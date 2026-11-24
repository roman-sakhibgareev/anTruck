using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Test aid (CLI eval / debug): ramps of several grades on the test polygon and a scripted full-throttle climb of each,
// logging speed, gear and rpm. Used to tune the automatic gearbox on slopes (DRIVING.md). Not part of the game flow.
public class RampTest : MonoBehaviour
{
    public static string Report = "";
    public static bool Running;
    static GameObject root;

    public static void Start(GameManager game, string chassis, float[] gradesDeg, float throttle = 1f, float runUp = 12f, float rampLength = 60f)
    {
        if (Running || game == null) return;
        var host = new GameObject("RampTestHost").AddComponent<RampTest>();
        host.StartCoroutine(host.Run(game, chassis, gradesDeg, throttle, runUp, rampLength));
    }

    static void BuildRamps(float[] grades, float runUp, float rampLength)
    {
        TestPolygon.Ensure();
        if (root != null) Destroy(root);
        root = new GameObject("RampTestRamps");
        Vector3 centre = TestPolygon.Centre;
        float y0 = centre.y;
        for (int i = 0; i < grades.Length; i++)
        {
            float x = centre.x - 150f + i * 30f;
            float a = grades[i] * Mathf.Deg2Rad;
            // The ramp surface starts at z = 0 on the polygon and rises along +z; a 40 m plateau follows.
            var ramp = Ps1Style.Primitive(PrimitiveType.Cube);
            ramp.transform.SetParent(root.transform, false);
            float len = rampLength / Mathf.Cos(a);
            ramp.transform.localScale = new Vector3(10f, 1f, len);
            Vector3 mid = new Vector3(x, y0 + Mathf.Sin(a) * len * 0.5f, centre.z + Mathf.Cos(a) * len * 0.5f);
            ramp.transform.rotation = Quaternion.Euler(-grades[i], 0f, 0f);
            // Top face of the box through the surface line: shift the centre down by half the thickness along the normal.
            ramp.transform.position = mid - ramp.transform.up * 0.5f;
            var plate = Ps1Style.Primitive(PrimitiveType.Cube);
            plate.transform.SetParent(root.transform, false);
            float top = y0 + Mathf.Tan(a) * rampLength;
            plate.transform.localScale = new Vector3(10f, 1f, 40f);
            plate.transform.position = new Vector3(x, top - 0.5f, centre.z + rampLength + 20f);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.sharedMaterial = ramp.GetComponent<Renderer>().sharedMaterial;
        }
    }

    IEnumerator Run(GameManager game, string chassis, float[] grades, float throttle, float runUp, float rampLength)
    {
        Running = true;
        var sb = new StringBuilder();
        var dbg = FindAnyObjectByType<DebugOptions>();
        var truck = game.LocalTruck;
        BuildRamps(grades, runUp, rampLength);
        if (!string.IsNullOrEmpty(chassis)) dbg.SetChassis(chassis);
        yield return new WaitForSecondsRealtime(0.5f);
        for (int i = 0; i < grades.Length; i++)
        {
            var car = truck.Car;
            float x = -150f + i * 30f;
            float a = grades[i] * Mathf.Deg2Rad;
            dbg.manualOverride = true; dbg.manualThrottle = 0f; dbg.manualSteer = 0f; dbg.manualBrake = true;
            // runUp < 0: a standing start on the slope itself (z = -runUp metres up the ramp), nose up.
            float sz = runUp < 0f ? -runUp : -runUp;
            float sy = runUp < 0f ? Mathf.Tan(a) * sz : 0f;
            dbg.TeleportTruck(TestPolygon.Centre + new Vector3(x, sy, sz), true);
            var rot = Quaternion.Euler(runUp < 0f ? -grades[i] : 0f, 0f, 0f);
            truck.transform.rotation = rot;
            var body = truck.GetComponent<Rigidbody>();
            body.rotation = rot; body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            yield return new WaitForSecondsRealtime(0.8f);
            dbg.manualBrake = false; dbg.manualThrottle = throttle;
            float t0 = Time.time, lastGear = 0, minSpeed = 999f, maxBack = 0f, stallT = 0f, topT = -1f, shiftSpeed = -1f;
            var gears = new StringBuilder();
            string lastLabel = "";
            float topZ = rampLength;
            float topY = TestPolygon.Height + Mathf.Tan(a) * rampLength;
            var trace = new StringBuilder();
            float nextTrace = 0f;
            while (Time.time - t0 < 40f)
            {
                yield return null;
                var p = truck.transform.position - TestPolygon.Centre;
                float fwd = Vector3.Dot(truck.GetComponent<Rigidbody>().linearVelocity, truck.transform.forward) * 3.6f;
                if (car.GearLabel != lastLabel)
                {
                    gears.Append($" {lastLabel}>{car.GearLabel}@{car.SpeedKmh:0.0}km/h z={p.z:0}");
                    lastLabel = car.GearLabel;
                }
                if (Time.time - t0 >= nextTrace)
                {
                    nextTrace += 0.5f;
                    trace.Append($"\n   t{Time.time - t0:0.0} z{p.z:0} {fwd:0.0}km/h g{car.GearLabel} rpm{car.Rpm:0}{(car.Shifting ? " S" : "")}");
                }
                if (p.z > 8f) minSpeed = Mathf.Min(minSpeed, fwd);
                maxBack = Mathf.Min(maxBack, fwd);
                if (p.z > topZ - 2f && topT < 0f) { topT = Time.time - t0; break; }
                if (Mathf.Abs(fwd) < 0.8f && Time.time - t0 > 3f) { stallT += Time.deltaTime; if (stallT > 3f) break; } else stallT = 0f;
                if (p.y < -5f) break;
            }
            string verdict = topT >= 0f ? $"TOP in {topT:0.0}s" : stallT > 3f ? "STALLED" : "TIMEOUT/fell";
            sb.Append($"\n{truck.Car.ModelName} grade {grades[i]:0}deg: {verdict}, min speed on ramp {minSpeed:0.0}, worst back {maxBack:0.0}; shifts:{gears}");
            if (System.Environment.GetEnvironmentVariable("RAMP_TRACE") == "1" || grades[i] >= 0) sb.Append(trace);
        }
        dbg.manualOverride = false; dbg.manualThrottle = 0f; dbg.manualBrake = false;
        Report = sb.ToString();
        Debug.Log("[RampTest]" + Report);
        if (root != null) Destroy(root);
        Running = false;
        Destroy(gameObject);
    }
}
