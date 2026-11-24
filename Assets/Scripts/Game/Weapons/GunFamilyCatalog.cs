using System;
using System.Collections.Generic;

// One registration per gun family; runtime assets remain the source of current weapon stats.
public static class GunFamilyCatalog
{
    public struct Definition
    {
        public string id, name, prefix, projectile, cls;
        public int baseBarrels;      // 2 for the Maxim (no single), else 1
        public int mag;              // magazine of the base tier
        public float reload, rate, damage, range, spread, speed, tracer, width, flash, recoil, reach, caliber, splash, piercing, yaw, pitch;
        public bool coax;
        public int pellets;   // 0 = 1 (shotgun families)
        public float falloffStart, falloffEnd, falloffMin, knockback;
        public int price, twinPrice, quadPrice, shopOrder;
        public float weightKg, twinWeightKg, quadWeightKg;

        public float WeightKg(bool twin, bool quad) => twin
            ? (twinWeightKg > 0f ? twinWeightKg : weightKg * 1.6f)
            : quad ? (quadWeightKg > 0f ? quadWeightKg : weightKg * 2.8f) : weightKg;
    }

    static readonly Definition[] Definitions =
    {
            new Definition { id = "pump12", name = "Помповое ружьё 12 к.", prefix = "G11_Pump", projectile = "P01_Pellet", cls = "S", baseBarrels = 1, mag = 8, reload = 2.8f, rate = 1.25f, damage = 3.6f, pellets = 8, range = 46f, spread = 7f, speed = 70f, tracer = 0.5f, width = 0.05f, flash = 0.8f, recoil = 0.2f, reach = 1.05f, caliber = 8f, yaw = 60f, pitch = 45f, falloffStart = 8f, falloffEnd = 40f, falloffMin = 0.3f, knockback = 0.8f, price = 150, twinPrice = 175, quadPrice = 325, shopOrder = 1, weightKg = 100f },
            new Definition { id = "maxim", name = "Пулемёт «Максим» 7,62 мм", prefix = "G01_Maxim", projectile = "P03_Bullet_Minigun", cls = "S", baseBarrels = 2, mag = 250, reload = 5f, rate = 10f, damage = 2f, range = 28f, spread = 4f, speed = 120f, tracer = 1.2f, width = 0.06f, flash = 0.35f, recoil = 0.04f, reach = 0.95f, caliber = 7.62f, yaw = 60f, pitch = 45f, price = 0, twinPrice = 0, quadPrice = 500, shopOrder = 0, weightKg = 240f, twinWeightKg = 240f, quadWeightKg = 420f },
            new Definition { id = "dshk", name = "ДШК 12,7 мм", prefix = "G02_DShK", projectile = "P02_Bullet_HMG", cls = "S", baseBarrels = 1, mag = 50, reload = 4f, rate = 10f, damage = 6f, range = 30f, spread = 4.5f, speed = 120f, tracer = 1.6f, width = 0.08f, flash = 0.45f, recoil = 0.06f, reach = 1.3f, caliber = 12.7f, yaw = 60f, pitch = 45f, price = 280, twinPrice = 320, quadPrice = 625, shopOrder = 2, weightKg = 200f },
            new Definition { id = "gun72k", name = "Пушка 72-К 25 мм", prefix = "G03_72K", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 15, reload = 3f, rate = 4f, damage = 18f, range = 36f, spread = 3f, speed = 110f, tracer = 1.8f, width = 0.16f, flash = 0.7f, recoil = 0.18f, reach = 1.8f, caliber = 25f, piercing = 0.2f, yaw = 45f, pitch = 34f, price = 470, twinPrice = 505, quadPrice = 1100, shopOrder = 4, weightKg = 450f },
            new Definition { id = "kpvt", name = "КПВТ 14,5 мм", prefix = "G04_KPVT", projectile = "P02_Bullet_HMG", cls = "M", baseBarrels = 1, mag = 150, reload = 5f, rate = 10f, damage = 9f, range = 34f, spread = 4f, speed = 125f, tracer = 1.8f, width = 0.09f, flash = 0.55f, recoil = 0.08f, reach = 1.5f, caliber = 14.5f, yaw = 45f, pitch = 34f, price = 520, twinPrice = 580, quadPrice = 1200, shopOrder = 3, weightKg = 280f },
            new Definition { id = "gun61k", name = "Пушка 61-К 37 мм", prefix = "G05_61K", projectile = "P05_Shell_30mm", cls = "L", baseBarrels = 1, mag = 10, reload = 2.5f, rate = 2.6666667f, damage = 34f, range = 44f, spread = 2.2f, speed = 95f, tracer = 2.2f, width = 0.24f, flash = 1.2f, recoil = 0.35f, reach = 2.3f, caliber = 37f, splash = 2.5f, yaw = 35f, pitch = 26f, price = 550, twinPrice = 600, quadPrice = 1275, shopOrder = 7, weightKg = 900f },
            new Definition { id = "zu23", name = "ЗУ-23 23 мм + ПКТ", prefix = "G06_ZU23", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 50, reload = 6f, rate = 13.333333f, damage = 12f, range = 33f, spread = 3.2f, speed = 115f, tracer = 1.8f, width = 0.15f, flash = 0.7f, recoil = 0.15f, reach = 1.7f, caliber = 23f, piercing = 0.2f, yaw = 45f, pitch = 34f, coax = true, price = 700, twinPrice = 775, quadPrice = 1600, shopOrder = 5, weightKg = 700f },
            new Definition { id = "zk453", name = "Пушка ЗК453 30 мм", prefix = "G07_ZK453", projectile = "P05_Shell_30mm", cls = "M", baseBarrels = 1, mag = 50, reload = 5f, rate = 7.5f, damage = 22f, range = 38f, spread = 2.4f, speed = 100f, tracer = 2f, width = 0.2f, flash = 1f, recoil = 0.28f, reach = 2.0f, caliber = 30f, splash = 2f, yaw = 45f, pitch = 34f, price = 900, twinPrice = 1000, quadPrice = 2050, shopOrder = 6, weightKg = 800f },
            new Definition { id = "s68", name = "Пушка С-68 57 мм", prefix = "G08_S68", projectile = "P06_Shell_50mm", cls = "L", baseBarrels = 1, mag = 12, reload = 4f, rate = 2f, damage = 80f, range = 48f, spread = 1.8f, speed = 100f, tracer = 2.4f, width = 0.28f, flash = 1.4f, recoil = 0.45f, reach = 3.4f, caliber = 57f, splash = 3.5f, yaw = 35f, pitch = 26f, price = 1600, twinPrice = 1750, quadPrice = 3700, shopOrder = 10, weightKg = 1500f },
            new Definition { id = "azp23", name = "АЗП-23 23 мм", prefix = "G09_AZP23", projectile = "P04_Shell_20mm", cls = "M", baseBarrels = 1, mag = 500, reload = 8f, rate = 14.166667f, damage = 12f, range = 38f, spread = 3.4f, speed = 115f, tracer = 1.8f, width = 0.15f, flash = 0.7f, recoil = 0.14f, reach = 1.6f, caliber = 23f, piercing = 0.2f, yaw = 49f, pitch = 42f, price = 1500, twinPrice = 1650, quadPrice = 3450, shopOrder = 8, weightKg = 650f },
            new Definition { id = "gun2a11", name = "Пушка 2А11 37 мм", prefix = "G10_2A11", projectile = "P05_Shell_30mm", cls = "L", baseBarrels = 1, mag = 270, reload = 8f, rate = 8.333333f, damage = 28f, range = 40f, spread = 2.6f, speed = 95f, tracer = 2.2f, width = 0.24f, flash = 1.2f, recoil = 0.3f, reach = 2.1f, caliber = 37f, splash = 2.5f, yaw = 42f, pitch = 28f, price = 2300, twinPrice = 2525, quadPrice = 5300, shopOrder = 9, weightKg = 900f },
    };

    public static IReadOnlyList<Definition> All { get; } = Array.AsReadOnly(Definitions);
    public static IReadOnlyList<Definition> ShopOrder { get; } = CreateShopOrder();
    static readonly Dictionary<string, Definition> ById = CreateLookup();

    static IReadOnlyList<Definition> CreateShopOrder()
    {
        var ordered = (Definition[])Definitions.Clone();
        Array.Sort(ordered, (a, b) => a.shopOrder.CompareTo(b.shopOrder));
        return Array.AsReadOnly(ordered);
    }

    static Dictionary<string, Definition> CreateLookup()
    {
        var lookup = new Dictionary<string, Definition>(StringComparer.Ordinal);
        foreach (var family in Definitions) lookup.Add(family.id, family);
        return lookup;
    }

    public static bool TryGet(string rootId, out Definition family)
    {
        if (rootId != null) return ById.TryGetValue(rootId, out family);
        family = default;
        return false;
    }
}
