using UnityEngine;

namespace FourSeasons
{
    /// <summary>하늘에 떠 있는 작은 섬이 천천히 위아래로 떠다니고 아주 조금 돈다.</summary>
    public class FloatBob : MonoBehaviour
    {
        public float amplitude = 1.2f;
        public float speed = 0.35f;
        public float phase;
        public float spin = 1.5f;     // 초당 도
        Vector3 basePos;
        float baseYaw;

        void Start() { basePos = transform.position; baseYaw = transform.eulerAngles.y; }

        void Update()
        {
            float t = Time.time * speed + phase;
            transform.position = basePos + new Vector3(0f, Mathf.Sin(t) * amplitude, 0f);
            transform.rotation = Quaternion.Euler(Mathf.Sin(t * 0.7f) * 1.2f, baseYaw + Time.time * spin, Mathf.Cos(t * 0.6f) * 1.0f);
        }
    }
}
