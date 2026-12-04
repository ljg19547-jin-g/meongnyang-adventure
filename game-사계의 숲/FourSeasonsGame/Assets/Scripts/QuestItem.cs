using UnityEngine;

namespace FourSeasons
{
    /// <summary>퀘스트 수집품(벚꽃 송이, 반딧불 병, 감, 눈꽃 결정). 구역이 열리면 나타나고, 닿으면 획득.</summary>
    public class QuestItem : MonoBehaviour
    {
        public int season;
        public string itemName = "벚꽃 송이";
        public float pickupRadius = 1.6f;
        public static readonly System.Collections.Generic.List<QuestItem> All = new System.Collections.Generic.List<QuestItem>();

        Vector3 basePos;
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
        void Start() { basePos = transform.position; }

        void Update()
        {
            float t = Time.time + season * 1.3f + basePos.x;
            transform.position = basePos + Vector3.up * (0.15f + Mathf.Sin(t * 2.2f) * 0.18f);
            transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
            var p = ThirdPersonController.Instance;
            if (p == null || !p.controlEnabled) return;
            Vector3 d = p.transform.position + Vector3.up * 0.8f - transform.position;
            if (d.sqrMagnitude < pickupRadius * pickupRadius && QuestManager.Instance != null && QuestManager.Instance.WantsItem(season))
            {
                Fx.Burst(transform.position, Fx.SeasonColors[season], 18, 3.5f, 0.25f, -0.03f);
                Fx.Ring(basePos, 1.6f, Fx.SeasonColors[season], 0.45f);
                if (QuestManager.Instance != null) QuestManager.Instance.OnCollect(season, itemName);
                gameObject.SetActive(false);
            }
        }
    }
}
