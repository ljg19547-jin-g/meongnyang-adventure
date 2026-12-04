using UnityEngine;

namespace FourSeasons
{
    /// <summary>계절 조각: 가까이 가면 획득. 4개를 모으면 중앙 천구의가 깨어난다.</summary>
    public class SeasonShard : MonoBehaviour
    {
        public int seasonIndex;
        public float pickupRadius = 1.8f;
        Vector3 basePos;
        bool collected;

        void Start() { basePos = transform.position; }

        void Update()
        {
            if (collected) return;
            float t = Time.time;
            transform.position = basePos + Vector3.up * Mathf.Sin(t * 2f + seasonIndex) * 0.25f;
            transform.Rotate(0f, 70f * Time.deltaTime, 0f, Space.World);

            var p = ThirdPersonController.Instance;
            if (p == null || !p.controlEnabled) return;
            Vector3 d = p.transform.position + Vector3.up - transform.position;
            if (d.sqrMagnitude < pickupRadius * pickupRadius)
            {
                collected = true;
                if (GameFlow.Instance != null) GameFlow.Instance.OnShardCollected(seasonIndex);
                gameObject.SetActive(false);
            }
        }
    }
}
