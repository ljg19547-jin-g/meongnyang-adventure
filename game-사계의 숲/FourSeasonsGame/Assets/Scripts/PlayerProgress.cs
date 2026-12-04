using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 코인과 강화 단계. 모험 중 몬스터를 쓰러뜨려 얻은 코인으로 스킬·공격력·체력을 강화하고 회복약을 산다.
    /// 유료 결제는 없다.
    /// </summary>
    public class PlayerProgress : MonoBehaviour
    {
        public static PlayerProgress Instance { get; private set; }

        public const int MaxStat = 8;       // 공격력·체력 최대 단계
        public const int MaxSkill = 5;      // 스킬 최대 레벨
        public const int MaxPotions = 9;

        public int coins;
        public int atkLv, hpLv;
        public int[] skillLv = { 1, 1, 1, 1 };
        public int potions = 2;

        public System.Action<int> OnCoins;   // 증가량

        void Awake() { Instance = this; }

        // ---- 능력치
        public float AtkMul { get { return 1f + 0.13f * atkLv; } }
        public float MaxHp { get { return 100f + 24f * hpLv; } }
        public float SkillPower(int i) { return 1f + 0.30f * (skillLv[i] - 1); }
        public float SkillCdMul(int i) { return 1f - 0.07f * (skillLv[i] - 1); }

        // ---- 비용
        public int AtkCost { get { return 40 + 35 * atkLv + 8 * atkLv * atkLv; } }
        public int HpCost { get { return 36 + 32 * hpLv + 7 * hpLv * hpLv; } }
        public int SkillCost(int i) { int l = skillLv[i]; return 60 + 70 * l + 15 * l * l; }
        public const int PotionCost = 25;

        public bool CanBuyAtk { get { return atkLv < MaxStat && coins >= AtkCost; } }
        public bool CanBuyHp { get { return hpLv < MaxStat && coins >= HpCost; } }
        public bool CanBuySkill(int i) { return skillLv[i] < MaxSkill && coins >= SkillCost(i) && PlayerCombat.Instance != null && PlayerCombat.Instance.unlocked[i]; }
        public bool CanBuyPotion { get { return potions < MaxPotions && coins >= PotionCost; } }

        public void AddCoins(int n)
        {
            if (n <= 0) return;
            coins += n;
            if (OnCoins != null) OnCoins(n);
        }

        public bool BuyAtk() { if (!CanBuyAtk) return false; coins -= AtkCost; atkLv++; return true; }
        public bool BuyHp()
        {
            if (!CanBuyHp) return false;
            coins -= HpCost; hpLv++;
            var st = PlayerStats.Instance; if (st != null) { st.RefreshMax(true); }
            return true;
        }
        public bool BuySkill(int i) { if (!CanBuySkill(i)) return false; coins -= SkillCost(i); skillLv[i]++; return true; }
        public bool BuyPotion() { if (!CanBuyPotion) return false; coins -= PotionCost; potions++; return true; }

        /// <summary>회복약 사용. 최대 체력의 60% 회복.</summary>
        public bool UsePotion()
        {
            var st = PlayerStats.Instance;
            if (potions <= 0 || st == null || st.Dead || st.hp >= st.maxHp - 0.5f) return false;
            potions--;
            st.Heal(st.maxHp * 0.6f);
            return true;
        }

        // ---- 몬스터 난이도 곡선 (L = 계절*3 + 단계, 0~11). 마지막 계절 보스가 가장 어렵다.
        public static float MinionHp(int L) { return 30f * Mathf.Pow(1.27f, L); }
        public static float MinionDmg(int L) { return 6f * Mathf.Pow(1.17f, L); }
        public static float BossHp(int s) { return 380f * Mathf.Pow(1.62f, s); }
        public static float BossDmg(int s) { return 14f * Mathf.Pow(1.3f, s); }

        /// <summary>몬스터 단계(L=계절*3+단계)별 코인.</summary>
        public static int CoinsFor(int level, bool boss, int season)
        {
            if (boss) return 60 + season * 45;
            return 3 + 2 * level;
        }
    }
}
