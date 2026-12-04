using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 계절 포탈. hub=true는 별빛 광장 둘레의 계절 문(season 계절로 이동),
    /// hub=false는 계절 마을의 귀환 포탈(광장의 그 계절 문 앞으로 돌아간다). 가까이 가서 [F]를 누르면 GameUI가 이동시킨다.
    /// </summary>
    public class Portal : MonoBehaviour
    {
        public static readonly List<Portal> All = new List<Portal>();
        public bool hub;
        public int season;
        public float radius = 5.5f;
        public Color color = new Color(0.75f, 0.6f, 1f);
        public Transform spin;          // 천천히 도는 장식(선택)
        public Light glow;
        public ParticleSystem swirl;    // 계절 파티클(꽃잎·잎·낙엽·눈)
        public Renderer vortex;         // 문 안쪽 소용돌이 면
        public GameObject lockedVeil;   // 잠겨 있을 때 보이는 얇은 막

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        float t0;
        void Start() { t0 = Random.value * 10f; }

        public bool Open { get { return !hub || QuestManager.IsOpen(season); } }

        void Update()
        {
            bool open = Open;
            if (spin != null)
            {
                if (spin.gameObject.activeSelf != open) spin.gameObject.SetActive(open);   // 잠긴 문은 소용돌이를 멈추고 숨긴다
                spin.Rotate(0f, 0f, 70f * Time.deltaTime, Space.Self);
            }
            if (glow != null) glow.intensity = (open ? 3.2f : 1.0f) + (open ? 1.0f : 0.3f) * Mathf.Sin((Time.time + t0) * 2.2f);
            if (vortex != null && vortex.enabled != open) vortex.enabled = open;
            if (lockedVeil != null && lockedVeil.activeSelf == open) lockedVeil.SetActive(!open);
            if (swirl != null)
            {
                var em = swirl.emission;
                em.rateOverTimeMultiplier = open ? 22f : 3f;
            }
        }
    }
}
