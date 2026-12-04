using System.Collections;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>플레이어 체력. 쓰러지면 지금 있는 맵의 마을(광장은 분수 앞)에서 다시 일어난다.</summary>
    public class PlayerStats : MonoBehaviour
    {
        public static PlayerStats Instance { get; private set; }
        public float maxHp = 100f;
        public float hp;
        public bool Dead { get; private set; }

        float invuln;
        float lastHit = -99f;

        void Awake() { Instance = this; hp = maxHp; }

        /// <summary>강화 단계에 맞춰 최대 체력을 갱신한다. fill이면 증가분만큼 채운다.</summary>
        public void RefreshMax(bool fill)
        {
            var pr = PlayerProgress.Instance; if (pr == null) return;
            float old = maxHp; maxHp = pr.MaxHp;
            if (fill) hp = Mathf.Min(maxHp, hp + (maxHp - old)); else hp = Mathf.Min(hp, maxHp);
        }

        void Update()
        {
            invuln -= Time.deltaTime;
            // 전투가 6초 멈추면 천천히 회복
            if (!Dead && Time.time - lastHit > 6f && hp < maxHp) hp = Mathf.Min(maxHp, hp + (2f + maxHp * 0.01f) * Time.deltaTime);
        }

        public void Damage(float d)
        {
            if (Dead || invuln > 0f) return;
            hp -= d; invuln = 0.5f; lastHit = Time.time;
            if (GameFlow.Instance != null) GameFlow.Instance.Hurt();
            var ca = ThirdPersonController.Instance != null ? ThirdPersonController.Instance.charAnim : null;
            if (hp <= 0f) { if (ca != null) ca.PlayHold("fall"); StartCoroutine(Die()); }
            else if (ca != null) ca.PlayOnce("hit", 1.3f, 0.05f, 0.45f);
        }

        public void Heal(float h) { if (!Dead) { hp = Mathf.Min(maxHp, hp + h); Fx.Burst(transform.position + Vector3.up * 1f, new Color(0.5f, 1f, 0.6f), 18, 2.5f, 0.2f, -0.05f); } }

        IEnumerator Die()
        {
            Dead = true;
            var tpc = ThirdPersonController.Instance;
            if (tpc != null) tpc.controlEnabled = false;
            if (GameFlow.Instance != null) GameFlow.Instance.Toast("쓰러졌어요… 마을에서 다시 일어납니다", 3f);
            yield return new WaitForSeconds(2.5f);
            if (tpc != null)
            {
                int m = WorldMap.MapIndex(tpc.transform.position);
                tpc.Teleport(WorldMap.RespawnPos(m));
                tpc.controlEnabled = true; if (tpc.charAnim != null) tpc.charAnim.ReleaseHold();
            }
            hp = maxHp; invuln = 2f; Dead = false;
            Enemy.ResetAll();
        }
    }
}
