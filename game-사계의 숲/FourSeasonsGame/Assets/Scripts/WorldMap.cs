using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// 월드 배치 정보(런타임·빌더 공용).
    /// 별빛 광장(분수 포탈)과 봄·여름·가을·겨울 네 개의 독립된 섬 맵이 X축 방향으로 600m 간격으로 떠 있다.
    /// 계절 맵마다: 서쪽 끝 마을(귀환 포탈) → 구불구불한 길 → 사냥터 3곳(1~3단계) → 성 앞마당(수호자) → 성.
    /// </summary>
    public static class WorldMap
    {
        public const int Plaza = 4;
        public const float Spacing = 600f;
        public const float SeasonRx = 150f, SeasonRz = 112f;   // 계절 섬 기준 타원 반지름
        public const float PlazaR = 60f;                       // 광장 섬 반지름
        public const float VillageR = 31f;                     // 계절 마을 반지름

        public static readonly string[] SeasonNames = { "봄", "여름", "가을", "겨울" };
        public static readonly string[] MapTitles = { "벚꽃 마을", "반딧불 마을", "단풍 마을", "설화 마을", "별빛 광장" };

        public static Vector3 Origin(int m) { return m >= Plaza ? Vector3.zero : new Vector3((m + 1) * Spacing, 0f, 0f); }

        /// <summary>월드 좌표가 속한 맵(0~3 계절, 4 광장).</summary>
        public static int MapIndex(Vector3 p)
        {
            if (p.x < Spacing * 0.5f) return Plaza;
            return Mathf.Clamp(Mathf.FloorToInt((p.x - Spacing * 0.5f) / Spacing), 0, 3);
        }

        /// <summary>-1: 광장, 0~3: 계절 맵.</summary>
        public static int Region(Vector3 p) { int m = MapIndex(p); return m == Plaza ? -1 : m; }

        // ---------------------------------------------------------------- 섬 모양
        static float Shape(int s, float ang)
        {
            float ph = 1.3f * (s + 1);
            return 1f + 0.10f * Mathf.Sin(2f * ang + ph) + 0.07f * Mathf.Sin(3f * ang + 2f * ph) + 0.04f * Mathf.Sin(5f * ang + 3f * ph);
        }

        /// <summary>맵 중심에서 각도 방향으로의 섬 가장자리까지 거리.</summary>
        public static float Radius(int m, float ang)
        {
            if (m >= Plaza) return PlazaR;
            float c = Mathf.Cos(ang) / SeasonRx, sn = Mathf.Sin(ang) / SeasonRz;
            float re = 1f / Mathf.Sqrt(c * c + sn * sn);
            return re * Shape(m, ang);
        }

        public static bool InsideIsland(Vector3 p, float margin = 0f)
        {
            int m = MapIndex(p);
            Vector3 q = p - Origin(m);
            float ang = Mathf.Atan2(q.z, q.x);
            return new Vector2(q.x, q.z).magnitude < Radius(m, ang) - margin;
        }

        /// <summary>맵 안쪽 방향으로 밀어 넣는다(가장자리 밖으로 나갔을 때).</summary>
        public static Vector3 ClampInside(Vector3 p, float margin)
        {
            int m = MapIndex(p);
            Vector3 o = Origin(m), q = p - o; q.y = 0f;
            float ang = Mathf.Atan2(q.z, q.x);
            float lim = Radius(m, ang) - margin;
            if (q.magnitude <= lim) return p;
            q = q.normalized * lim;
            return new Vector3(o.x + q.x, p.y, o.z + q.z);
        }

        /// <summary>섬 가장자리 둘레 점들(로컬 XZ). 지형·림 메시 생성용.</summary>
        public static List<Vector2> Outline(int m, int n, float inset = 0f)
        {
            var l = new List<Vector2>();
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                float r = Radius(m, a) - inset;
                l.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            return l;
        }

        public static float MapExtent(int m) { return m >= Plaza ? PlazaR : Mathf.Max(SeasonRx, SeasonRz) * 1.18f; }

        // ---------------------------------------------------------------- 계절 맵 배치 (모두 월드 좌표)
        struct Param { public float vz, cz, a1, l1, p1, a2, l2, p2; }
        static readonly Param[] P =
        {
            new Param { vz = -6f,  cz = 26f,  a1 = 36f,  l1 = 38f, p1 = 0.4f, a2 = 10f, l2 = 13f, p2 = 1.0f },
            new Param { vz = 10f,  cz = -24f, a1 = -40f, l1 = 42f, p1 = 0.9f, a2 = 12f, l2 = 15f, p2 = 2.2f },
            new Param { vz = -12f, cz = 30f,  a1 = 34f,  l1 = 30f, p1 = 2.0f, a2 = 14f, l2 = 11f, p2 = 0.3f },
            new Param { vz = 4f,   cz = -22f, a1 = -38f, l1 = 36f, p1 = 0.2f, a2 = 16f, l2 = 14f, p2 = 1.7f },
        };
        const float VillageX = -102f, CourtX = 84f, RoadStartX = -72f;

        public static Vector3 VillageCenter(int s) { return Origin(s) + new Vector3(VillageX, 0f, P[s].vz); }
        /// <summary>마을 귀환 포탈.</summary>
        public static Vector3 PortalPos(int s) { return VillageCenter(s); }
        /// <summary>포탈로 도착했을 때 서는 자리.</summary>
        public static Vector3 ArrivalPos(int s) { return VillageCenter(s) + new Vector3(5.2f, 0.1f, -1.0f); }
        public static Vector3 CourtPos(int s) { return Origin(s) + new Vector3(CourtX, 0f, P[s].cz); }
        public static Vector3 CastlePos(int s) { return CourtPos(s) + new Vector3(27f, 0f, 3f * Mathf.Sign(P[s].a1)); }

        static readonly Vector2[][] roadCache = new Vector2[4][];
        /// <summary>마을 → 구불구불한 길 → 성 앞마당 (월드 XZ 꺾은선).</summary>
        public static Vector2[] Road(int s)
        {
            if (roadCache[s] != null) return roadCache[s];
            var p = P[s]; var o = Origin(s);
            var l = new List<Vector2>();
            float x0 = RoadStartX, x1 = CourtX;
            l.Add(new Vector2(o.x + VillageX + 12f, o.z + p.vz));
            for (float x = x0; x < x1 + 0.1f; x += 5f)
            {
                float t = Mathf.InverseLerp(x0, x1, x);
                float bump = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.7f);
                float z = Mathf.Lerp(p.vz, p.cz, Mathf.SmoothStep(0f, 1f, t))
                        + p.a1 * Mathf.Sin((x + 100f) / p.l1 * 1f + p.p1) * bump * 0.55f
                        + p.a2 * Mathf.Sin((x + 100f) / p.l2 + p.p2) * bump * 0.5f;
                l.Add(new Vector2(o.x + x, o.z + z));
            }
            roadCache[s] = l.ToArray();
            return roadCache[s];
        }

        /// <summary>길 위 비율(0~1) 지점과 그 방향.</summary>
        public static Vector2 RoadAt(int s, float f, out Vector2 dir)
        {
            var r = Road(s);
            float tot = 0f; for (int i = 1; i < r.Length; i++) tot += (r[i] - r[i - 1]).magnitude;
            float want = Mathf.Clamp01(f) * tot, acc = 0f;
            for (int i = 1; i < r.Length; i++)
            {
                float len = (r[i] - r[i - 1]).magnitude;
                if (acc + len >= want || i == r.Length - 1)
                {
                    float t = len > 0f ? (want - acc) / len : 0f;
                    dir = (r[i] - r[i - 1]).normalized;
                    return Vector2.Lerp(r[i - 1], r[i], Mathf.Clamp01(t));
                }
                acc += len;
            }
            dir = Vector2.right; return r[0];
        }

        static readonly float[] FieldFrac = { 0.30f, 0.56f, 0.80f };
        /// <summary>사냥터 중심(단계 t = 0,1,2). 길에서 옆으로 비껴 있다.</summary>
        public static Vector3 FieldCenter(int s, int t)
        {
            var c = RoadAt(s, FieldFrac[t], out var d);
            var side = new Vector2(-d.y, d.x) * ((t % 2 == 0) ? 1f : -1f) * 24f;
            return new Vector3(c.x + side.x, 0f, c.y + side.y);
        }

        /// <summary>사냥터 진영 3곳(중심 둘레).</summary>
        public static Vector3[] Camps(int s, int t)
        {
            var c = FieldCenter(s, t);
            return new[] { c + new Vector3(9f, 0f, 4f), c + new Vector3(-8f, 0f, 7f), c + new Vector3(1f, 0f, -10f) };
        }

        /// <summary>등불 퀘스트 목표 3곳: 각 사냥터 바깥쪽.</summary>
        public static Vector3[] Landmarks(int s)
        {
            var r = new Vector3[3];
            for (int t = 0; t < 3; t++)
            {
                var c = FieldCenter(s, t);
                var rd = RoadAt(s, FieldFrac[t], out var d);
                Vector3 outward = new Vector3(c.x - rd.x, 0f, c.y - rd.y).normalized;
                r[t] = c + outward * 14f;
            }
            return r;
        }

        // ---------------------------------------------------------------- 광장
        public static Vector3 FountainPos { get { return Vector3.zero; } }
        /// <summary>광장 둘레의 계절 포탈 4개(봄 북서, 여름 북동, 가을 남동, 겨울 남서). 각 포탈은 광장 중심을 바라본다.</summary>
        public static readonly float[] HubPortalAngle = { 135f, 45f, 315f, 225f };
        public const float HubPortalR = 36f, PlazaStoneR = 26f;
        public static Vector3 HubPortalPos(int s)
        {
            float a = HubPortalAngle[s] * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * HubPortalR, 0f, Mathf.Sin(a) * HubPortalR);
        }
        /// <summary>계절 맵에서 광장으로 돌아왔을 때 서는 자리: 그 계절 포탈 바로 앞(광장 쪽).</summary>
        public static Vector3 HubArrival(int s) { var p = HubPortalPos(s); return p * ((HubPortalR - 6.5f) / HubPortalR) + Vector3.up * 0.1f; }
        public static Vector3 PlazaSpawn { get { return new Vector3(0f, 0.1f, -14f); } }

        /// <summary>플레이어가 쓰러졌을 때 깨어나는 자리(현재 맵의 마을, 광장은 분수 앞).</summary>
        public static Vector3 RespawnPos(int m) { return m >= Plaza ? PlazaSpawn : ArrivalPos(m); }

        // ---------------------------------------------------------------- 분위기 가중치(봄,여름,가을,겨울,광장) : 맵마다 한 가지 분위기
        public static void Weights(Vector3 p, float[] w)
        {
            for (int i = 0; i < w.Length; i++) w[i] = 0f;
            w[MapIndex(p)] = 1f;
        }

        public static float DistToPolyline(Vector2 p, Vector2[] line)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector2 a = line[i], b = line[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
            return best;
        }
    }
}
