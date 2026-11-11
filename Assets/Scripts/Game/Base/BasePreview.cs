using System;
using System.Collections.Generic;
using UnityEngine;

// Preview of an unbought base upgrade (BaseWindow "Смотреть", BASE_REWORK.md): the upgrade is applied for real
// (walls, rings, thorns, lamps, paint, tower guns) or drawn (mines), the camera flies to it, and everything goes back
// on End. The first Show takes a snapshot; later Shows restore it before applying the next upgrade. Nothing here is
// saved or paid: the window always calls End before a purchase and before every save (GarageUI.CancelPreview).
public class BasePreview
{
    public enum Kind { Tower, Walls, Lamps, Paint, Mines, Garage }

    public struct View
    {
        public string name;
        public Vector3 focus;
        public float yaw, pitch, dist;
    }

    readonly BaseDefense d;
    readonly List<View> views = new List<View>();
    int wallTier, garageTier, wallLayers, thorns, lamps, paint;
    TruckPart[] towerParts;
    AmmoType[] towerAmmo;

    public bool Active { get; private set; }
    public IReadOnlyList<View> Views => views;

    public BasePreview(BaseDefense defense) => d = defense;

    // Applies 'apply' on top of the committed state and builds the camera views for it.
    public void Show(Kind kind, int tower, Action apply)
    {
        if (!Active) Snapshot(); else Restore();
        Active = true;
        d.Previewing = true;
        apply();
        BuildViews(kind, tower);
    }

    public void End()
    {
        if (!Active) return;
        Restore();
        Active = false;
        d.Previewing = false;
        views.Clear();
    }

    void Snapshot()
    {
        wallTier = d.WallTier;
        garageTier = d.GarageTier;
        wallLayers = d.WallLayers;
        thorns = d.ThornTier;
        lamps = d.LampTier;
        paint = d.Paint;
        var towers = d.Towers;
        int n = towers != null ? towers.Towers.Count : 0;
        towerParts = new TruckPart[n];
        towerAmmo = new AmmoType[n];
        for (int i = 0; i < n; i++) { towerParts[i] = towers.Towers[i].part; towerAmmo[i] = towers.Towers[i].ammo; }
    }

    void Restore()
    {
        if (d.WallLayers != wallLayers) d.SetWallLayers(wallLayers);
        if (d.ThornTier != thorns) d.SetThorns(thorns);
        if (d.LampTier != lamps) d.SetLamps(lamps);
        if (d.Paint != paint) d.SetPaint(paint);
        if (d.WallTier != wallTier) d.SetWallTier(wallTier);
        if (d.GarageTier != garageTier) d.SetGarageTier(garageTier);
        if (d.Mines != null) d.Mines.Preview(false);
        var towers = d.Towers;
        if (towers == null) return;
        for (int i = 0; i < towerParts.Length && i < towers.Towers.Count; i++)
        {
            var t = towers.Towers[i];
            if (t.part != towerParts[i]) towers.RestoreGun(t, towerParts[i]);
            if (t.ammo != towerAmmo[i]) towers.SetAmmo(t, towerAmmo[i]);
        }
    }

    // ---------- Camera views ----------

    Vector3 Local(float x, float z) => d.transform.TransformPoint(new Vector3(x, 0.5f, z));

    static float Heading(Vector3 from, Vector3 to)
    {
        Vector3 v = to - from;
        return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
    }

    void Add(string name, Vector3 focus, float yaw, float pitch, float dist) =>
        views.Add(new View { name = name, focus = focus, yaw = yaw, pitch = pitch, dist = dist });

    void BuildViews(Kind kind, int tower)
    {
        views.Clear();
        Vector3 c = d.transform.position + Vector3.up * 0.5f;
        float fx = d.FarHalfX, fz = d.FarHalfZ;
        float extent = Mathf.Max(fx, fz);
        var corner = Local(fx, fz);
        var gate = Local(0f, fz);
        var towers = d.Towers;
        switch (kind)
        {
            case Kind.Tower:
                if (towers != null && tower >= 0 && tower < towers.Towers.Count)
                {
                    Vector3 f = towers.Towers[tower].structure.center + Vector3.up * 2f;
                    float inward = Heading(f, c);
                    Add("Снаружи", f, inward, 16f, 17f);
                    Add("Изнутри", f, inward + 180f, 20f, 17f);
                    Add("Сбоку", f, inward + 90f, 16f, 17f);
                    Add("Сверху", f, inward, 70f, 34f);
                }
                break;
            case Kind.Garage:
                Add("Ангар", c, 35f, 24f, 46f);
                Add("С другой стороны", c, 215f, 24f, 46f);
                Add("Сверху", c, 0f, 70f, 60f);
                break;
            case Kind.Walls:
                Add("Угол снаружи", corner, Heading(corner, c), 20f, 34f);
                Add("Ворота", gate, Heading(gate, c), 24f, 44f);
                Add("Угол изнутри", corner, Heading(corner, c) + 180f, 24f, 40f);
                Add("Сверху", corner, Heading(corner, c), 68f, 70f);
                break;
            case Kind.Lamps:
            {
                var wallMid = Local(d.InnerHalfX - 3f, d.InnerHalfZ * 0.5f);
                Add("Ангар", c, 35f, 30f, 60f);
                Add("Вдоль стены", wallMid, Heading(wallMid, c) + 70f, 26f, 40f);
                Add("Ворота", gate, Heading(gate, c), 24f, 50f);
                break;
            }
            case Kind.Paint:
            {
                Add("Угол снаружи", corner, Heading(corner, c), 20f, 34f);
                Add("Ворота", gate, Heading(gate, c), 24f, 44f);
                if (towers != null && towers.Towers.Count > 0)
                {
                    Vector3 f = towers.Towers[0].structure.center + Vector3.up * 2f;
                    Add("Башня", f, Heading(f, c), 16f, 20f);
                }
                Add("Ангар", c, 35f, 30f, 55f);
                break;
            }
            case Kind.Mines:
            {
                float mx = d.OuterHalfX + d.RingOffset(BaseUpgrades.MaxLayers) + 20f;
                var field = Local(mx, 0f);
                var fieldCorner = Local(mx, d.OuterHalfZ + d.RingOffset(BaseUpgrades.MaxLayers) + 20f);
                Add("Поле снаружи", field, Heading(field, c), 32f, 50f);
                Add("Из базы", field, Heading(c, field), 30f, 50f);
                Add("Угол поля", fieldCorner, Heading(fieldCorner, c), 40f, 70f);
                Add("Сверху", field, 90f, 70f, 90f);
                break;
            }
        }
        Add("Вся база", c, 35f, 55f, extent * 2.3f + (kind == Kind.Mines ? 70f : 0f));
    }
}
