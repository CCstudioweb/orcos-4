using UnityEngine;

namespace Orcos4.Gameplay
{
    public enum SalouDifficulty
    {
        Turista = 0,
        TemporadaAlta = 1,
        AgostoSalou = 2
    }

    public struct SalouDifficultyProfile
    {
        public string DisplayName;
        public string ShortSummary;
        public float EnemyHpMult;
        public float EnemySpeedMult;
        public float EnemyCountMult;
        public int StartingGold;
        public int RiftHealth;
        public float GoldRewardMult;
    }

    /// <summary>
    /// Pure difficulty &amp; sublinear Co-Op scaling rules for Orcs Must Die! in Salou.
    /// Zero mutable static fields (Unity 6 Roslyn UAL0010 / UAL0013 compliant).
    /// </summary>
    public static class SalouDifficultyRules
    {
        public static SalouDifficultyProfile GetProfile(SalouDifficulty diff)
        {
            switch (diff)
            {
                case SalouDifficulty.Turista:
                    return new SalouDifficultyProfile
                    {
                        DisplayName = "TURISTA",
                        ShortSummary = "Fácil · 25 Grieta · $750",
                        EnemyHpMult = 0.80f,
                        EnemySpeedMult = 0.92f,
                        EnemyCountMult = 0.85f,
                        StartingGold = 750,
                        RiftHealth = 25,
                        GoldRewardMult = 1.10f
                    };

                case SalouDifficulty.AgostoSalou:
                    return new SalouDifficultyProfile
                    {
                        DisplayName = "AGOSTO EN SALOU",
                        ShortSummary = "Difícil · 12 Grieta · $450",
                        EnemyHpMult = 1.35f,
                        EnemySpeedMult = 1.12f,
                        EnemyCountMult = 1.20f,
                        StartingGold = 450,
                        RiftHealth = 12,
                        GoldRewardMult = 0.90f
                    };

                case SalouDifficulty.TemporadaAlta:
                default:
                    return new SalouDifficultyProfile
                    {
                        DisplayName = "TEMPORADA ALTA",
                        ShortSummary = "Normal · 20 Grieta · $550",
                        EnemyHpMult = 1.00f,
                        EnemySpeedMult = 1.00f,
                        EnemyCountMult = 1.00f,
                        StartingGold = 550,
                        RiftHealth = 20,
                        GoldRewardMult = 1.00f
                    };
            }
        }

        public static float GetSpawnIntervalMultiplier(SalouDifficulty diff)
        {
            switch (diff)
            {
                case SalouDifficulty.Turista:
                    return 1.15f;
                case SalouDifficulty.AgostoSalou:
                    return 0.82f;
                case SalouDifficulty.TemporadaAlta:
                default:
                    return 1.00f;
            }
        }

        public static float GetCoopCountMultiplier(int players)
        {
            switch (Mathf.Clamp(players, 1, 4))
            {
                case 2: return 1.45f;
                case 3: return 1.85f;
                case 4: return 2.20f;
                default: return 1.00f;
            }
        }

        public static float GetCoopHpMultiplier(int players)
        {
            switch (Mathf.Clamp(players, 1, 4))
            {
                case 2: return 1.25f;
                case 3: return 1.50f;
                case 4: return 1.75f;
                default: return 1.00f;
            }
        }

        public static float GetCoopGoldMultiplier(int players)
        {
            switch (Mathf.Clamp(players, 1, 4))
            {
                case 2: return 0.80f;
                case 3: return 0.68f;
                case 4: return 0.60f;
                default: return 1.00f;
            }
        }

        public static int GetMaxBarricades(int players)
        {
            switch (Mathf.Clamp(players, 1, 4))
            {
                case 2: return 8;
                case 3: return 10;
                case 4: return 12;
                default: return 6;
            }
        }
    }
}
