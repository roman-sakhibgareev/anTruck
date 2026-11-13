using System.Collections.Generic;
using UnityEngine;

// Lives on the "GuardParts" root of one boss guard (BossGuardLook): remembers the part groups that were moved onto bones
// (head, gaster) so they can be taken off a pooled visual, and gives the parts a little life of their own
// (sacs and eggs pulse, spider legs paddle, scythes sway and now and then slash).
public class BossGuardParts : MonoBehaviour
{
    enum Kind { Pulse, Leg, Scythe }

    struct Anim
    {
        public Transform t;
        public Quaternion rest;
        public Vector3 scale;
        public Kind kind;
        public float phase, sign;
    }

    readonly List<GameObject> moved = new List<GameObject>();
    Anim[] anims;
    float seed;

    // Called right after instantiation, before any group is re-parented.
    public void Setup()
    {
        var list = new List<Anim>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            Kind k;
            if (t.name.StartsWith("Pulse")) k = Kind.Pulse;
            else if (t.name.StartsWith("Leg")) k = Kind.Leg;
            else if (t.name.StartsWith("Scythe")) k = Kind.Scythe;
            else continue;
            list.Add(new Anim { t = t, rest = t.localRotation, scale = t.localScale, kind = k, phase = list.Count * 1.7f, sign = t.localPosition.x >= 0f ? 1f : -1f });
        }
        anims = list.ToArray();
        seed = Random.value * 20f;
    }

    public void Moved(GameObject group) => moved.Add(group);

    // Off the visual at once (Destroy is end-of-frame; a pooled visual may be reused this very frame).
    public void RemoveAll()
    {
        foreach (var g in moved)
        {
            if (g == null) continue;
            g.SetActive(false);
            g.transform.SetParent(null, false);
            Destroy(g);
        }
        moved.Clear();
        gameObject.SetActive(false);
        transform.SetParent(null, false);
        Destroy(gameObject);
    }

    void Update()
    {
        if (anims == null) return;
        float time = Time.time + seed;
        for (int i = 0; i < anims.Length; i++)
        {
            var a = anims[i];
            if (a.t == null) continue;
            switch (a.kind)
            {
                case Kind.Pulse:
                    a.t.localScale = a.scale * (1f + Mathf.Sin(time * 3.2f + a.phase) * 0.06f);
                    break;
                case Kind.Leg:
                    a.t.localRotation = a.rest * Quaternion.Euler(0f, Mathf.Sin(time * 9f + a.phase * 1.9f) * 14f, a.sign * Mathf.Max(0f, Mathf.Cos(time * 9f + a.phase * 1.9f)) * 10f);
                    break;
                case Kind.Scythe:
                {
                    // Slow sway; every few seconds a quick downward slash.
                    float cycle = Mathf.Repeat(time * 0.35f + a.phase * 0.31f, 1f);
                    float slash = cycle > 0.9f ? Mathf.Sin((cycle - 0.9f) / 0.1f * Mathf.PI) : 0f;
                    a.t.localRotation = a.rest * Quaternion.Euler(Mathf.Sin(time * 1.8f + a.phase) * 7f + slash * 38f, a.sign * Mathf.Sin(time * 1.3f + a.phase) * 5f, 0f);
                    break;
                }
            }
        }
    }
}
