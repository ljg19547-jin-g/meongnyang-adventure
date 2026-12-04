using UnityEngine;

namespace FourSeasons
{
    /// <summary>등불 퀘스트 목표. 꺼진 채로 있다가 플레이어가 밝히면(QuestManager.LampLit) 불빛과 반짝임이 켜진다.</summary>
    public class QuestLamp : MonoBehaviour
    {
        public Light glow;
        public Color color = new Color(1f, 0.8f, 0.5f);
        bool lit;
        float t;

        void OnEnable() { QuestManager.LampLit += OnLit; if (glow != null && !lit) glow.enabled = false; }
        void OnDisable() { QuestManager.LampLit -= OnLit; }

        void OnLit(Vector3 p)
        {
            Vector3 d = p - transform.position; d.y = 0;
            if (lit || d.sqrMagnitude > 36f) return;
            lit = true;
            if (glow != null) glow.enabled = true;
            Fx.Burst(transform.position + Vector3.up * 2f, color, 40, 6f, 0.35f, -0.03f);
        }

        void Update()
        {
            if (!lit || glow == null) return;
            t += Time.deltaTime;
            glow.intensity = Mathf.Lerp(0f, 2.4f, Mathf.Clamp01(t / 0.8f)) * (0.9f + 0.1f * Mathf.Sin(Time.time * 7f));
        }
    }
}
