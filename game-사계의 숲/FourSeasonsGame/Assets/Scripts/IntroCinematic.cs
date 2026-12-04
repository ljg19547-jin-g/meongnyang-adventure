using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 실제 3D 디오라마를 가로지르는 약 40초짜리 인트로 카메라 연출.
    /// 하늘 → 봄의 성 → 여름의 성 → 가을의 성 → 겨울의 성 → 시작의 마을 분수(천구의).
    /// </summary>
    public static class IntroCinematic
    {
        public const float Duration = 40f;
        public const float TitleStart = 33f;

        struct Key
        {
            public float t; public Vector3 pos; public Vector3 look;
            public Key(float t, Vector3 p, Vector3 l) { this.t = t; pos = p; look = l; }
        }

        // 배치: 별빛 광장(원점) → 봄·여름·가을·겨울 섬(X로 600m 간격)의 성을 차례로 지난 뒤 광장 분수로 돌아온다.
        static Key CastleKey(float t, int s)
        {
            Vector3 c = WorldMap.CastlePos(s);
            return new Key(t, c + new Vector3(-70f, 36f, -78f), c + new Vector3(0f, 14f, 0f));
        }
        static readonly Key[] keys =
        {
            new Key(0f,  new Vector3(0, 150, -340),   new Vector3(0, 20, 0)),
            new Key(5f,  new Vector3(-40, 58, -170),  new Vector3(0, 12, 0)),
            CastleKey(10f, 0),
            CastleKey(15f, 1),
            CastleKey(20f, 2),
            CastleKey(25f, 3),
            new Key(29f, new Vector3(1700, 230, -420), new Vector3(1200, 0, 0)),
            new Key(33f, new Vector3(160, 90, -190),  new Vector3(0, 10, 0)),
            new Key(37f, new Vector3(18, 12, -52),    new Vector3(0, 8, 0)),
            new Key(40f, new Vector3(0, 6.5f, -34),   new Vector3(0, 9, 0)),
        };
        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        public static void Evaluate(float time, out Vector3 pos, out Vector3 look)
        {
            time = Mathf.Clamp(time, 0f, Duration);
            int i = 0;
            while (i < keys.Length - 2 && time > keys[i + 1].t) i++;
            float u = Mathf.InverseLerp(keys[i].t, keys[i + 1].t, time);
            u = Mathf.SmoothStep(0f, 1f, u * 0.6f + u * u * (3f - 2f * u) * 0.4f);
            int a = Mathf.Max(i - 1, 0), d = Mathf.Min(i + 2, keys.Length - 1);
            pos = CatmullRom(keys[a].pos, keys[i].pos, keys[i + 1].pos, keys[d].pos, u);
            look = CatmullRom(keys[a].look, keys[i].look, keys[i + 1].look, keys[d].look, u);
            // 아주 작은 흔들림
            pos += new Vector3(Mathf.Sin(time * 0.7f), Mathf.Sin(time * 0.53f) * 0.6f, 0f) * 0.25f;
        }
    }
}
