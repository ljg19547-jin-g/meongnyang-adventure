using UnityEngine;

namespace FourSeasons
{
    /// <summary>분수 위에서 돌아가는 황금 천구의. 계절 조각을 모을수록 빨라지고 밝아진다.</summary>
    public class ArmillarySphere : MonoBehaviour
    {
        public Transform[] rings;
        public Light glow;
        public Renderer core;
        [Range(0, 4)] public int awakened = 0;

        void Update()
        {
            float speed = 12f + awakened * 18f;
            if (rings != null)
            {
                for (int i = 0; i < rings.Length; i++)
                {
                    if (rings[i] == null) continue;
                    Vector3 axis = i == 0 ? Vector3.up : (i == 1 ? Vector3.right : Vector3.forward);
                    rings[i].Rotate(axis, speed * (1f + i * 0.35f) * Time.deltaTime, Space.Self);
                }
            }
            float k = 0.25f + awakened * 0.25f;
            if (glow != null) glow.intensity = Mathf.Lerp(glow.intensity, 1.5f + awakened * 2.5f, Time.deltaTime * 2f);
            if (core != null && core.sharedMaterial != null)
            {
                core.material.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.4f) * (1f + k * 3f));
            }
        }
    }
}
