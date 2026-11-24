using System.Collections.Generic;
using UnityEngine;

public partial class AntManager
{
    // ---------- Loot in the jaws ----------

    // What a forager column found: a fixed item for the column, the three fun ones rarer.
    public int LootKindOf(int groupId)
    {
        int n = lootPrefabs.Length;
        if (n == 0) return -1;
        uint h = (uint)groupId * 2654435761u;
        h ^= h >> 15;
        int fun = Mathf.Min(3, n);
        if (h % 100 < 14) return n - fun + (int)((h / 100) % fun);
        return (int)((h / 100) % (uint)Mathf.Max(1, n - fun));
    }

    GameObject GetLoot(int kind)
    {
        if (kind < 0 || kind >= lootPrefabs.Length || lootPrefabs[kind] == null) return null;
        GameObject go = null;
        if (lootPool.TryGetValue(kind, out var stack) && stack.Count > 0) go = stack.Pop();
        if (go == null)
        {
            if (lootRoot == null) lootRoot = new GameObject("Loot").transform;
            go = Instantiate(lootPrefabs[kind], lootRoot);
            go.name = lootPrefabs[kind].name;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        go.SetActive(true);
        go.transform.localScale = lootPrefabs[kind].transform.localScale;
        return go;
    }

    void ReturnLoot(int kind, GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        go.transform.SetParent(lootRoot, false);
        if (!lootPool.TryGetValue(kind, out var stack)) lootPool[kind] = stack = new Stack<GameObject>();
        stack.Push(go);
    }

    // A forager worker walking home with the column's find: grab it at the spot (standing
    // Grab clip, attached at the middle of it), carry it, drop it at home (released early in
    // the Drop clip and gone into the hill).
    void UpdateCarry(Ant a, float dt)
    {
        if (a.animator == null || a.cube) return;
        bool want = a.Role == AntRoleType.Worker && a.condition == 0 && a.carryLock <= 0f && a.group is Forager f
            && f.state == ForagerState.Return && f.carrying && lootPrefabs.Length > 0 && a.limbs != null && a.limbs.CarrySocket != null;
        if (want && a.carryStep == 0)
        {
            a.carrying = true;
            a.carryStep = 1;
            a.lootKind = LootKindOf(a.group.id);
            a.carryTimer = GrabLength;
            a.actionTimer = GrabLength;
            a.moveSpeed = 0f;
            a.animState = -1;
            SetState(a, StateGrab);
        }
        else if (!want && (a.carryStep == 1 || a.carryStep == 2))
        {
            if (a.carryStep == 2 && a.condition == 0)
            {
                a.carryStep = 3;
                a.carryTimer = DropLength;
                a.actionTimer = DropLength;
                a.moveSpeed = 0f;
                a.carryReady = false;
                a.animState = -1;
                SetState(a, StateDrop);
            }
            else DropLootNow(a);
        }

        if (a.carryStep == 1)
        {
            a.carryTimer -= dt;
            if (a.loot == null && a.carryTimer <= GrabLength - GrabAttachAt)
            {
                a.loot = GetLoot(a.lootKind);
                if (a.loot != null)
                {
                    a.loot.transform.SetParent(a.limbs.CarrySocket, false);
                    a.loot.transform.localPosition = Vector3.zero;
                    a.loot.transform.localRotation = Quaternion.identity;
                    a.loot.transform.localScale *= CargoScale;
                }
            }
            if (a.carryTimer <= 0f)
            {
                a.carryStep = 2;
                a.carryReady = a.loot != null;
                a.animState = -1;
            }
        }
        else if (a.carryStep == 2 && a.loot != null)
        {
            // The heavy find bobs with the steps and sways a little.
            float ph = Time.time * 7f + a.id * 1.7f;
            a.loot.transform.localPosition = new Vector3(Mathf.Sin(ph * 0.5f) * CargoSway * 0.5f, Mathf.Abs(Mathf.Sin(ph)) * CargoBob, 0f);
            a.loot.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(ph * 0.5f) * 6f);
        }
        else if (a.carryStep == 3)
        {
            a.carryTimer -= dt;
            if (a.loot != null && a.carryTimer <= DropLength - DropReleaseAt)
            {
                // Falls onto the ground at the mouth and is carried off into the hill (shrinks away).
                var go = a.loot;
                a.loot = null;
                go.transform.SetParent(null, true);
                StartCoroutine(StoreLoot(a.lootKind, go));
            }
            if (a.carryTimer <= 0f)
            {
                a.carryStep = 0;
                a.carrying = false;
                a.animState = -1;
            }
        }
    }

    System.Collections.IEnumerator StoreLoot(int kind, GameObject go)
    {
        Vector3 scale = go.transform.localScale;
        Vector3 start = go.transform.position;
        float ground = GroundHeight(start);
        float t = 0f;
        while (t < 1.2f && go != null)
        {
            t += Time.deltaTime;
            Vector3 p = go.transform.position;
            p.y = Mathf.MoveTowards(p.y, ground + 0.15f, 6f * Time.deltaTime);
            go.transform.position = p;
            if (t > 0.5f) go.transform.localScale = scale * Mathf.Clamp01(1f - (t - 0.5f) / 0.7f);
            yield return null;
        }
        if (go != null)
        {
            go.transform.localScale = scale;
            ReturnLoot(kind, go);
        }
    }

    // The loot disappears at once (a fight, death, the visual went back to the pool).
    void DropLootNow(Ant a)
    {
        if (a.loot != null)
        {
            ReturnLoot(a.lootKind, a.loot);
            a.loot = null;
        }
        a.carrying = false;
        a.carryReady = false;
        a.carryStep = 0;
        a.animState = -1;
    }

    // The find of a column that is gathering shows on the ground at the spot; it is gone when
    // the column picks it up (and when the column is).
    void UpdateLootPiles()
    {
        if (lootPrefabs.Length == 0 || AnthillSystemRef == null) return;
        pilesSeen.Clear();
        foreach (var f in AnthillSystemRef.Foragers)
        {
            if (f.state == ForagerState.Return || f.Workers <= 0) continue;
            if (!lootPiles.ContainsKey(f.id))
            {
                if (AntManager.DistanceToPlayers(f.target) > settings.materializeRadius + 60f) continue;
                int kind = LootKindOf(f.id);
                var items = new GameObject[3];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = GetLoot(kind);
                    if (items[i] == null) continue;
                    Vector2 r = i == 0 ? Vector2.zero : InsideUnitCircle() * 1.6f;
                    Vector3 pos = f.target + new Vector3(r.x, 0f, r.y);
                    pos.y = GroundHeight(pos);
                    items[i].transform.SetParent(lootRoot, false);
                    items[i].transform.SetPositionAndRotation(pos + Vector3.up * 0.25f, Quaternion.Euler(0f, Range(0f, 360f), 0f));
                    items[i].transform.localScale = Vector3.one * (i == 0 ? 1f : 0.85f);
                }
                lootPiles[f.id] = items;
            }
            pilesSeen.Add(f.id);
        }
        staleScratch.Clear();
        foreach (var kv in lootPiles) if (!pilesSeen.Contains(kv.Key)) staleScratch.Add(kv.Key);
        foreach (int id in staleScratch)
        {
            var items = lootPiles[id];
            int kind = LootKindOf(id);
            foreach (var go in items) ReturnLoot(kind, go);
            lootPiles.Remove(id);
        }
    }

    void ClearLootPiles()
    {
        foreach (var kv in lootPiles)
        {
            int kind = LootKindOf(kv.Key);
            foreach (var go in kv.Value) ReturnLoot(kind, go);
        }
        lootPiles.Clear();
    }

    AnthillSystem AnthillSystemRef => anthillSystem != null ? anthillSystem : (anthillSystem = FindAnyObjectByType<AnthillSystem>());
}
