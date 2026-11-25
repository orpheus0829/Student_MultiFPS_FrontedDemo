using UnityEngine;

public sealed class MatchHighlightConfig
{
    public const float FixedReplayDuration = 12f;
    public bool Enabled { get; private set; }
    public int SampleRate { get; private set; }
    public float PreRollDuration { get; private set; }
    public float PostRollDuration { get; private set; }
    public float MaximumClipDuration { get; private set; }
    public float ComboWindow { get; private set; }
    public float ScoreHoldDuration { get; private set; }
    public float ScoreHalfLife { get; private set; }
    public float HeadshotMultiplier { get; private set; }
    public float SniperHeadshotMultiplier { get; private set; }
    public float DoubleKillMultiplier { get; private set; }
    public float TripleKillMultiplier { get; private set; }
    public float QuadKillMultiplier { get; private set; }
    public float MultiKillMultiplier { get; private set; }
    public float UnknownWeaponScore { get; private set; }

    private readonly float[] _weaponScores;

    public MatchHighlightConfig(ModeConfigRegistry registry)
    {
        _weaponScores = new float[System.Enum.GetValues(typeof(WeaponCategory)).Length];
        Enabled = GetBool(registry, "highlight.enabled", true);
        SampleRate = Mathf.Clamp(GetInt(registry, "highlight.sampleRate", 20), 5, 60);
        PreRollDuration = FixedReplayDuration * 0.5f;
        PostRollDuration = FixedReplayDuration * 0.5f;
        MaximumClipDuration = FixedReplayDuration;
        ComboWindow = Mathf.Max(0.1f,
            GetFloat(registry, "highlight.comboWindow", 5f));
        ScoreHoldDuration = Mathf.Max(0f,
            GetFloat(registry, "highlight.scoreHoldDuration", 2f));
        ScoreHalfLife = Mathf.Max(0.1f,
            GetFloat(registry, "highlight.scoreHalfLife", 3f));
        UnknownWeaponScore = Mathf.Max(0f,
            GetFloat(registry, "highlight.score.unknown", 100f));

        SetWeaponScore(registry, WeaponCategory.AssaultRifle,
            "highlight.score.assaultRifle", 100f);
        SetWeaponScore(registry, WeaponCategory.BattleRifle,
            "highlight.score.battleRifle", 110f);
        SetWeaponScore(registry, WeaponCategory.SubmachineGun,
            "highlight.score.submachineGun", 105f);
        SetWeaponScore(registry, WeaponCategory.LightMachineGun,
            "highlight.score.lightMachineGun", 95f);
        SetWeaponScore(registry, WeaponCategory.Shotgun,
            "highlight.score.shotgun", 120f);
        SetWeaponScore(registry, WeaponCategory.MarksmanRifle,
            "highlight.score.marksmanRifle", 125f);
        SetWeaponScore(registry, WeaponCategory.SniperRifle,
            "highlight.score.sniperRifle", 130f);
        SetWeaponScore(registry, WeaponCategory.Pistol,
            "highlight.score.pistol", 145f);
        SetWeaponScore(registry, WeaponCategory.Revolver,
            "highlight.score.revolver", 160f);
        SetWeaponScore(registry, WeaponCategory.Melee,
            "highlight.score.melee", 200f);

        HeadshotMultiplier = GetMultiplier(
            registry, "highlight.multiplier.headshot", 1.5f);
        SniperHeadshotMultiplier = GetMultiplier(
            registry, "highlight.multiplier.sniperHeadshot", 1.25f);
        DoubleKillMultiplier = GetMultiplier(
            registry, "highlight.multiplier.doubleKill", 1.5f);
        TripleKillMultiplier = GetMultiplier(
            registry, "highlight.multiplier.tripleKill", 2.2f);
        QuadKillMultiplier = GetMultiplier(
            registry, "highlight.multiplier.quadKill", 3.2f);
        MultiKillMultiplier = GetMultiplier(
            registry, "highlight.multiplier.multiKill", 4.5f);
    }

    public float GetWeaponScore(WeaponCategory? category)
    {
        if (!category.HasValue)
        {
            return UnknownWeaponScore;
        }

        int index = (int)category.Value;
        if (index < 0 || index >= _weaponScores.Length)
        {
            return UnknownWeaponScore;
        }
        return _weaponScores[index];
    }

    public float GetComboMultiplier(int comboCount)
    {
        if (comboCount >= 5)
        {
            return MultiKillMultiplier;
        }
        if (comboCount == 4)
        {
            return QuadKillMultiplier;
        }
        if (comboCount == 3)
        {
            return TripleKillMultiplier;
        }
        if (comboCount == 2)
        {
            return DoubleKillMultiplier;
        }
        return 1f;
    }

    private void SetWeaponScore(
        ModeConfigRegistry registry,
        WeaponCategory category,
        string key,
        float fallback)
    {
        _weaponScores[(int)category] = Mathf.Max(0f, GetFloat(registry, key, fallback));
    }

    private static float GetMultiplier(
        ModeConfigRegistry registry,
        string key,
        float fallback)
    {
        return Mathf.Max(0f, GetFloat(registry, key, fallback));
    }

    private static float GetFloat(ModeConfigRegistry registry, string key, float fallback)
    {
        return registry != null ? registry.GetFloat(key, fallback) : fallback;
    }

    private static int GetInt(ModeConfigRegistry registry, string key, int fallback)
    {
        return registry != null ? registry.GetInt(key, fallback) : fallback;
    }

    private static bool GetBool(ModeConfigRegistry registry, string key, bool fallback)
    {
        return registry != null ? registry.GetBool(key, fallback) : fallback;
    }
}

