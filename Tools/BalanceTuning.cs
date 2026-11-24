using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Focused balance migration/checks, outside Assets. Never rebuild the scene to apply tuning.
public static class BalanceTuning
{
    static readonly (string role, int xp, int bio)[] Rewards = {
        ("Soldier", 6, 4), ("Leafcutter", 6, 4), ("Burrower", 5, 3), ("Shield", 7, 5),
        ("Giant", 80, 50), ("GiantTitan", 140, 85), ("GiantHorror", 220, 130)
    };
    static readonly (string id, int price)[] Prices = {
        ("howitzer122", 2800), ("howitzer122_twin", 2500), ("howitzer122_quad", 4600),
        ("howitzer152", 4500), ("howitzer152_twin", 4100), ("howitzer152_quad", 7500)
    };
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static void Near(float got, float expected, string message, float tolerance = 0.001f) =>
        Require(Mathf.Abs(got - expected) < tolerance, $"{message}: {got} != {expected}");
    static T Asset<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing " + path);
    static WeaponDefinition[] Guns() => AssetDatabase.FindAssets("t:WeaponDefinition", new[] { "Assets/Prototype/Weapons" })
        .Select(g => Asset<WeaponDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
    static bool Variant(string id) => id.EndsWith("_twin") || id.EndsWith("_quad");
    static WeaponDefinition[] Family(WeaponDefinition[] guns, string id) =>
        guns.Where(x => x.id == id || x.id == id + "_twin" || x.id == id + "_quad").ToArray();

    public static string Apply()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode before changing assets.");
        int changed = 0;
        foreach (var row in Rewards) {
            var role = Asset<AntRole>($"Assets/Prototype/Ants/Role_{row.role}.asset");
            if (role.xp == row.xp && role.biomass == row.bio) continue;
            role.xp = row.xp; role.biomass = row.bio; EditorUtility.SetDirty(role); changed++;
        }
        foreach (var row in Prices) {
            var part = Asset<TruckPart>($"Assets/Prototype/Parts/weapon_{row.id}.asset");
            if (part.basePrice == row.price) continue;
            part.basePrice = row.price; EditorUtility.SetDirty(part); changed++;
        }
        var guns = Guns();
        foreach (var root in guns.Where(x => !Variant(x.id))) {
            var family = Family(guns, root.id);
            float range = family.Max(x => x.range);
            foreach (var member in family) {
                if (member.damage == root.damage && member.range == range) continue;
                member.damage = root.damage; member.range = range;
                EditorUtility.SetDirty(member); changed++;
            }
        }
        // Save only the assets this pass owns, leaving unrelated dirty assets alone.
        foreach (var row in Rewards) AssetDatabase.SaveAssetIfDirty(Asset<AntRole>($"Assets/Prototype/Ants/Role_{row.role}.asset"));
        foreach (var row in Prices) AssetDatabase.SaveAssetIfDirty(Asset<TruckPart>($"Assets/Prototype/Parts/weapon_{row.id}.asset"));
        foreach (var gun in guns) AssetDatabase.SaveAssetIfDirty(gun);
        return $"Applied {changed} asset changes; no scene rebuild. " + Assets();
    }

    public static string Assets()
    {
        foreach (var row in Rewards) {
            var role = Asset<AntRole>($"Assets/Prototype/Ants/Role_{row.role}.asset");
            Require(role.xp == row.xp && role.biomass == row.bio, "Reward mismatch: " + row.role);
        }
        foreach (var row in Prices)
            Require(Asset<TruckPart>($"Assets/Prototype/Parts/weapon_{row.id}.asset").basePrice == row.price, "Price mismatch: " + row.id);
        var guns = Guns();
        foreach (var root in guns.Where(x => !Variant(x.id)))
            foreach (var member in Family(guns, root.id)) {
                Near(member.damage, root.damage, "Family damage " + member.id);
                Near(member.range, root.range, "Family range " + member.id);
            }
        Near(Evolution.HpMult(6), 9f, "White HP");
        Near(Evolution.DamageMult(6), 5.5f, "White damage");
        Near(Evolution.SpeedMult(6), 1.65f, "White speed");
        Near(Evolution.RewardMult(6), 1.8f, "White biomass");
        Near(Evolution.XpMult(6), 3.2f, "White XP");
        return $"Verified {Rewards.Length} role rewards, {Prices.Length} prices, {guns.Length} gun definitions and white evolution.";
    }

    public static string Stats()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stats fixture runs with Play Mode stopped.");
        var go = new GameObject("BalanceChecks") { hideFlags = HideFlags.HideAndDontSave };
        go.SetActive(false);
        var definition = ScriptableObject.CreateInstance<TruckDefinition>();
        try {
            var truck = go.AddComponent<TruckEntity>();
            var exp = go.AddComponent<Experience>();
            var stats = go.AddComponent<TruckStats>(); stats.definition = definition;
            typeof(TruckEntity).GetField("<Stats>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(truck, stats);
            exp.Restore(100, 0);
            stats.RefreshCards();
            Near(stats.LevelBonus, 0.693f, "Level bonus unchanged");
            Near(stats.SkillDamageFactor(UpgradeType.ThunderDamage), 1.693f * 1.99f, "Skill level scaling");
            Require(!UpgradeSystem.Pool(truck).Contains(UpgradeType.CritDamage), "Dead crit-damage offer.");
            stats.ApplyPick(new CardPick(UpgradeType.CritChance, CardTier.Common, 0.02f));
            Require(UpgradeSystem.Pool(truck).Contains(UpgradeType.CritDamage), "Crit build cannot roll crit damage.");
            var rng = new System.Random(19);
            foreach (float chance in new[] { 0f, 0.02f, 0.5f, 1f, 1.5f, 2f, 2.5f, 3f }) {
                truck.State.cards = new[] { new CardPick(UpgradeType.CritChance, CardTier.Common, chance), new CardPick(UpgradeType.CritDamage, CardTier.Rare, 0.5f) };
                truck.State.cardLevels = new int[0]; stats.RefreshCards();
                double sum = 0; for (int i = 0; i < 60000; i++) sum += stats.RollCrit(rng);
                Near((float)(sum / 60000), stats.ExpectedCritMultiplier, "Analytic vs rolled crit " + chance, 0.015f);
            }
            truck.State.cards = new[] { new CardPick(UpgradeType.Regen, CardTier.Common, 0.02f), new CardPick(UpgradeType.Regen, CardTier.Legendary, 0.25f), new CardPick(UpgradeType.XpGain, CardTier.Rare, 0.5f), new CardPick(UpgradeType.Luck, CardTier.Rare, 0.5f) };
            truck.State.cardLevels = new int[0]; stats.RefreshCards();
            Near(stats.RegenPerSecond, 0.0005f * 2.25f, "Regen stacking preserved");
            Near(stats.XpGainMultiplier, 1.5f, "XP stacking preserved");
            Near(Cards.LuckFactor(stats.Luck), 2f, "Luck stacking preserved");
            float legendary = Cards.RiggedChancePercent(CardTier.Legendary, 1f, stats.Luck);
            Near(legendary, 0.06f, "Luck still raises rarity");
            // Save data stays compatible: new XP rules require no new per-run fields.
            var restored = JsonUtility.FromJson<TruckState>(JsonUtility.ToJson(truck.State));
            Require(restored.cards.Length == 4 && restored.level == 100, "Card/level save roundtrip.");
            return "Passed level scaling, eight crit distributions, conditional offers, Regen/XP/Luck stacking and save roundtrip.";
        }
        finally { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(definition); }
    }

    public static string Play()
    {
        Require(EditorApplication.isPlaying && DebugOptions.MuteAll && DebugOptions.BlockMouse, "Run muted TestMode on the polygon first.");
        var gm = GameManager.Instance; var truck = gm.LocalTruck; var ants = AntManager.Instance;
        Require(TestPolygon.Contains(truck.transform.position), "Stay on the test polygon.");
        var stats = truck.Stats;
        float before = AnthillSystem.TruckDps(truck);
        stats.ApplyPick(new CardPick(UpgradeType.CritChance, CardTier.Legendary, 0.5f));
        float crit = AnthillSystem.TruckDps(truck);
        stats.ApplyPick(new CardPick(UpgradeType.ReloadSpeed, CardTier.Legendary, 0.5f));
        float reload = AnthillSystem.TruckDps(truck);
        stats.ApplyPick(new CardPick(UpgradeType.AmmoCapacity, CardTier.Legendary, 0.5f));
        float mag = AnthillSystem.TruckDps(truck);
        Require(crit > before && reload > crit && mag > reload, "Director ignored a weapon card.");
        var target = ants.DebugSpawn(AntRoleType.Soldier, truck.transform.position + Vector3.forward * 5f);
        Require(target != null, "Missing skill target.");
        try {
            target.maxHealth = target.health = 100000f;
            var rebuild = typeof(AntManager).GetMethod("RebuildGrid", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(rebuild != null, "Grid rebuild hook missing."); rebuild.Invoke(ants, null);
            typeof(TruckSkills).GetMethod("CastThunder", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(truck.Skills, null);
            Require(target.health < 100000f, "Thunder failed to damage a live target.");
            typeof(TruckSkills).GetMethod("CastFireNova", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(truck.Skills, null);
            Near(target.fireStackDps, SkillInfo.FireNovaDps * truck.Skills.FireNovaDamageFactor, "Nova live burn");
            ants.ApplyBleed(target, 5f, truck.Id);
            target.poisonStacks = target.fireStacks = 0; target.bleedTick = 0f;
            float hp = target.health;
            typeof(AntManager).GetMethod("UpdateStatus", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ants, new object[] { target, 0.01f });
            Near(hp - target.health, SkillInfo.BleedDps * truck.Skills.CaltropsDamageFactor * AmmoInfo.DotTick * Difficulty.PlayerDamage(truck.Id), "Scaled live bleed", 0.02f);
            return $"Live skill hits/burn/bleed passed; Director DPS {before:F1} -> crit {crit:F1} -> reload {reload:F1} -> magazine {mag:F1}.";
        }
        finally { target.poisonStacks = target.fireStacks = 0; target.bleedUntil = 0f; target.dummy = false; if (target.alive) target.Kill(0); }
    }

    public static string Ui()
    {
        Require(EditorApplication.isPlaying && Time.frameCount > 10, "Play frames must advance.");
        var garage = GameManager.Instance.garage;
        string path = UiAudit.ReportPath;
        byte[] previous = System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
        try {
            garage.Open();
            var placeType = typeof(GarageView).GetNestedType("Place", BindingFlags.NonPublic);
            typeof(GarageView).GetMethod("Select", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(garage.View, new object[] { Enum.Parse(placeType, "Skills"), 0 });
            var options = (System.Collections.IEnumerable)typeof(GarageView).GetField("options", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(garage.View);
            var results = new List<string>();
            foreach (var skill in new[] { SkillType.Caltrops, SkillType.Thunder, SkillType.FireNova }) {
                object option = options.Cast<object>().First(x => (SkillType)x.GetType().GetField("skill").GetValue(x) == skill);
                typeof(GarageView).GetMethod("Preview", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(garage.View, new[] { option });
                var labels = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>();
                var texts = labels.Select(x => x.text).ToArray();
                int current = UiAudit.RunAllScales();
                var now = Findings(UiAudit.LastReport);
                for (int i = 0; i < labels.Length; i++) labels[i].text = LegacyText(texts[i]);
                int baseline = UiAudit.RunAllScales();
                var old = Findings(UiAudit.LastReport);
                for (int i = 0; i < labels.Length; i++) labels[i].text = texts[i];
                var added = now.Except(old).ToArray();
                Require(added.Length == 0 && current <= baseline, "New UI findings: " + string.Join("; ", added));
                results.Add($"{skill}: {current} vs old-text {baseline}, no new findings");
            }
            return "Skills UI comparison at all scales: " + string.Join("; ", results) + $"; frame {Time.frameCount}.";
        }
        finally {
            garage.Close();
            if (previous != null) System.IO.File.WriteAllBytes(path, previous);
            else if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }

    static string[] Findings(string report) => System.Text.RegularExpressions.Regex.Matches(report, @"#\d+\s+(\S+)[^\r\n]*\r?\n\s+([^\r\n]+)")
        .Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value + "|" + x.Groups[2].Value.Split('"')[0].Trim()).ToArray();

    static string LegacyText(string text)
    {
        string fire = $"Поджигает муравьёв вокруг (радиус {SkillInfo.FireNovaRadius:0.#} м, как у ледяной волны): горение {AmmoInfo.FireDps:0} урона/с на {SkillInfo.FireNovaSeconds:0} с, как у огненных патронов. Перезарядка {150f / 60f:0.##} мин.";
        text = text.Replace(SkillInfo.Description(SkillType.FireNova), fire);
        text = text.Replace(SkillInfo.Description(SkillType.Thunder), SkillInfo.Description(SkillType.Thunder).Replace("220 урона", "100 урона").Replace($"{90f / 60f:0.##} мин.", "4 мин."));
        text = text.Replace(SkillInfo.Description(SkillType.Caltrops), SkillInfo.Description(SkillType.Caltrops).Replace("20 урона/с", "8 урона/с").Replace("8 урона/с на", "5 урона/с на").Replace("Перезарядка 1 мин.", "Перезарядка 2 мин."));
        foreach (var row in new[] { (SkillType.Caltrops, 120f), (SkillType.Thunder, 240f), (SkillType.FireNova, 150f) }) {
            string current = $"клавиша {SkillInfo.KeyName(row.Item1)}, перезарядка {SkillInfo.BaseCooldown(row.Item1) / 60f:0.##} мин";
            string previous = $"клавиша {SkillInfo.KeyName(row.Item1)}, перезарядка {row.Item2 / 60f:0} мин";
            text = text.Replace(current, previous);
        }
        return text;
    }
}
