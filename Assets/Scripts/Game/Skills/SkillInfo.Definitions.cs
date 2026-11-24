using UnityEngine;

public static partial class SkillInfo
{
    readonly struct Definition
    {
        public readonly string name, shortName, keyName;
        public readonly int price;
        public readonly float cooldown;
        public readonly Color color;
        public readonly bool alwaysOwned;

        public Definition(string name, string shortName, string keyName, int price, float cooldown, Color color, bool alwaysOwned = false)
        {
            this.name = name; this.shortName = shortName; this.keyName = keyName;
            this.price = price; this.cooldown = cooldown; this.color = color;
            this.alwaysOwned = alwaysOwned;
        }
    }

    static readonly Definition[] Definitions = BuildDefinitions();

    static Definition[] BuildDefinitions()
    {
        var definitions = new Definition[Count];
        definitions[(int)SkillType.Caltrops] = new Definition("Шипы-«ежи»", "ШИПЫ", "Z", 340, 60f, new Color(0.85f, 0.35f, 0.25f));
        definitions[(int)SkillType.FrostNova] = new Definition("Ледяная волна", "ЛЁД", "V", 600, 120f, new Color(0.5f, 0.85f, 1f));
        definitions[(int)SkillType.Thunder] = new Definition("Грузовой гром", "ГРОМ", "G", 1200, 90f, new Color(0.75f, 0.7f, 1f));
        definitions[(int)SkillType.Nitro] = new Definition("Нитро", "НИТРО", "B", 265, 120f, new Color(1f, 0.6f, 0.15f));
        definitions[(int)SkillType.FireNova] = new Definition("Огненная волна", "ОГОНЬ", "N", Mathf.RoundToInt(definitions[(int)SkillType.FrostNova].price * FireNovaPriceFactor), 120f * FireNovaCooldownFactor, new Color(1f, 0.4f, 0.1f));
        // Repair accessors derive price/cooldown from its level arrays, avoiding cross-partial initialization order.
        definitions[(int)SkillType.Repair] = new Definition("Ремонт дефектов", "РЕМОНТ", "Y", 0, 0f, new Color(0.45f, 0.9f, 0.5f), true);
        definitions[(int)SkillType.Unstuck] = new Definition("Вытащить грузовик", "ЗАСТРЯЛ", "U", 0, 0f, new Color(0.9f, 0.9f, 0.45f), true);
        definitions[(int)SkillType.Magnet] = new Definition("Магнит-притяжка", "МАГНИТ", "Ё", 450, 90f, new Color(0.4f, 0.95f, 0.75f));
        definitions[(int)SkillType.HelicopterRescue] = new Definition("Эвакуация", "ЭВАК", "J", 10000, 600f, new Color(0.7f, 0.85f, 0.55f));
        return definitions;
    }

    static bool IsDefined(SkillType type) => (uint)type < (uint)Count;
    // Preserve the historical Nitro fallback for unrecognized metadata requests.
    static Definition DefinitionOf(SkillType type) => Definitions[(int)(IsDefined(type) ? type : SkillType.Nitro)];
}
