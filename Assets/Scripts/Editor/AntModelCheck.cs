using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools > Truck Prototype > Check Ant Models: checks every imported ant / anthill FBX and
// prints a report. Ants: root scale, facing (+Z like the trucks), feet on the ground, every
// clip sampled frame by frame for distortions (bone lengths must stay as in the bind pose,
// no NaN, the mesh stays on / above the ground) and the stride speed of the planted feet in
// Walk / Run / Sprint / Turn (to compare with the README speeds). Anthills: scale, ground contact,
// the expected children and spawn points facing away from the hill.
public static class AntModelCheck
{
    const string Folder = "Assets/Models/Ants/";
    static readonly string[] Ants = { "A01_Worker", "A02_Soldier", "A03_Queen", "A05_Hopper" };
    static readonly string[] Anthills = { "H01_Anthill_L1", "H02_Anthill_L2", "H03_Anthill_L3", "H04_Anthill_L4" };
    static readonly string[] Clips = { "Idle", "Walk", "Run", "Sprint", "Carry_Sprint", "Turn_L", "Turn_R", "Attack", "Alert", "Death" };
    static readonly string[] Feet = { "Leg_L1_Tarsus", "Leg_L2_Tarsus", "Leg_L3_Tarsus", "Leg_R1_Tarsus", "Leg_R2_Tarsus", "Leg_R3_Tarsus" };

    [MenuItem("Tools/Truck Prototype/Check Ant Models")]
    public static void RunMenu() => Debug.Log(Run());

    public static string Run()
    {
        var sb = new StringBuilder("ANT MODEL CHECK\n");
        foreach (var name in Ants) CheckAnt(name, sb);
        foreach (var name in Anthills) CheckAnthill(name, sb);
        return sb.ToString();
    }

    static void CheckAnt(string name, StringBuilder sb)
    {
        string path = Folder + name + ".fbx";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            sb.Append($"{name}: NOT FOUND\n");
            return;
        }
        var go = Object.Instantiate(prefab);
        go.hideFlags = HideFlags.HideAndDontSave;
        // Imported with Optimize Game Objects: bring the bones back to inspect them.
        AnimatorUtility.DeoptimizeTransformHierarchy(go);
        try
        {
            var t = go.transform;
            sb.Append($"\n== {name} ==\n");
            sb.Append($"root scale {t.localScale}, lossy scale of children:");
            foreach (Transform c in t) sb.Append($" {c.name}={c.lossyScale.x:0.###}");
            sb.Append('\n');

            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            var lodGroup = go.GetComponent<LODGroup>();
            sb.Append($"LODGroup: {(lodGroup != null ? lodGroup.lodCount + " levels" : "none")}; ");
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) sb.Append($"{r.name} {r.sharedMesh.triangles.Length / 3} tris; ");
            sb.Append($"bones {smr.bones.Length}\n");

            var bones = new Dictionary<string, Transform>();
            foreach (var b in smr.bones) bones[b.name] = b;
            var head = bones.ContainsKey("Head") ? bones["Head"] : null;
            var gaster = bones.ContainsKey("Gaster") ? bones["Gaster"] : null;
            if (head != null && gaster != null)
            {
                Vector3 dir = head.position - gaster.position;
                sb.Append($"facing: head-gaster = {dir.ToString("F2")} → {(dir.z > Mathf.Abs(dir.x) ? "+Z (OK, same as trucks)" : "WRONG")}\n");
            }

            var mesh = new Mesh();
            smr.BakeMesh(mesh, true);
            Bounds rest = WorldBounds(mesh, smr.transform);
            sb.Append($"bind pose: min y {rest.min.y:0.00}, height {rest.size.y:0.00}, length {rest.size.z:0.00}, width {rest.size.x:0.00}\n");

            // Bind pose bone lengths (parent → child), to detect stretching in clips. Root → Thorax
            // is the body's height over the ground (it bobs, rears up in Alert), not a bone.
            var restLengths = new Dictionary<Transform, float>();
            foreach (var b in smr.bones)
                if (b.parent != null && b.parent.name != "Root") restLengths[b] = Vector3.Distance(b.position, b.parent.position);

            var clips = new Dictionary<string, AnimationClip>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) clips[c.name] = c;

            foreach (var clipName in Clips)
            {
                if (!clips.TryGetValue(clipName, out var clip))
                {
                    sb.Append($"  {clipName}: MISSING\n");
                    continue;
                }
                CheckClip(go, smr, clip, restLengths, bones, rest, sb);
            }
            Object.DestroyImmediate(mesh);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    static void CheckClip(GameObject go, SkinnedMeshRenderer smr, AnimationClip clip, Dictionary<Transform, float> restLengths,
        Dictionary<string, Transform> bones, Bounds rest, StringBuilder sb)
    {
        int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * clip.frameRate));
        float dt = clip.length / frames;
        float minY = float.MaxValue, maxY = float.MinValue, maxStretch = 0f, maxLen = 0f, lastMinY = 0f;
        string stretchBone = "", lowestBone = "";
        bool nan = false;
        var mesh = new Mesh();

        // Foot tips: vertices skinned (almost) only to a Tarsus bone. Per foot the lowest of them
        // is the tip; while it touches the ground its velocity is the stride (sliding) speed.
        var sharedMesh = smr.sharedMesh;
        var weights = sharedMesh.boneWeights;
        var boneIndex = new Dictionary<Transform, int>();
        for (int i = 0; i < smr.bones.Length; i++) boneIndex[smr.bones[i]] = i;
        var footVerts = new List<List<int>>();
        foreach (var f in Feet)
        {
            var list = new List<int>();
            if (bones.TryGetValue(f, out var tr))
                for (int v = 0; v < weights.Length; v++)
                    if (weights[v].boneIndex0 == boneIndex[tr] && weights[v].weight0 > 0.9f) list.Add(v);
            footVerts.Add(list);
        }
        var samples = new List<Vector3[]>();
        float groundTol = 0.04f * rest.size.y;

        for (int f = 0; f <= frames; f++)
        {
            clip.SampleAnimation(go, f * dt);
            smr.BakeMesh(mesh, true);
            var verts = mesh.vertices;
            var b = new Bounds(smr.transform.TransformPoint(verts[0]), Vector3.zero);
            int lowest = 0;
            for (int v = 0; v < verts.Length; v++)
            {
                verts[v] = smr.transform.TransformPoint(verts[v]);
                b.Encapsulate(verts[v]);
                if (verts[v].y < verts[lowest].y) lowest = v;
            }
            if (float.IsNaN(b.min.y) || float.IsNaN(b.max.y)) nan = true;
            if (b.min.y < minY)
            {
                minY = b.min.y;
                lowestBone = smr.bones[weights[lowest].boneIndex0].name;
            }
            maxY = Mathf.Max(maxY, b.max.y);
            maxLen = Mathf.Max(maxLen, b.size.z);
            lastMinY = b.min.y;
            foreach (var pair in restLengths)
            {
                if (pair.Value < 0.01f) continue;
                float len = Vector3.Distance(pair.Key.position, pair.Key.parent.position);
                float s = Mathf.Abs(len / pair.Value - 1f);
                if (s > maxStretch)
                {
                    maxStretch = s;
                    stretchBone = pair.Key.parent.name + "→" + pair.Key.name;
                }
            }
            samples.Add(verts);
        }

        // Planted tips: for every foot and frame pair, the lowest tip vertex if it is on the ground.
        var speeds = new List<float>();
        var angular = new List<float>();
        for (int f = 1; f < samples.Count; f++)
        {
            foreach (var list in footVerts)
            {
                if (list.Count == 0) continue;
                int tip = list[0];
                foreach (int v in list) if (samples[f - 1][v].y < samples[f - 1][tip].y) tip = v;
                Vector3 a = samples[f - 1][tip], c = samples[f][tip];
                if (a.y > groundTol || c.y > groundTol) continue;
                speeds.Add(-(c.z - a.z) / dt);
                angular.Add(-Mathf.DeltaAngle(Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, Mathf.Atan2(c.x, c.z) * Mathf.Rad2Deg) / dt);
            }
        }
        Object.DestroyImmediate(mesh);

        string stride = "";
        if (speeds.Count > 0 && (clip.name == "Walk" || clip.name == "Run" || clip.name.EndsWith("Sprint")))
            stride = $", planted tips move back at {Median(speeds):0.00} m/s ({speeds.Count} samples)";
        if (angular.Count > 0 && clip.name.StartsWith("Turn"))
            stride = $", planted tips sweep {Median(angular):0} °/s around the centre ({angular.Count} samples)";
        string verdict = nan ? "NaN!" : maxStretch > 0.02f ? $"length change {maxStretch:P0} on {stretchBone}" : "ok";
        string death = clip.name == "Death" ? $", last frame min y {lastMinY:0.00}" : "";
        sb.Append($"  {clip.name}: {clip.length:0.00}s loop={clip.isLooping} y {minY:0.00}..{maxY:0.00} (lowest: {lowestBone}){death}, max length {maxLen:0.00}, {verdict}{stride}\n");
    }

    static float Median(List<float> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    static Bounds WorldBounds(Mesh mesh, Transform t)
    {
        var v = mesh.vertices;
        var b = new Bounds(t.TransformPoint(v[0]), Vector3.zero);
        for (int i = 1; i < v.Length; i++) b.Encapsulate(t.TransformPoint(v[i]));
        return b;
    }

    static void CheckAnthill(string name, StringBuilder sb)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".fbx");
        if (prefab == null)
        {
            sb.Append($"{name}: NOT FOUND\n");
            return;
        }
        var t = prefab.transform;
        sb.Append($"\n== {name} == root scale {t.localScale}\n");
        foreach (Transform c in t)
        {
            var mf = c.GetComponent<MeshFilter>();
            if (mf != null)
            {
                var b = mf.sharedMesh.bounds;
                sb.Append($"  {c.name}: min y {b.min.y:0.00}, size {b.size.ToString("F2")}, {mf.sharedMesh.triangles.Length / 3} tris, readable {mf.sharedMesh.isReadable}\n");
            }
            else
            {
                Vector3 outward = c.localPosition;
                outward.y = 0f;
                float dot = Vector3.Dot(c.forward, outward.normalized);
                sb.Append($"  {c.name}: at {c.localPosition.ToString("F2")}, faces {(dot > 0.7f ? "outward (OK)" : $"NOT outward ({dot:0.00})")}\n");
            }
        }
    }
}
