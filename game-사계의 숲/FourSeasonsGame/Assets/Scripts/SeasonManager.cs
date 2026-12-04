using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FourSeasons
{
    [System.Serializable]
    public class SeasonLook
    {
        public string title;
        public string subtitle;
        public float anchorX;   // (사용 안 함, 예전 배치 호환)
        public Color sky = Color.white;
        public Color ambientSky = Color.gray;
        public Color ambientEquator = Color.gray;
        public Color ambientGround = Color.gray;
        public Color fog = Color.gray;
        public Color sun = Color.white;
        public float sunIntensity = 1f;
        public Color filter = Color.white;
    }

    /// <summary>
    /// 포커스(플레이어 또는 인트로 카메라 목표)의 X 위치에 따라 사계절 분위기를 연속적으로 섞는다.
    /// 하늘색, 안개, 조명, 포스트 프로세싱 색, 계절 파티클 양을 함께 바꾼다.
    /// </summary>
    public class SeasonManager : MonoBehaviour
    {
        public Transform focus;
        public Light sun;
        public Material skyMaterial;
        public Volume volume;
        public SeasonLook[] looks;
        public Transform fxRoot;
        public ParticleSystem[] seasonFx;
        public float[] fxBaseRate;
        public float fxHeight = 14f;

        public int CurrentIndex { get; private set; }      // 가장 강한 계절(0~3)
        public bool InVillage { get; private set; }        // 마을 분위기가 더 강함
        public float[] Weights { get; private set; } = new float[5];

        ColorAdjustments colorAdj;

        void Start()
        {
            if (volume != null && volume.profile != null) volume.profile.TryGet(out colorAdj);
            Apply();
        }

        void LateUpdate() { Apply(); }

        public void Apply()
        {
            if (colorAdj == null && volume != null && volume.profile != null) volume.profile.TryGet(out colorAdj);
            if (focus == null || looks == null || looks.Length < 5) return;
            WorldMap.Weights(focus.position, Weights);
            Color sky = Color.black, aSky = Color.black, aEq = Color.black, aGr = Color.black,
                  fog = Color.black, sunC = Color.black, filter = Color.black;
            float sunI = 0f;
            int best = 0; float bw = -1f;
            for (int i = 0; i < 5; i++)
            {
                float w = Weights[i];
                if (i < 4 && w > bw) { bw = w; best = i; }
                var l = looks[i];
                sky += l.sky * w; aSky += l.ambientSky * w; aEq += l.ambientEquator * w; aGr += l.ambientGround * w;
                fog += l.fog * w; sunC += l.sun * w; filter += l.filter * w; sunI += l.sunIntensity * w;
            }
            CurrentIndex = best;
            InVillage = Weights[4] > 0.5f;

            RenderSettings.ambientSkyColor = aSky;
            RenderSettings.ambientEquatorColor = aEq;
            RenderSettings.ambientGroundColor = aGr;
            RenderSettings.fogColor = fog;
            if (skyMaterial != null) skyMaterial.SetColor("_SkyTint", sky);
            if (sun != null) { sun.color = sunC; sun.intensity = sunI; }
            if (colorAdj != null) colorAdj.colorFilter.value = filter;

            if (fxRoot != null)
            {
                fxRoot.position = new Vector3(focus.position.x, fxHeight, focus.position.z);
            }
            if (seasonFx != null)
            {
                for (int i = 0; i < seasonFx.Length && i < 4; i++)
                {
                    if (seasonFx[i] == null) continue;
                    var e = seasonFx[i].emission;
                    float baseRate = (fxBaseRate != null && i < fxBaseRate.Length) ? fxBaseRate[i] : 30f;
                    e.rateOverTime = baseRate * Weights[i];
                }
            }
        }
    }
}
