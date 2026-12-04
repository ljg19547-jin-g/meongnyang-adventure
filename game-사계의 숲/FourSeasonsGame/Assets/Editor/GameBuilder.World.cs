#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FourSeasons.EditorTools
{
    /// <summary>
    /// 월드 구성: 별빛 광장(분수 포탈)과 봄·여름·가을·겨울 맵을 각각 따로 만든다.
    /// 맵마다 불규칙한 섬 모양, 서쪽 끝 마을(귀환 포탈) → 구불구불한 길 → 사냥터 3곳 → 성 앞마당 → 성.
    /// </summary>
    public static partial class GameBuilder
    {
        static Vector3 faceC;
        static readonly Texture2D[] groundTex = new Texture2D[5];

        static void MapHalfExt(int m, out float hx, out float hz)
        {
            if (m >= WorldMap.Plaza) { hx = 66f; hz = 66f; } else { hx = 185f; hz = 140f; }
        }

        static Vector3 Polar(float deg, float r) { float a = deg * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r); }
        static readonly string[] ItemNames = QuestManager.ItemNames;

        // ------------------------------------------------------------------ 바닥 텍스처 (맵마다 한 장)
        static void MakeMapTextures()
        {
            Color[] seasonCol =
            {
                // 실사풍: 위에 깔리는 잔디의 평균 색(멀리서 보이는 색)에 맞춘 차분한 톤
                new Color(0.34f, 0.46f, 0.18f),   // 봄: 연두 잔디
                new Color(0.21f, 0.36f, 0.12f),   // 여름: 짙은 초록
                new Color(0.46f, 0.40f, 0.21f),   // 가을: 마른 풀
                new Color(0.86f, 0.89f, 0.93f),   // 겨울: 눈
                new Color(0.28f, 0.42f, 0.15f),   // 광장: 잔디
            };
            for (int m = 0; m < 5; m++) groundTex[m] = MakeGroundTexture(m, seasonCol[m]);
            texGround = groundTex[4];
        }

        static Texture2D MakeGroundTexture(int m, Color baseCol)
        {
            MapHalfExt(m, out float hx, out float hz);
            int W = m >= WorldMap.Plaza ? 1024 : 1536;
            int H = m >= WorldMap.Plaza ? 1024 : Mathf.RoundToInt(1536f * hz / hx);
            Color cobble = new Color(0.78f, 0.70f, 0.58f);
            Vector3 o = WorldMap.Origin(m);
            Vector2[] road = m < 4 ? FullRoad(m) : null;
            Vector2 vc = m < 4 ? new Vector2(WorldMap.VillageCenter(m).x, WorldMap.VillageCenter(m).z) : Vector2.zero;
            Vector2 court = m < 4 ? new Vector2(WorldMap.CourtPos(m).x, WorldMap.CourtPos(m).z) : Vector2.zero;
            var fcs = new Vector2[3];
            if (m < 4) for (int t = 0; t < 3; t++) { var f = WorldMap.FieldCenter(m, t); fcs[t] = new Vector2(f.x, f.z); }
            Color dirt = Color.Lerp(baseCol, new Color(0.4f, 0.3f, 0.2f), 0.55f);
            return SavePng("ground_map" + m, W, H, (x, y) =>
            {
                float wx = (x + 0.5f) / W * 2f * hx - hx, wz = (y + 0.5f) / H * 2f * hz - hz;
                Vector2 wp = new Vector2(o.x + wx, o.z + wz);
                Color c = baseCol;
                float n = Noise(wx, wz, 0.08f) * 0.55f + Noise(wx, wz, 0.35f) * 0.3f + Noise(wx, wz, 1.4f) * 0.15f;
                c *= 0.80f + n * 0.32f;
                // 실사풍: 넓게 마른 풀 얼룩, 짙은 풀 얼룩
                float patch = Noise(wx + 300f, wz - 120f, 0.03f);
                if (m != 3) c = Color.Lerp(c, new Color(c.r * 1.25f + 0.06f, c.g * 1.05f + 0.03f, c.b * 0.9f, 1f), Step(0.55f, 0.8f, patch) * 0.6f);
                if (m != 3) c = Color.Lerp(c, c * 0.72f, Step(0.6f, 0.85f, 1f - patch) * 0.5f);
                float fleck = Noise(wx * 2.7f, wz * 2.7f, 1.1f);
                if (m == 0 && fleck > 0.80f) c = Color.Lerp(c, new Color(0.95f, 0.76f, 0.84f), 0.4f);
                if (m == 1 && fleck > 0.88f) c = Color.Lerp(c, new Color(0.85f, 0.8f, 0.35f), 0.35f);
                if (m == 2 && fleck > 0.72f) c = Color.Lerp(c, new Color(0.62f, 0.24f, 0.08f), 0.5f);
                if (m == 3 && fleck > 0.82f) c = Color.Lerp(c, new Color(0.75f, 0.84f, 0.95f), 0.4f);
                if (m == 4 && fleck > 0.88f) c = Color.Lerp(c, new Color(0.85f, 0.82f, 0.6f), 0.3f);
                float stone = 0f;
                if (m >= WorldMap.Plaza)
                {
                    float r = Mathf.Sqrt(wx * wx + wz * wz);
                    float pa = Mathf.Atan2(wz, wx) * Mathf.Rad2Deg;
                    float jitter = (Noise(wx, wz, 0.25f) - 0.5f) * 0.8f;
                    // 계절 문 쪽: 문 둘레 바닥을 그 계절빛으로 물들이고 돌길·문 앞 둥근 포석을 깐다
                    Color[] tint = { new Color(0.40f, 0.46f, 0.22f), new Color(0.24f, 0.40f, 0.14f), new Color(0.48f, 0.40f, 0.20f), new Color(0.86f, 0.89f, 0.93f) };
                    for (int s = 0; s < 4; s++)
                    {
                        Vector3 pp = WorldMap.HubPortalPos(s);
                        float dp = new Vector2(wx - pp.x, wz - pp.z).magnitude + (Noise(wx, wz, 0.1f) - 0.5f) * 6f;
                        float k = 1f - Step(8f, 15f, dp);
                        if (k > 0f)
                        {
                            Color tc = tint[s] * (0.85f + n * 0.3f);
                            if (s == 0 && fleck > 0.62f) tc = Color.Lerp(tc, new Color(1f, 0.72f, 0.85f), 0.8f);
                            if (s == 1 && fleck > 0.78f) tc = Color.Lerp(tc, new Color(1f, 0.92f, 0.4f), 0.6f);
                            if (s == 2 && fleck > 0.55f) tc = Color.Lerp(tc, fleck > 0.75f ? new Color(0.9f, 0.25f, 0.08f) : new Color(1f, 0.62f, 0.15f), 0.75f);
                            if (s == 3 && fleck > 0.7f) tc = Color.Lerp(tc, new Color(0.75f, 0.86f, 1f), 0.5f);
                            c = Color.Lerp(c, tc, k);
                        }
                        float da = Mathf.Abs(Mathf.DeltaAngle(pa, WorldMap.HubPortalAngle[s])) * Mathf.Deg2Rad * r;   // 길 축에서 옆으로 떨어진 거리
                        if (r > 23f && r < WorldMap.HubPortalR) stone = Mathf.Max(stone, 1f - Step(1.7f + jitter, 2.3f + jitter, da));
                        float dpad = new Vector2(wx - pp.x * 0.93f, wz - pp.z * 0.93f).magnitude;
                        stone = Mathf.Max(stone, 1f - Step(4.6f + jitter, 5.3f + jitter, dpad));
                    }
                    // 동서남북 짧은 길: 정자·시장·우물·남쪽 입구
                    foreach (float ca in new[] { 0f, 90f, 180f, 270f })
                    {
                        float da = Mathf.Abs(Mathf.DeltaAngle(pa, ca)) * Mathf.Deg2Rad * r;
                        if (r > 23f && r < 31f) stone = Mathf.Max(stone, 1f - Step(1.2f + jitter, 1.8f + jitter, da));
                    }
                }
                else
                {
                    // 사냥터 흙바닥
                    for (int t = 0; t < 3; t++)
                    {
                        float df = (wp - fcs[t]).magnitude + (Noise(wx, wz, 0.12f) - 0.5f) * 8f;
                        c = Color.Lerp(c, dirt * (0.9f + n * 0.25f), (1f - Step(10f, 19f, df)) * (0.4f + 0.1f * t));
                    }
                    float dvv = (wp - vc).magnitude;
                    if (dvv < 9.6f) stone = 1f - Step(9f, 9.6f, dvv);
                    float d = WorldMap.DistToPolyline(wp, road);
                    float width = 2.7f + Noise(wx, wz, 0.2f) * 0.6f;
                    stone = Mathf.Max(stone, 1f - Step(width - 0.5f, width + 0.6f, d));
                    float dc = (wp - court).magnitude;
                    stone = Mathf.Max(stone, 1f - Step(12f, 13.2f, dc));
                }
                if (stone > 0f)
                {
                    float bx = Mathf.Repeat(wx * 1.6f + Mathf.Floor(wz * 1.6f) * 0.5f, 1f), bz = Mathf.Repeat(wz * 1.6f, 1f);
                    float grout = (bx < 0.07f || bz < 0.09f) ? 0.72f : 1f;
                    Color sc = cobble * (0.82f + Noise(wx, wz, 0.9f) * 0.3f) * grout;
                    if (m == 3) sc = Color.Lerp(sc, new Color(0.92f, 0.95f, 1f), 0.35f);
                    c = Color.Lerp(c, sc, stone);
                }
                if (m < 4)
                {
                    float dc = (wp - court).magnitude;
                    if (Mathf.Abs(dc - 10.5f) < 0.22f || Mathf.Abs(dc - 6f) < 0.16f) c = Color.Lerp(c, new Color(1f, 0.86f, 0.5f), 0.75f);
                    float dvv = (wp - vc).magnitude;
                    if (Mathf.Abs(dvv - 6.2f) < 0.14f || Mathf.Abs(dvv - 8.6f) < 0.1f) c = Color.Lerp(c, new Color(0.8f, 0.7f, 1f), 0.7f);
                }
                return new Color(c.r, c.g, c.b, 1f);
            }, true, TextureWrapMode.Clamp, 2048);
        }

        // ------------------------------------------------------------------ 섬 메시
        static Mesh GroundMeshFor(int m)
        {
            MapHalfExt(m, out float hx, out float hz);
            const int rings = 36, segs = 192;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            var ol = WorldMap.Outline(m, segs, 0.3f);
            v.Add(Vector3.zero); uv.Add(new Vector2(0.5f, 0.5f));
            for (int r = 1; r <= rings; r++)
            {
                float k = r / (float)rings;
                for (int i = 0; i < segs; i++)
                {
                    var p = new Vector3(ol[i].x * k, 0, ol[i].y * k);
                    v.Add(p); uv.Add(new Vector2((p.x + hx) / (2f * hx), (p.z + hz) / (2f * hz)));
                }
            }
            for (int i = 0; i < segs; i++) { tri.Add(0); tri.Add(1 + (i + 1) % segs); tri.Add(1 + i); }
            for (int r = 1; r < rings; r++)
            {
                int a0 = 1 + (r - 1) * segs, b0 = 1 + r * segs;
                for (int i = 0; i < segs; i++)
                {
                    int i1 = (i + 1) % segs;
                    tri.Add(a0 + i); tri.Add(b0 + i1); tri.Add(b0 + i);
                    tri.Add(a0 + i); tri.Add(a0 + i1); tri.Add(b0 + i1);
                }
            }
            var mesh = new Mesh { name = "Ground" + m, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            if (mesh.normals[1].y < 0f)
            {
                for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
                mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
            }
            mesh.RecalculateBounds();
            return SaveMesh(mesh, "ground" + m);
        }

        /// <summary>섬 둘레를 따라 내려가는 띠 모양 메시(림 / 아래쪽 바위 덩어리).</summary>
        static Mesh BodyMesh(int m, float[] ks, float[] ys, string name, float uRepeatMeters, float jitter)
        {
            const int N = 128;
            var ol = WorldMap.Outline(m, N, 0f);
            float perim = 0f; for (int i = 0; i < N; i++) perim += (ol[(i + 1) % N] - ol[i]).magnitude;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i < ks.Length; i++)
                for (int j = 0; j <= N; j++)
                {
                    float jit = i >= 2 ? 1f + jitter * (Mathf.PerlinNoise(j * 0.35f + m * 7f, i * 1.7f) - 0.5f) * 2f : 1f;
                    var p = ol[j % N] * ks[i] * jit;
                    v.Add(new Vector3(p.x, ys[i], p.y));
                    uv.Add(new Vector2(j / (float)N * perim / uRepeatMeters, i * 0.6f));
                }
            for (int i = 0; i < ks.Length - 1; i++)
                for (int j = 0; j < N; j++)
                {
                    int a = i * (N + 1) + j, b = a + N + 1;
                    tri.Add(a); tri.Add(b); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            Vector3 outward = new Vector3(ol[0].x, 0, ol[0].y).normalized;
            if (Vector3.Dot(mesh.normals[0], outward) < 0f)
            {
                for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
                mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
            }
            mesh.RecalculateBounds();
            return SaveMesh(mesh, name);
        }

        static Texture2D texGroundDetail;

        /// <summary>이음매 없이 반복되는 바닥 디테일(0.5 회색 기준 ×2 곱셈: 밝은 잎결과 어두운 틈).</summary>
        static Texture2D MakeGroundDetail()
        {
            const int N = 512, G = 32;
            var rnd = new System.Random(7);
            var grid = new float[G, G];
            for (int i = 0; i < G; i++) for (int j = 0; j < G; j++) grid[i, j] = (float)rnd.NextDouble();
            System.Func<float, float, float> vn = (x, y) =>
            {
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                float a = grid[((x0 % G) + G) % G, ((y0 % G) + G) % G], b = grid[((x0 + 1) % G + G) % G, ((y0 % G) + G) % G];
                float c = grid[((x0 % G) + G) % G, ((y0 + 1) % G + G) % G], d = grid[((x0 + 1) % G + G) % G, ((y0 + 1) % G + G) % G];
                return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
            };
            var blades = new float[N, N];
            for (int k = 0; k < 2600; k++)
            {
                int bx = rnd.Next(N), by = rnd.Next(N); int len = 4 + rnd.Next(7); float lean = (float)rnd.NextDouble() * 1.2f - 0.6f;
                float tone = rnd.NextDouble() < 0.5 ? 1f : -1f;
                for (int t = 0; t < len; t++) { int px = ((bx + Mathf.RoundToInt(lean * t)) % N + N) % N, py = (by + t) % N; blades[px, py] += tone * (1f - t / (float)len); }
            }
            return SavePng("ground_detail", N, N, (x, y) =>
            {
                float u = x / (float)N * G, v = y / (float)N * G;
                float n = vn(u, v) * 0.5f + vn(u * 2f, v * 2f) * 0.3f + vn(u * 4f, v * 4f) * 0.2f;
                float g = 0.5f + (n - 0.5f) * 0.22f + blades[x, y] * 0.05f;
                g = Mathf.Clamp(g, 0.36f, 0.64f);
                return new Color(g, g, g, 1f);
            }, true, TextureWrapMode.Repeat, 512);
        }

        static void BuildIsland(Transform parent, int m, Material groundMat)
        {
            MapHalfExt(m, out float hx, out float hz);
            var o = WorldMap.Origin(m);
            var root = new GameObject("Island_" + (m >= 4 ? "Plaza" : WorldMap.SeasonNames[m]));
            root.transform.SetParent(parent, false);
            root.transform.position = o;
            var gm = Lit("Ground" + m, Color.white, groundTex[m], 0.05f);
            // 가까이서 흐릿하지 않게: 2.5m마다 반복되는 잔디결·흙알갱이 디테일을 곱해 준다
            if (texGroundDetail == null) texGroundDetail = MakeGroundDetail();
            gm.SetTexture("_DetailAlbedoMap", texGroundDetail);
            float tiles = hx * 2f / 2.5f;
            gm.SetTextureScale("_DetailAlbedoMap", new Vector2(tiles, tiles * hz / hx));
            gm.SetFloat("_DetailAlbedoMapScale", 1f);
            gm.EnableKeyword("_DETAIL_MULX2");
            EditorUtility.SetDirty(gm);
            var g = new GameObject("Ground"); g.transform.SetParent(root.transform, false); g.transform.localPosition = new Vector3(0, 0.02f, 0);
            g.AddComponent<MeshFilter>().sharedMesh = GroundMeshFor(m);
            g.AddComponent<MeshRenderer>().sharedMaterial = gm;
            var rimMat = Lit("Rim", Color.white, texRim, 0.1f);
            var rockMat = Lit("Underside", new Color(0.30f, 0.26f, 0.40f), null, 0.05f);
            var rim = new GameObject("Rim"); rim.transform.SetParent(root.transform, false);
            rim.AddComponent<MeshFilter>().sharedMesh = BodyMesh(m, new[] { 1f, 1f }, new[] { 0.02f, -3f }, "rim" + m, 9f, 0f);
            rim.AddComponent<MeshRenderer>().sharedMaterial = rimMat;
            var under = new GameObject("Underside"); under.transform.SetParent(root.transform, false);
            under.AddComponent<MeshFilter>().sharedMesh = BodyMesh(m, new[] { 1f, 0.94f, 0.80f, 0.58f, 0.32f, 0.0f }, new[] { -3f, -8f, -16f, -25f, -34f, -44f }, "under" + m, 14f, 0.1f);
            under.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
            var floor = new GameObject("FloorCollider"); floor.transform.SetParent(root.transform, false);
            var fb = floor.AddComponent<BoxCollider>();
            fb.center = new Vector3(0, -0.52f, 0); fb.size = new Vector3(hx * 2f, 1f, hz * 2f);
            MakeClouds(root.transform, m >= 4 ? 230f : 330f);
        }

        static Material cloudMat;
        static void MakeClouds(Transform parent, float radius)
        {
            var clouds = new GameObject("CloudSea");
            clouds.transform.SetParent(parent, false);
            clouds.transform.localPosition = new Vector3(0, -22f, 0);
            var cps = clouds.AddComponent<ParticleSystem>();
            cps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var cm = cps.main;
            cm.loop = true; cm.prewarm = true; cm.startLifetime = 40f; cm.startSpeed = 0.4f;
            cm.startSize = new ParticleSystem.MinMaxCurve(50f, 100f);
            cm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.7f, 0.95f, 0.22f), new Color(1f, 0.85f, 0.95f, 0.3f));
            cm.maxParticles = 500;
            cm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var ce = cps.emission; ce.rateOverTime = 12f;
            var cs = cps.shape; cs.shapeType = ParticleSystemShapeType.Circle; cs.radius = radius; cs.radiusThickness = 1f;
            cs.rotation = new Vector3(90f, 0, 0);
            var ccol = cps.colorOverLifetime; ccol.enabled = true;
            var cg = new Gradient();
            cg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                       new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            ccol.color = cg;
            var cr = clouds.GetComponent<ParticleSystemRenderer>();
            if (cloudMat == null) cloudMat = CloudMat("CloudSeaMat", texSoft, 1.0f);
            cr.sharedMaterial = cloudMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;
            cps.Play();
        }

        // ------------------------------------------------------------------ 자리 찾기
        static bool FindSpot(int s, float radius, float roadClear, out Vector3 p, System.Func<Vector3, bool> extra = null, int tries = 300)
        {
            var o = WorldMap.Origin(s);
            var vc = WorldMap.VillageCenter(s);
            float vr = WorldMap.VillageR + 3f;
            for (int i = 0; i < tries; i++)
            {
                p = o + new Vector3(Rnd(-178f, 178f), 0, Rnd(-132f, 132f));
                if (!WorldMap.InsideIsland(p, 7f)) continue;
                if (WorldMap.MapIndex(p) != s) continue;
                if ((p - vc).sqrMagnitude < vr * vr) continue;
                if (RoadDist(p) < roadClear) continue;
                if (!Free(p, radius)) continue;
                if (extra != null && !extra(p)) continue;
                return true;
            }
            p = Vector3.zero;
            return false;
        }

        // ------------------------------------------------------------------ 메인 씬
        static void BuildMainScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            occ.Clear(); seed = 11; plantRoots.Clear();
            roadsCache = new Vector2[4][];
            for (int s = 0; s < 4; s++) roadsCache[s] = FullRoad(s);

            // ---- 하늘 / 환경
            var sky = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/Sky.mat");
            var skySh = Shader.Find("FourSeasons/FantasySky");
            if (sky == null) { sky = new Material(skySh); AssetDatabase.CreateAsset(sky, $"{MatDir}/Sky.mat"); }
            sky.shader = skySh;
            sky.SetFloat("_StarAmount", 0.55f);
            sky.SetFloat("_CloudAmount", 0.6f);
            sky.SetFloat("_AuroraAmount", 0.5f);
            sky.SetColor("_SkyTint", new Color(0.62f, 0.45f, 0.78f));
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0016f;
            RenderSettings.fogColor = new Color(0.62f, 0.70f, 0.88f);

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.85f, 0.85f);
            sun.intensity = 1.05f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sunGo.transform.rotation = Quaternion.Euler(42f, -24f, 0f);
            RenderSettings.sun = sun;

            var env = new GameObject("Environment").transform;
            var plaza = new GameObject("Plaza").transform; plaza.SetParent(env, false);
            var zones = new Transform[4];
            for (int s = 0; s < 4; s++) { zones[s] = new GameObject("Map_" + WorldMap.SeasonNames[s]).transform; zones[s].SetParent(env, false); }

            // ---- 섬 5개
            for (int m = 0; m < 5; m++) BuildIsland(env, m, null);
            var plazaMat = Lit("Plaza", Color.white, texPlaza, 0.15f);
            Prim(PrimitiveType.Cylinder, "PlazaStone", plaza, new Vector3(0, 0.01f, 0), new Vector3(WorldMap.PlazaStoneR * 2f, 0.02f, WorldMap.PlazaStoneR * 2f), plazaMat);

            Color[] ph = { new Color(1f, 0.7f, 0.85f), new Color(0.5f, 0.85f, 0.4f), new Color(1f, 0.6f, 0.25f), new Color(0.6f, 0.85f, 1f) };

            // ---- 광장
            faceC = Vector3.zero;
            BuildPlaza(plaza);
            BuildPlazaBackdrop(env);

            // ---- 계절 맵
            var seasonNpcs = new Transform[4];
            for (int s = 0; s < 4; s++) { seed = 11 + s * 101; BuildSeasonMap(zones[s], s, ph[s]); }

            // ---- 중앙 천구의
            var armillary = BuildFountain(env);

            // ---- 하늘 장식: 별 아크
            var arc2 = new GameObject("StarArc");
            var lr = arc2.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            int n = 80;
            lr.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float x = Mathf.Lerp(-260f, 260f, u);
                float y = 10f + (1f - Mathf.Pow(2f * u - 1f, 2f)) * 150f;
                lr.SetPosition(i, new Vector3(x, y, 210f));
            }
            lr.widthMultiplier = 1.1f;
            lr.sharedMaterial = Unlit("gold_line", new Color(1f, 0.82f, 0.4f));
            lr.startColor = lr.endColor = new Color(1f, 0.85f, 0.5f, 0.9f);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            var star = GameObject.CreatePrimitive(PrimitiveType.Quad);
            star.name = "GuideStar";
            Object.DestroyImmediate(star.GetComponent<Collider>());
            star.transform.SetParent(arc2.transform, false);
            star.transform.position = new Vector3(0, 165f, 210f);
            star.transform.localScale = Vector3.one * 60f;
            var starMat = Particle("StarFlare", texStar, true);
            starMat.SetColor("_TintColor", new Color(1f, 0.9f, 0.6f, 0.5f));
            star.GetComponent<Renderer>().sharedMaterial = starMat;
            star.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // ---- 계절 파티클 (포커스를 따라다님)
            var fxRoot = new GameObject("SeasonFx").transform;
            fxRoot.position = new Vector3(0, 14f, 0);
            var petal = MakeFx("Petals", fxRoot, Particle("PetalAlpha", texPetal, false), new Color(1f, 0.72f, 0.86f, 1f), new Color(1f, 0.88f, 0.92f, 1f), 0.22f, 0.4f, 9f, 0.04f, new Vector3(70, 2, 50), 2.2f, 0f, 3f);
            var firefly = MakeFx("Fireflies", fxRoot, Particle("FireflyAdd", texSoft, true), new Color(1f, 0.95f, 0.5f, 1f), new Color(0.7f, 1f, 0.5f, 1f), 0.25f, 0.5f, 7f, 0f, new Vector3(70, 5, 50), 1.6f, -12f);
            var leaves = MakeFx("Leaves", fxRoot, Particle("LeafAlpha", texLeaf, false), new Color(0.95f, 0.35f, 0.1f, 1f), new Color(0.85f, 0.15f, 0.1f, 1f), 0.4f, 0.65f, 8f, 0.05f, new Vector3(70, 2, 50), 3.2f, 0f, 4f);
            var snow = MakeFx("Snow", fxRoot, Particle("SnowAlpha", texSoft, false), new Color(1f, 1f, 1f, 1f), new Color(0.85f, 0.93f, 1f, 1f), 0.16f, 0.32f, 9f, 0.035f, new Vector3(70, 2, 50), 1.2f, 0f);
            var dust = MakeFx("MagicDust", fxRoot, Particle("DustAdd", texSoft, true), new Color(1f, 0.85f, 0.5f, 1f), new Color(1f, 0.95f, 0.8f, 1f), 0.12f, 0.28f, 7f, 0f, new Vector3(50, 6, 36), 0.8f, -10f);
            var dem = dust.emission; dem.rateOverTime = 22f;

            // ---- 포스트 프로세싱
            var vgo = new GameObject("PostFX");
            var vol = vgo.AddComponent<Volume>();
            vol.isGlobal = true;
            string vpPath = "Assets/Settings/PostFX.asset";
            AssetDatabase.DeleteAsset(vpPath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, vpPath);
            var bloom = profile.Add<Bloom>(true);
            // 실사풍: 번짐·채도를 줄이고 대비를 살짝 올린다
            bloom.intensity.Override(0.4f); bloom.threshold.Override(1.05f); bloom.scatter.Override(0.65f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f); vig.smoothness.Override(0.45f);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(-4f); ca.contrast.Override(14f); ca.postExposure.Override(0.2f); ca.colorFilter.Override(Color.white);
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);
            AssetDatabase.AddObjectToAsset(bloom, profile);
            AssetDatabase.AddObjectToAsset(vig, profile);
            AssetDatabase.AddObjectToAsset(ca, profile);
            AssetDatabase.AddObjectToAsset(tm, profile);
            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;

            // ---- 플레이어 + 카메라
            var player = new GameObject("Player");
            player.transform.position = WorldMap.PlazaSpawn;
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.35f; cc.skinWidth = 0.04f;
            AddContactShadow(player.transform, 0.75f, 0.45f);
            var pc = player.AddComponent<ThirdPersonController>();
            var modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(player.transform, false);
            // 주인공은 계절별 여자 4명: 봄(female 폴더, 세아) · 여름 · 가을 · 겨울
            string[] heroFolders = { "female" };
            string[] heroNames = { "Char_Spring" };
            var heroes = new CharacterAnimator[heroFolders.Length];
            for (int hi = 0; hi < heroFolders.Length; hi++) heroes[hi] = BuildCharacter(modelRoot, heroFolders[hi], heroNames[hi], 1.66f, null, true);
            pc.model = modelRoot;
            pc.charAnim = heroes[0];

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var acd = camGo.AddComponent<UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.transform.position = new Vector3(0, 60, -190);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0, 10, 0) - camGo.transform.position);
            var tpc = camGo.AddComponent<ThirdPersonCamera>();
            tpc.target = player.transform;
            pc.cam = tpc;

            // ---- 계절 관리자 (0~3 계절, 4 광장)
            var focusProxy = new GameObject("IntroFocus").transform;
            var sm = new GameObject("SeasonManager").AddComponent<SeasonManager>();
            sm.focus = focusProxy;
            sm.sun = sun;
            sm.skyMaterial = sky;
            sm.volume = vol;
            sm.fxRoot = fxRoot;
            sm.seasonFx = new[] { petal, firefly, leaves, snow };
            sm.fxBaseRate = new[] { 80f, 40f, 50f, 100f };
            sm.fxHeight = 14f;
            sm.looks = new[]
            {
                new SeasonLook { title="벚꽃 마을",   subtitle="벚꽃 정원",     sky=new Color(0.36f,0.50f,0.95f), ambientSky=new Color(0.62f,0.70f,0.95f), ambientEquator=new Color(0.90f,0.80f,0.88f), ambientGround=new Color(0.36f,0.38f,0.28f), fog=new Color(0.72f,0.58f,0.84f), sun=new Color(1f,0.93f,0.92f), sunIntensity=1.25f, filter=new Color(1f,0.97f,1f) },
                new SeasonLook { title="반딧불 마을", subtitle="반딧불 정원",   sky=new Color(0.14f,0.46f,0.95f), ambientSky=new Color(0.50f,0.68f,0.95f), ambientEquator=new Color(0.70f,0.88f,0.75f), ambientGround=new Color(0.28f,0.36f,0.22f), fog=new Color(0.50f,0.72f,0.92f), sun=new Color(1f,0.98f,0.86f), sunIntensity=1.45f, filter=new Color(0.97f,1f,0.97f) },
                new SeasonLook { title="단풍 마을",   subtitle="단풍 노을 정원", sky=new Color(0.88f,0.44f,0.46f), ambientSky=new Color(0.78f,0.62f,0.70f), ambientEquator=new Color(0.95f,0.72f,0.55f), ambientGround=new Color(0.40f,0.33f,0.24f), fog=new Color(0.88f,0.54f,0.50f), sun=new Color(1f,0.82f,0.60f), sunIntensity=1.35f, filter=new Color(1f,0.95f,0.88f) },
                new SeasonLook { title="설화 마을",   subtitle="눈꽃 수정 정원", sky=new Color(0.38f,0.56f,0.98f), ambientSky=new Color(0.62f,0.74f,0.98f), ambientEquator=new Color(0.72f,0.84f,1.00f), ambientGround=new Color(0.52f,0.57f,0.66f), fog=new Color(0.58f,0.72f,0.94f), sun=new Color(0.90f,0.95f,1.06f), sunIntensity=1.2f, filter=new Color(0.92f,0.97f,1.08f) },
                new SeasonLook { title="별빛 광장",   subtitle="계절의 문",     sky=new Color(0.32f,0.46f,0.92f), ambientSky=new Color(0.62f,0.68f,0.92f), ambientEquator=new Color(0.92f,0.84f,0.76f), ambientGround=new Color(0.36f,0.38f,0.28f), fog=new Color(0.74f,0.58f,0.82f), sun=new Color(1f,0.92f,0.82f), sunIntensity=1.3f, filter=new Color(1f,0.98f,0.95f) },
            };

            // ---- 계절 조각 4개 (수호자를 물리치면 그 자리에 나타남)
            Color[] sc = { new Color(1f, 0.45f, 0.72f), new Color(0.45f, 1f, 0.4f), new Color(1f, 0.55f, 0.12f), new Color(0.45f, 0.85f, 1f) };
            var shardArr = new SeasonShard[4];
            for (int i = 0; i < 4; i++)
            {
                var m = Lit("Shard_" + i, sc[i], null, 0.8f, sc[i] * 2.2f);
                var cpos = WorldMap.CourtPos(i); cpos.y = 1.3f;
                var s = Prim(PrimitiveType.Sphere, "SeasonShard_" + i, env, cpos, new Vector3(0.7f, 1.0f, 0.7f), m);
                var l = new GameObject("Glow"); l.transform.SetParent(s.transform, false);
                var lt = l.AddComponent<Light>(); lt.type = LightType.Point; lt.color = sc[i]; lt.range = 8f; lt.intensity = 2.5f;
                var sh = s.AddComponent<SeasonShard>(); sh.seasonIndex = i;
                shardArr[i] = sh;
            }

            // ---- 전투: 플레이어 컴포넌트, 몬스터 12종 + 수호자 4종
            player.AddComponent<PlayerStats>();
            player.AddComponent<PlayerProgress>();
            var combat = player.AddComponent<PlayerCombat>();
            combat.model = modelRoot;

            var tplRoot = new GameObject("EnemyTemplates").transform;
            string[] bossNames = { "벚꽃 노목", "거대 수박", "호박 대왕", "눈꽃 눈사람" };
            string[] seasonKey = { "spring", "summer", "autumn", "winter" };
            string[] bossModel = { "boss_spring", "boss_summer", "boss_autumn", "boss_winter" };
            Color[] bodyCol = { new Color(1f, 0.62f, 0.82f), new Color(0.2f, 0.65f, 0.28f), new Color(1f, 0.55f, 0.1f), new Color(0.92f, 0.96f, 1f) };
            float[] tierH = { 0.78f, 0.92f, 1.08f };
            var minionT = new GameObject[12]; var bossT = new GameObject[4];
            for (int i = 0; i < 4; i++)
            {
                for (int t = 0; t < 3; t++)
                {
                    int L = i * 3 + t;
                    float h = tierH[t];
                    var root = new GameObject("Minion_" + seasonKey[i] + (t + 1));
                    root.transform.SetParent(tplRoot, false);
                    var bodyT = new GameObject("Body").transform; bodyT.SetParent(root.transform, false);
                    string model = t == 0 ? "mon_" + seasonKey[i] : "mon_" + seasonKey[i] + (t + 1);
                    var vis = Place(bodyT, model, "Visual", Vector3.zero, h, 0f, Col.None, bodyCol[i]);
                    vis.transform.SetParent(bodyT, true);
                    var en = root.AddComponent<Enemy>();
                    en.season = i; en.tier = t; en.level = L; en.boss = false; en.body = bodyT;
                    en.displayName = QuestManager.MonsterName(i, t);
                    en.HeadHeight = h;
                    en.maxHp = PlayerProgress.MinionHp(L);
                    en.damage = PlayerProgress.MinionDmg(L);
                    en.speed = 3.0f + 0.15f * t + 0.05f * i;
                    en.attackRange = 1.25f + 0.1f * t;
                    en.radius = 0.4f + 0.05f * t;
                    en.windup = Mathf.Max(0.35f, 0.6f - 0.03f * L);
                    en.attackCooldown = Mathf.Max(0.9f, 1.5f - 0.04f * L);
                    en.aggroRange = 8f + t;
                    en.leash = 14f + t * 2f;
                    minionT[L] = root;
                }
                {
                    float h = i == 0 ? 4.0f : 3.4f;
                    var root = new GameObject("Boss_" + seasonKey[i]);
                    root.transform.SetParent(tplRoot, false);
                    var bodyT = new GameObject("Body").transform; bodyT.SetParent(root.transform, false);
                    var vis = Place(bodyT, bossModel[i], "Visual", Vector3.zero, h, 0f, Col.None, bodyCol[i]);
                    vis.transform.SetParent(bodyT, true);
                    var en = root.AddComponent<Enemy>();
                    en.season = i; en.tier = 3; en.level = i * 3 + 3; en.boss = true; en.body = bodyT;
                    en.displayName = bossNames[i];
                    en.HeadHeight = h;
                    en.maxHp = PlayerProgress.BossHp(i);
                    en.damage = PlayerProgress.BossDmg(i);
                    en.speed = 2.8f + 0.1f * i;
                    en.attackRange = 2.8f;
                    en.radius = 1.4f;
                    en.windup = Mathf.Max(0.55f, 0.8f - 0.06f * i);
                    en.attackCooldown = Mathf.Max(1.2f, 1.8f - 0.12f * i);
                    en.aggroRange = 14f;
                    en.leash = 22f;
                    bossT[i] = root;
                }
            }
            var zd = new GameObject("ZoneDirector").AddComponent<ZoneDirector>();
            zd.minionTemplates = minionT; zd.bossTemplates = bossT; zd.shards = shardArr;
            foreach (var t in minionT) t.SetActive(false);
            foreach (var t in bossT) t.SetActive(false);
            foreach (var s2 in shardArr) s2.gameObject.SetActive(false);

            // ---- 퀘스트, UI, 게임 흐름
            var qm = new GameObject("QuestManager").AddComponent<QuestManager>();
            qm.beaconMat = Particle("BeaconAdd", texSoft, true);
            new GameObject("SurfaceFix").AddComponent<SurfaceFix>();
            new GameObject("GameUI").AddComponent<GameUI>();

            var gf = new GameObject("GameFlow").AddComponent<GameFlow>();
            gf.cam = cam; gf.tpc = tpc; gf.player = pc; gf.seasons = sm; gf.focusProxy = focusProxy; gf.armillary = armillary;
            gf.playIntro = true;
            gf.characters = heroes;
            for (int hi = 1; hi < heroes.Length; hi++) if (heroes[hi] != null) heroes[hi].transform.parent.gameObject.SetActive(false);
            new GameObject("SmokeTest").AddComponent<SmokeTest>();

            GroundCheck();
            BuildGrass(player.transform);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        /// <summary>Place로 놓은 모델의 바닥이 배치 높이(지면)와 어긋나면 로그를 남기고 바로 붙인다. 공중에 뜬 모델·땅에 묻힌 모델 방지.</summary>
        static void GroundCheck()
        {
            int fixedCount = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != "Model" || t.parent == null || t.GetComponentInChildren<SkinnedMeshRenderer>() != null) continue;
                var root = t.parent;
                if (root.GetComponent<Portal>() != null) continue;
                var srcPrefab = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (srcPrefab != null && SinkFrac.ContainsKey(srcPrefab.name)) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                var b = rs[0].bounds; for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                float err = b.min.y - root.position.y;
                if (Mathf.Abs(err) > 0.05f)
                {
                    Debug.Log($"[FourSeasons] ground fix {root.name}: {err:F2}m");
                    t.position -= new Vector3(0, err, 0);
                    fixedCount++;
                }
            }
            Debug.Log($"[FourSeasons] ground check done fixed={fixedCount}");
        }

        // ------------------------------------------------------------------ 계절 문(포탈)
        static readonly string[] SeasonKey = { "spring", "summer", "autumn", "winter" };
        static Texture2D texPortalArch, texPortalSpiral;

        /// <summary>문 안을 채우는 아치 모양 빛 면(일렁이는 결)과, 빙글 도는 나선 소용돌이 텍스처.</summary>
        static void MakePortalTextures()
        {
            texPortalArch = SavePng("fx_portal_arch", 256, 384, (x, y) =>
            {
                float u = (x + 0.5f) / 128f - 1f, v = (y + 0.5f) / 192f - 1f;   // -1..1
                // 아래는 네모, 위는 반원(문 안쪽 모양)
                float inside = v < 0.33f ? 1f - Mathf.Abs(u) : 1f - Mathf.Sqrt(u * u + Mathf.Pow((v - 0.33f) / 0.67f, 2f));
                inside = Mathf.Min(inside, (v + 1f) * 1.5f);
                float edge = Mathf.Clamp01(inside / 0.28f);
                float r = Mathf.Sqrt(u * u + (v - 0.1f) * (v - 0.1f) * 0.6f), th = Mathf.Atan2(v - 0.1f, u);
                float swirl = 0.5f + 0.5f * Mathf.Sin(th * 4f + r * 11f);
                float core = Mathf.Clamp01(1f - r * 1.3f);
                float a = edge * (0.35f + 0.35f * swirl + 0.5f * core * core);
                float rim = Mathf.Clamp01(1f - Mathf.Abs(inside - 0.06f) / 0.06f) * 0.6f;   // 가장자리 밝은 테
                return new Color(1f, 1f, 1f, Mathf.Clamp01(a + rim));
            });
            texPortalSpiral = SavePng("fx_portal_spiral", 256, 256, (x, y) =>
            {
                float u = (x - 127.5f) / 127.5f, v = (y - 127.5f) / 127.5f;
                float r = Mathf.Sqrt(u * u + v * v), th = Mathf.Atan2(v, u);
                float arms = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(th * 3f + r * 13f), 3f);
                float fade = Mathf.Clamp01((1f - r) / 0.35f) * Mathf.Clamp01(r / 0.12f);
                float core = Mathf.Pow(Mathf.Clamp01(1f - r * 2.4f), 2f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(arms * fade * 0.9f + core));
            });
        }
        static readonly Color[] PortalCol =
        {
            new Color(1f, 0.55f, 0.85f), new Color(0.45f, 1f, 0.5f), new Color(1f, 0.7f, 0.22f), new Color(0.55f, 0.82f, 1f),
        };

        /// <summary>
        /// 계절 문: 계절 아치(portal_계절 모델, 없으면 season_gate) + 문 안쪽 빛 소용돌이 + 계절 파티클
        /// (봄 꽃잎, 여름 잎과 반딧불, 가을 낙엽, 겨울 눈송이). 기둥·수정구 장식은 두지 않는다.
        /// hub=true면 광장 둘레의 문, false면 계절 마을의 귀환 포탈. 문은 facing 쪽(플레이어가 오는 쪽)을 바라본다.
        /// </summary>
        static Portal BuildPortal(Transform parent, Vector3 c, bool hub, int s, Vector3 facing, string name)
        {
            Color col = PortalCol[s];
            float h = hub ? 7.8f : 6.6f;
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = c;
            Vector3 fd = facing - c; fd.y = 0; if (fd.sqrMagnitude < 0.01f) fd = Vector3.forward;
            float yaw = Mathf.Atan2(fd.x, fd.z) * Mathf.Rad2Deg;

            string model = "portal_" + SeasonKey[s];
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.glb") == null) model = "season_gate";
            var arch = Place(root.transform, model, "Arch", c, h, 0f, Col.None, col);   // Place가 아치 다리에만 충돌을 단다
            var ab = GetBounds(arch);
            float w = Mathf.Max(ab.size.x, 2.5f);
            float openW = w * 0.37f, openH = h * 0.62f, openY = h * 0.49f;
            float disc = Mathf.Min(openW, openH);
            if (texPortalArch == null) MakePortalTextures();

            // 문 안쪽: 아치 모양으로 꽉 찬 빛 면 + 도는 나선 소용돌이 두 겹
            var vortexRoot = new GameObject("Vortex").transform; vortexRoot.SetParent(root.transform, false);
            vortexRoot.localPosition = new Vector3(0, openY, 0);
            var glowMat = Particle("PortalGlow_" + SeasonKey[s], texPortalArch, true);
            glowMat.SetColor("_TintColor", new Color(col.r * 0.62f, col.g * 0.62f, col.b * 0.62f, 0.75f));
            var spiralMat = Particle("PortalSpiral_" + SeasonKey[s], texPortalSpiral, true);
            spiralMat.SetColor("_TintColor", new Color(Mathf.Lerp(col.r, 1f, 0.45f) * 0.55f, Mathf.Lerp(col.g, 1f, 0.45f) * 0.55f, Mathf.Lerp(col.b, 1f, 0.45f) * 0.55f, 0.7f));
            var v1 = Prim(PrimitiveType.Quad, "VortexGlow", vortexRoot, vortexRoot.position, new Vector3(openW, openH, 1f), glowMat);
            var vr1 = v1.GetComponent<Renderer>(); vr1.shadowCastingMode = ShadowCastingMode.Off;
            var spinT = new GameObject("Spin").transform; spinT.SetParent(vortexRoot, false);
            spinT.localPosition = new Vector3(0, openH * 0.06f, 0);
            for (int k = 0; k < 2; k++)
            {
                var q = Prim(PrimitiveType.Quad, "VortexSpiral", spinT, spinT.position + root.transform.forward * (0.02f + k * 0.02f), Vector3.one * disc * (k == 0 ? 1.0f : 0.68f), spiralMat);
                q.transform.localRotation = Quaternion.Euler(0, 0, k * 57f);
                q.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            GameObject veil = null;
            if (hub)
            {
                var veilMat = Particle("PortalVeil", texPortalArch, false);
                veilMat.SetColor("_TintColor", new Color(0.3f, 0.3f, 0.4f, 0.3f));
                veil = Prim(PrimitiveType.Quad, "LockedVeil", vortexRoot, vortexRoot.position, new Vector3(openW * 1.1f, openH, 1f), veilMat);
                veil.SetActive(false);   // 잠김 여부는 런타임에 Portal이 켠다
            }

            // 계절 파티클: 문 면(로컬 XY)에서 소용돌이치며 맴돈다
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            var psGo = new GameObject("SeasonSwirl"); psGo.transform.SetParent(vortexRoot, false);
            var ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f); main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            Color[] c0 = { new Color(1f, 0.7f, 0.86f), new Color(0.4f, 0.85f, 0.3f), new Color(1f, 0.5f, 0.12f), new Color(0.92f, 0.97f, 1f) };
            Color[] c1 = { new Color(1f, 0.92f, 0.96f), new Color(0.7f, 1f, 0.4f), new Color(1f, 0.85f, 0.3f), new Color(0.6f, 0.85f, 1f) };
            main.startColor = new ParticleSystem.MinMaxGradient(c0[s], c1[s]);
            main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = 22f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = disc * 0.62f; sh.radiusThickness = 0.4f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f); vel.y = new ParticleSystem.MinMaxCurve(s == 3 ? -0.2f : 0f, s == 3 ? -0.05f : 0.1f); vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); vel.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f); vel.orbitalZ = new ParticleSystem.MinMaxCurve(1.2f, 1.6f);
            vel.radial = new ParticleSystem.MinMaxCurve(-0.15f, -0.05f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var cl = ps.colorOverLifetime; cl.enabled = true; cl.color = new ParticleSystem.MinMaxGradient(g);
            Texture2D[] ptex = { texPetal, texLeaf, texLeaf, texStar };
            var pr = psGo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = Particle("PortalBit_" + SeasonKey[s], ptex[s], s == 3);
            pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
            ps.Play();
            if (s == 1)
            {
                var ff = new GameObject("Fireflies"); ff.transform.SetParent(vortexRoot, false);
                var fps = ff.AddComponent<ParticleSystem>();
                fps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var fm = fps.main; fm.loop = true; fm.prewarm = true; fm.simulationSpace = ParticleSystemSimulationSpace.Local;
                fm.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f); fm.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
                fm.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f); fm.startColor = new Color(0.95f, 1f, 0.45f, 1f); fm.maxParticles = 60;
                var fe = fps.emission; fe.rateOverTime = 9f;
                var fs = fps.shape; fs.shapeType = ParticleSystemShapeType.Sphere; fs.radius = openH * 0.6f;
                var fn = fps.noise; fn.enabled = true; fn.strength = 0.4f; fn.frequency = 0.6f;
                var fc = fps.colorOverLifetime; fc.enabled = true; fc.color = new ParticleSystem.MinMaxGradient(g);
                var fr = ff.GetComponent<ParticleSystemRenderer>(); fr.sharedMaterial = Particle("Firefly", texSoft, true); fr.shadowCastingMode = ShadowCastingMode.Off;
                fps.Play();
            }


            var light = new GameObject("PortalLight"); light.transform.SetParent(root.transform, false); light.transform.localPosition = new Vector3(0, openY, 1.4f);
            var pl = light.AddComponent<Light>(); pl.type = LightType.Point; pl.color = col; pl.range = hub ? 15f : 12f; pl.intensity = 3.2f; pl.shadows = LightShadows.None;

            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var po = root.AddComponent<Portal>();
            po.hub = hub; po.season = s; po.radius = hub ? 6.4f : 5.6f; po.color = col; po.spin = spinT; po.glow = pl;
            po.swirl = ps; po.vortex = vr1; po.lockedVeil = veil;
            return po;
        }

        /// <summary>계절 문 둘레를 그 계절의 나무·소품으로 감싼다(문 앞 길은 비워 둔다).</summary>
        static void BuildPortalGrove(Transform v, int s)
        {
            float a0 = WorldMap.HubPortalAngle[s];
            Vector3 pp = WorldMap.HubPortalPos(s);
            string[] tree = { "tree_cherry", "tree_summer", "tree_maple", "tree_fir" };
            // 문 양옆과 뒤쪽 반원에 나무
            float[] offs = { -16f, -11f, 11f, 16f, -20f, 20f, -7f, 7f, 0f };
            float[] rads = { 37f, 41.5f, 41.5f, 37f, 43f, 43f, 44.5f, 44.5f, 46f };
            for (int i = 0; i < offs.Length; i++)
            {
                var p = Polar(a0 + offs[i] + Rnd(-1.5f, 1.5f), rads[i] + Rnd(-1f, 1f));
                if (!Free(p, 2.2f)) continue;
                string m = tree[s];
                if (s == 2 && i % 3 == 1) m = "persimmon_tree";
                Place(v, m, "GroveTree", p, 6.5f + Rnd(0f, 2.2f), Rnd(0, 360), Col.Trunk, TreeCol[s]);
                Reserve(p, 2.4f);
            }
            // 계절 소품: 문 앞 양옆 화단
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var p = Polar(a0 + sd * 7.5f, 31.5f);
                switch (s)
                {
                    case 0: Place(v, "bush_azalea", "GroveBed", p, 1.4f, Rnd(0, 360), Col.None, new Color(1f, 0.6f, 0.8f)); break;
                    case 1: Place(v, "sunflowers", "GroveBed", p, 1.9f, Rnd(0, 360), Col.None, new Color(1f, 0.85f, 0.2f)); break;
                    case 2: Place(v, "pumpkin", "GrovePumpkin", p, 1.0f, Rnd(0, 360), Col.Box, new Color(1f, 0.55f, 0.1f)); break;
                    default: Place(v, "ice_crystal", "GroveCrystal", p, 2.6f, Rnd(0, 360), Col.Box, new Color(0.6f, 0.85f, 1f)); break;
                }
                Reserve(p, 1.2f);
                var q = Polar(a0 + sd * 12f, 34.5f);
                if (Free(q, 1.2f))
                {
                    if (s == 0) Place(v, "flower_patch", "GroveFlowers", q, 0.8f, Rnd(0, 360), Col.None, new Color(1f, 0.7f, 0.85f), true);
                    else if (s == 1) Place(v, "bush_azalea", "GroveBush", q, 1.2f, Rnd(0, 360), Col.None, new Color(0.4f, 0.8f, 0.3f));
                    else if (s == 2) Place(v, "mushrooms", "GroveMush", q, 0.8f, Rnd(0, 360), Col.None, new Color(0.9f, 0.3f, 0.2f));
                    else Place(v, "snowman", "GroveSnowman", q, 2.4f, FaceCenterYaw(q), Col.Box, Color.white);
                    Reserve(q, 1.2f);
                }
            }
            if (s == 3)
                for (int i = 0; i < 3; i++)
                {
                    var p = Polar(a0 + Rnd(-22f, 22f), Rnd(40f, 47f));
                    if (!Free(p, 1.4f)) continue;
                    Place(v, "ice_crystal", "GroveCrystal", p, Rnd(2.2f, 3.6f), Rnd(0, 360), Col.Box, new Color(0.6f, 0.85f, 1f));
                    Reserve(p, 1.4f);
                }
            if (s == 2)
                for (int i = 0; i < 2; i++)
                {
                    var p = Polar(a0 + (i == 0 ? -19f : 19f), 34f);
                    if (Free(p, 1.2f)) { Place(v, "haystack", "GroveHay", p, 1.8f, Rnd(0, 360), Col.Box, new Color(0.9f, 0.8f, 0.4f)); Reserve(p, 1.4f); }
                }
            if (s == 0 || s == 1)
                for (int i = 0; i < 2; i++)
                {
                    var p = Polar(a0 + (i == 0 ? -19f : 19f), 33.5f);
                    if (Free(p, 1.2f)) { Place(v, "rocks", "GroveRock", p, Rnd(1.0f, 1.6f), Rnd(0, 360), Col.Box, new Color(0.55f, 0.55f, 0.6f)); Reserve(p, 1.4f); }
                }
        }

        // ------------------------------------------------------------------ 광장
        /// <summary>
        /// 별빛 광장: 반지름 26m 원형 돌광장(동심원 포석) 가운데 분수와 천구의,
        /// 둘레 36m에 계절 문 4개(봄 북서·여름 북동·가을 남동·겨울 남서)와 문까지 이어지는 돌길,
        /// 길 사이사이 상점·우물·정자·화단·벤치·가로등, 맨 바깥은 집과 숲.
        /// </summary>
        static void BuildPlaza(Transform v)
        {
            Reserve(Vector3.zero, 26f);

            // 계절 문 4개: 광장 중심을 바라본다
            for (int s = 0; s < 4; s++)
            {
                var pp = WorldMap.HubPortalPos(s);
                BuildPortal(v, pp + Vector3.up * 0.05f, true, s, Vector3.zero, "HubPortal_" + s);
                Reserve(pp, 5.5f);
                // 문으로 가는 길 자리(돌길 r24~33)는 비워 둔다
                for (float r = 27f; r < 33f; r += 2f) Reserve(Polar(WorldMap.HubPortalAngle[s], r), 2.2f);
            }

            // 바깥 둘레 집들(문 사이)
            var houses = new (float ang, string model, float h)[]
            {
                (8f, "house_cottage", 8f), (26f, "house_cottage", 8.5f), (68f, "house_tower", 13f), (90f, "house_cottage", 8.5f), (112f, "house_tower", 12f),
                (156f, "house_cottage", 8.5f), (176f, "house_cottage", 8f), (200f, "house_tower", 12f), (246f, "house_cottage", 8.5f), (270f, "house_cottage", 8f),
                (294f, "house_tower", 12.5f), (336f, "house_cottage", 8f),
            };
            foreach (var hh in houses)
            {
                var p = Polar(hh.ang, 46f);
                Place(v, hh.model, "House", p, hh.h, FaceCenterYaw(p), Col.Box, new Color(0.9f, 0.8f, 0.7f));
                Reserve(p, 6.5f);
            }

            // 북쪽: 시장 거리
            foreach (float a in new[] { 74f, 90f, 106f })
            {
                var p = Polar(a, 31.5f);
                Place(v, "market_stall", "MarketStall", p, 4.2f, FaceCenterYaw(p), Col.Box, new Color(0.9f, 0.5f, 0.4f));
                Reserve(p, 2.6f);
            }
            foreach (var cr in new[] { (82f, 33.5f), (98f, 33.5f) }) { var p = Polar(cr.Item1, cr.Item2); Place(v, "crates", "Crates", p, 1.3f, cr.Item1 * 3f, Col.Box, new Color(0.6f, 0.45f, 0.3f)); Reserve(p, 1f); }
            { var p = Polar(64f, 31f); Place(v, "barrels", "MarketBarrels", p, 1.6f, 40f, Col.Box, new Color(0.6f, 0.45f, 0.3f)); Reserve(p, 1.1f); }
            { var p = Polar(116f, 31f); Place(v, "barrels", "MarketBarrels2", p, 1.6f, 160f, Col.Box, new Color(0.6f, 0.45f, 0.3f)); Reserve(p, 1.1f); }
            { var p = Polar(160f, 30.5f); Place(v, "market_cart", "WatermelonCart", p, 3.6f, FaceCenterYaw(p, 90f), Col.Box, new Color(0.3f, 0.7f, 0.3f)); Reserve(p, 2.4f); }
            // 동쪽 정자, 서쪽 우물, 남쪽 상점가
            { var p = Polar(0f, 31f); Place(v, "gazebo", "Gazebo", p, 7f, FaceCenterYaw(p), Col.Box, new Color(0.8f, 0.85f, 1f)); Reserve(p, 4.2f); }
            { var p = Polar(180f, 30f); Place(v, "well", "Well", p, 3.4f, 0f, Col.Box, new Color(0.6f, 0.6f, 0.65f)); Reserve(p, 2.2f); }
            { var p = Polar(200f, 31f); Place(v, "onggi_jars", "Jars", p, 1.4f, 30f, Col.Box, new Color(0.45f, 0.3f, 0.2f)); Reserve(p, 1.4f); }
            { var p = Polar(338f, 31f); Place(v, "haystack", "Hay", p, 2f, 10f, Col.Box, new Color(0.9f, 0.8f, 0.4f)); Reserve(p, 1.6f); }
            Place(v, "signpost", "StartSign", new Vector3(-4.6f, 0, -12.5f), 2.8f, 200f, Col.None, new Color(0.6f, 0.45f, 0.3f));

            // 광장 안쪽: 분수 둘레 화단(낮은 울타리) · 벤치 · 석등
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f;
                if (a == 247.5f || a == 292.5f) continue;   // 남쪽 입구(시작 지점·상점) 쪽은 비운다
                var p = Polar(a, 21.5f);
                Place(v, "bush_azalea", "FlowerBed", p, 1.3f, a, Col.None, new Color(1f, 0.6f, 0.8f));
                Place(v, "flower_patch", "FlowerBedRing", p, 3.2f, a + 40f, Col.None, new Color(1f, 0.75f, 0.85f), true);
                // 화단 바깥쪽에 낮은 흰 울타리(안쪽은 열어 둔다)
                Vector3 outward = p.normalized;
                var fp = p + outward * 2.1f;
                Place(v, "fence", "BedFence", fp, 0.9f, -a - 90f, Col.Box, new Color(0.95f, 0.95f, 0.9f));
            }
            foreach (float a in new[] { 18f, 72f, 108f, 162f, 198f, 342f })
            {
                var p = Polar(a, 15.5f);
                Place(v, "bench", "Bench", p, 1.5f, FaceCenterYaw(p), Col.Box, new Color(0.5f, 0.35f, 0.2f));
            }
            foreach (float a in new[] { 0f, 180f })
            {
                var p = Polar(a, 22f);
                Place(v, "goddess_statue", "GoddessStatue", p, 5.2f, FaceCenterYaw(p), Col.Box, new Color(0.95f, 0.95f, 0.95f));
            }
            // 돌길 입구마다 석등 한 쌍, 길가에는 별 깃발 가로등
            for (int s = 0; s < 4; s++)
            {
                float a0 = WorldMap.HubPortalAngle[s];
                foreach (int sd in new[] { -1, 1 })
                {
                    var p = Polar(a0 + sd * 7f, 24.5f);
                    Place(v, "stone_lantern", "PathLantern", p, 1.9f, FaceCenterYaw(p), Col.Box, new Color(0.7f, 0.7f, 0.7f));
                    AddLamp(v, Polar(a0 + sd * 6.2f, 29.5f), 5.2f);
                }
                var bp = Polar(a0 + 10f, 27f);
                Place(v, "banner_pole", "StarBanner", bp, 5.6f, FaceCenterYaw(bp, 90f), Col.Trunk, new Color(0.45f, 0.3f, 0.8f));
            }
            // 동서남북 둘레 가로등
            foreach (float a in new[] { 12f, 168f, 192f, 348f, 82f, 98f }) AddLamp(v, Polar(a, 25.2f), 5.2f);
            // 청사초롱
            foreach (float a in new[] { 30f, 60f, 120f, 150f, 210f, 240f, 300f, 330f })
            {
                var p = Polar(a, 34.5f);
                if (!Free(p, 0.8f)) continue;
                Place(v, "cheongsa_lantern", "Cheongsa", p, 3.4f, FaceCenterYaw(p, 90f), Col.Trunk, new Color(0.8f, 0.2f, 0.2f));
                Reserve(p, 1f);
                var lg = new GameObject("CheongsaLight"); lg.transform.SetParent(v, false); lg.transform.position = p + Vector3.up * 2.6f;
                var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.55f, 0.45f); lt.range = 6f; lt.intensity = 1.2f; lt.shadows = LightShadows.None;
            }

            // 계절 문 주변 숲
            for (int s = 0; s < 4; s++) BuildPortalGrove(v, s);

            // 돌광장 바깥 둘레 꽃길(문 쪽 길은 비운다)
            for (int i = 0; i < 36; i++)
            {
                float a = i * 10f + 5f;
                bool nearPath = false;
                for (int s = 0; s < 4; s++) if (Mathf.Abs(Mathf.DeltaAngle(a, WorldMap.HubPortalAngle[s])) < 9f) nearPath = true;
                if (nearPath) continue;
                var p = Polar(a + Rnd(-2f, 2f), 27.6f + Rnd(-0.4f, 0.6f));
                if (!Free(p, 0.6f)) continue;
                Place(v, i % 3 == 0 ? "grass_tuft" : "flower_patch", "RimFlowers", p, i % 3 == 0 ? 0.9f : 1.6f, Rnd(0, 360), Col.None, new Color(1f, 0.8f, 0.85f), i % 3 != 0);
            }

            // 광장 가장자리 숲(섬 안쪽만)
            for (int i = 0; i < 60; i++)
            {
                var p = Polar(Rnd(0f, 360f), Rnd(49f, 57f));
                if (!WorldMap.InsideIsland(p, 2.5f) || !Free(p, 2.6f)) continue;
                int k = (int)(Rnd() * 4f) % 4;
                string[] mix = { "tree_cherry", "tree_summer", "tree_maple", "tree_summer" };
                Place(v, mix[k], "Tree", p, 6f + Rnd(0f, 2.4f), Rnd(0, 360), Col.Trunk, new Color(0.4f, 0.7f, 0.4f));
                Reserve(p, 2.8f);
            }

            // 상인 모리·길잡이 세라핀
            var npcRoot = new GameObject("NPCs_Plaza").transform; npcRoot.SetParent(v, false);
            BuildNpc(npcRoot, "npc_guide", "guide", "세라핀", "별빛 광장의 길잡이", new Vector3(3.4f, 0.05f, -13.2f), new Vector3(0, 0, -20f), 1.7f,
                new[] { "광장 둘레의 계절 문 앞에서 [F]를 누르면 그 계절 마을로 건너가요.", "지금은 북서쪽 봄의 문만 열려 있어요. 수호자를 물리치면 다음 문이 열려요.", "코인을 모아 모리 할아버지께 강화를 받아 보세요." }, new Color(0.8f, 0.7f, 1f));
            BuildNpc(npcRoot, "npc_merchant", "merchant", "모리", "강화소 상인", new Vector3(-9.5f, 0.05f, -17.5f), new Vector3(0, 0, -30f), 1.72f,
                new[] { "허허, 좋은 물건은 발로 찾는 법이지.", "코인은 모험에서 벌어야 제맛이라네.", "스킬 강화는 해금한 계절 스킬만 가능하다네." }, new Color(0.7f, 0.3f, 0.3f));
            Place(v, "market_stall", "ShopStall", new Vector3(-9.5f, 0, -21.5f), 4.2f, 180f, Col.Box, new Color(0.9f, 0.6f, 0.3f));
        }

        // ------------------------------------------------------------------ 계절 맵
        static readonly string[] TreeModel = { "tree_cherry", "tree_summer", "tree_maple", "tree_fir" };
        static readonly Color[] TreeCol = { new Color(1f, 0.7f, 0.85f), new Color(0.3f, 0.7f, 0.3f), new Color(0.9f, 0.4f, 0.15f), new Color(0.85f, 0.95f, 1f) };
        static readonly string[] CathModel = { "cathedral_spring", "cathedral_summer", "cathedral_autumn", "cathedral_winter" };
        static readonly string[] NpcFolderA = { "npc_knight", "npc_summer_a", "npc_autumn_a", "npc_winter_a" };
        static readonly string[] NpcFolderB = { "npc_florist", "npc_summer_b", "npc_autumn_b", "npc_winter_b" };
        static readonly float[] NpcHA = { 1.85f, 1.72f, 1.72f, 1.72f };
        static readonly float[] NpcHB = { 1.6f, 1.66f, 1.66f, 1.66f };
        static readonly string[][] LinesA =
        {
            new[] { "봄의 정령들이 예전 같지 않아. 조심해라.", "검은 가볍게, 발은 빠르게. 그게 기사의 기본이지.", "안쪽 사냥터로 갈수록 정령들이 단단해져." },
            new[] { "여름의 정령들은 성질이 급해요. 방심하면 안 돼요.", "호숫가 쪽은 안전하지만 안쪽은 달라요.", "강화를 하고 오면 훨씬 수월할 거예요." },
            new[] { "해 질 녘 숲은 더 위험하단다. 단단히 준비하렴.", "호박 정령들은 한 번 물리면 오래 가지.", "수호자는 만만치 않을 게야." },
            new[] { "눈 속에서는 한눈을 팔면 끝이에요.", "여기서부터가 진짜 시험이에요.", "마지막 수호자는 지금까지와는 차원이 달라요." },
        };
        static readonly string[][] LinesB =
        {
            new[] { "오늘의 추천은 벚꽃 꽃다발이에요!", "꽃은 계절을 가장 먼저 알려 주는 친구예요.", "마을에 꽃이 피면 정령들도 순해질 거예요." },
            new[] { "반딧불 등불은 밤길을 밝혀 줘요.", "호숫가에서 보는 반딧불이 제일 예뻐요.", "여름 밤은 짧으니까 서둘러요." },
            new[] { "올해 감은 정말 달아요. 하나 드려요?", "단풍이 지기 전에 수확을 마쳐야 해요.", "숲 안쪽에서 길을 잃지 마세요." },
            new[] { "눈꽃 결정으로 만든 장식은 녹지 않는다네.", "눈 내리는 소리를 가만히 들어 보게나.", "추위가 심할수록 별이 선명해진단다." },
        };

        static void BuildSeasonMap(Transform z, int s, Color ph)
        {
            var o = WorldMap.Origin(s);
            var vc = WorldMap.VillageCenter(s);
            var court = WorldMap.CourtPos(s);
            var road = roadsCache[s];
            faceC = vc;
            lampColor = s == 3 ? new Color(0.62f, 0.8f, 1f) : WarmLamp;

            // 성
            var cp = WorldMap.CastlePos(s);
            Place(z, CathModel[s], "Castle_" + s, cp, 28f, FaceYawTo(cp, court), Col.Box, ph);
            Reserve(cp, 20f); Reserve(court, 15f); Reserve(vc, WorldMap.VillageR + 3f);
            for (int t = 0; t < 3; t++) foreach (var c in WorldMap.Camps(s, t)) Reserve(c, 8f);

            BuildSeasonVillage(z, s);

            // 길가 가로등 (마을 바깥부터)
            float acc = 0f; bool left = true;
            for (int i = 1; i < road.Length; i++)
            {
                Vector2 a = road[i - 1], b = road[i];
                float len = (b - a).magnitude; if (len < 0.01f) continue;
                Vector2 dir = (b - a) / len; Vector2 side = new Vector2(-dir.y, dir.x);
                for (float t = 0f; t < len; t += 2f)
                {
                    acc += 2f;
                    if (acc >= 15f && (a + dir * t - new Vector2(vc.x, vc.z)).magnitude > WorldMap.VillageR - 6f)
                    {
                        acc = 0f; left = !left;
                        var lp = a + dir * t + side * (left ? 4.3f : -4.3f);
                        var l3 = new Vector3(lp.x, 0, lp.y);
                        if (WorldMap.MapIndex(l3) == s) AddLamp(z, l3, 4.8f);
                    }
                }
            }
            // 사냥터 입구 이정표
            float[] fracs = { 0.23f, 0.49f, 0.73f };
            for (int t = 0; t < 3; t++)
            {
                var rp = WorldMap.RoadAt(s, fracs[t], out var d);
                var sp = rp + new Vector2(-d.y, d.x) * (t % 2 == 0 ? 4.6f : -4.6f);
                Place(z, "signpost", "FieldSign_" + t, new Vector3(sp.x, 0, sp.y), 2.8f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 90f, Col.None, new Color(0.6f, 0.45f, 0.3f));
                Reserve(new Vector3(sp.x, 0, sp.y), 2f);
            }
            // 성 앞마당 결전장: 부서진 기둥 원
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * 360f + 22.5f;
                var p = court + Polar(a, 13.6f);
                if (RoadDist(p) < 4f) continue;
                Place(z, "ruin_pillar", "CourtPillar", p, Rnd(4.2f, 6.2f), Rnd(0, 360), Col.Box, new Color(0.8f, 0.8f, 0.75f));
            }
            // 성 앞 돌 아치 + 깃발
            {
                var rp = WorldMap.RoadAt(s, 0.93f, out var d);
                Place(z, "stone_arch", "CourtArch", new Vector3(rp.x, 0, rp.y), 7.5f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, Col.None, new Color(0.7f, 0.7f, 0.7f), false);
                Vector2 side = new Vector2(-d.y, d.x);
                foreach (int sd in new[] { -1, 1 })
                {
                    var bp = rp + side * (sd * 6f) - d * 2f;
                    Place(z, "banner_pole", "CourtBanner", new Vector3(bp.x, 0, bp.y), 6f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 180f, Col.Trunk, new Color(0.2f, 0.3f, 0.8f));
                }
            }
            // 몬스터 진영 주변 바위 + 소품
            for (int t = 0; t < 3; t++)
                foreach (var c in WorldMap.Camps(s, t))
                    for (int k = 0; k < 3; k++)
                    {
                        var p = c + Polar(k * 120f + Rnd(0, 50), 7f);
                        if (RoadDist(p) < 3.5f || !WorldMap.InsideIsland(p, 6f)) continue;
                        Place(z, "rocks", "CampRock", p, Rnd(1.3f, 2.4f) * (1f + 0.15f * t), Rnd(0, 360), Col.Box, new Color(0.55f, 0.55f, 0.6f));
                    }

            // 등불 퀘스트 목표 3곳
            string lampModel = s == 0 || s == 2 ? "stone_lantern" : "cheongsa_lantern";
            Color[] lampCol = { new Color(1f, 0.6f, 0.8f), new Color(0.6f, 1f, 0.7f), new Color(1f, 0.6f, 0.25f), new Color(0.6f, 0.85f, 1f) };
            var lms = WorldMap.Landmarks(s);
            for (int t = 0; t < lms.Length; t++)
            {
                var lm = lms[t];
                var lp = Place(z, lampModel, "QuestLamp", lm, s == 0 || s == 2 ? 2.4f : 3.6f, YawTo(lm, WorldMap.FieldCenter(s, t)), Col.Trunk, new Color(0.7f, 0.7f, 0.7f));
                var lg = new GameObject("Glow"); lg.transform.SetParent(lp.transform, false); lg.transform.position = lm + Vector3.up * 1.8f;
                var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.color = lampCol[s]; lt.range = 12f; lt.intensity = 0f; lt.shadows = LightShadows.None;
                var ql = lp.AddComponent<QuestLamp>(); ql.glow = lt; ql.color = lampCol[s];
                Place(z, "flower_patch", "LampFlowers", lm + Polar(s * 40f + 200f, 1.8f), 0.8f, s * 50f, Col.None, lampCol[s], true);
                Reserve(lm, 4f);
            }

            // 시냇물 + 돌다리
            BuildStream(z, s);
            BuildIslandRim(z, s);
            // 계절 명소: 봄 연못·꽃밭, 여름 호수·폭포, 가을 황금 정원, 겨울 얼어붙은 연못
            BuildSeasonFeatures(z, s);

            // 퀘스트 수집품 5개 (사냥터 주변)
            int got = 0;
            for (int tries = 0; got < 5 && tries < 500; tries++)
            {
                var fc = WorldMap.FieldCenter(s, got % 3);
                float a = got * 72f + Rnd(0, 40) + s * 17f + (tries / 30) * 41f;
                var p = fc + Polar(a, Rnd(10f, 24f));
                if (WorldMap.MapIndex(p) != s || !WorldMap.InsideIsland(p, 9f)) continue;
                if (RoadDist(p) < 3f || !Free(p, 3f)) continue;
                MakeQuestItem(z, s, p, got);
                Reserve(p, 4f);
                got++;
            }
            if (got < 5) Debug.LogWarning($"[FourSeasons] only {got} quest items placed in season {s}");

            // 계절 소품
            // 식물·작은 소품은 바위·나무·통나무 둘레나 같은 식물 곁에 무리 지어 자라게 한다(아무 데나 흩뿌리지 않음)
            var anchors = new List<Vector4>();   // x, z, 반지름
            var clumpy = new HashSet<string> { "bush_azalea", "sunflowers", "mushrooms", "flower_patch", "grass_tuft", "pumpkin", "ice_crystal" };
            var vcS = WorldMap.VillageCenter(s);
            System.Func<Vector3, float, bool> okSpot = (q, rr) =>
                WorldMap.InsideIsland(q, 7f) && WorldMap.MapIndex(q) == s && (q - vcS).magnitude > WorldMap.VillageR + 3f && RoadDist(q) >= 4.5f && Free(q, rr);
            System.Action<string, int, float, float, Col, bool, float> scatter = (model, count, hMin, hMax, col, fitW, rad) =>
            {
                bool clump = clumpy.Contains(model);
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = Vector3.zero; bool found = false;
                    if (clump && anchors.Count > 0 && Rnd() < 0.78f)
                    {
                        for (int tr = 0; tr < 14 && !found; tr++)
                        {
                            var an = anchors[Mathf.Min(anchors.Count - 1, (int)(Rnd() * anchors.Count))];
                            float d = an.z + rad + Rnd(0.2f, 2.8f), ang = Rnd(0f, Mathf.PI * 2f);
                            p = new Vector3(an.x + Mathf.Cos(ang) * d, 0f, an.y + Mathf.Sin(ang) * d);
                            found = okSpot(p, rad);
                        }
                    }
                    if (!found && !FindSpot(s, rad, 4.5f, out p)) break;
                    Place(z, model, model, p, Rnd(hMin, hMax), Rnd(0, 360), col, TreeCol[s], fitW);
                    Reserve(p, rad);
                    if (model == "ice_crystal" && i % 3 == 0) PointLight(z, p + Vector3.up * 1.8f, new Color(0.45f, 0.72f, 1f), 8f, 1.8f);   // 겨울: 푸른 빛
                    if (model == "rocks" || model == "ruin_pillar" || model == "mossy_log" || (clump && Rnd() < 0.35f)) anchors.Add(new Vector4(p.x, p.z, rad * 0.6f, 0));
                }
            };
            scatter("rocks", 14, 1.4f, 3.2f, Col.Box, false, 2.5f);
            if (s == 0)
            {
                scatter("bush_azalea", 30, 1.3f, 2.1f, Col.None, false, 1.8f);
                for (int i = 1; i <= 3; i++)
                {
                    var rp = WorldMap.RoadAt(s, 0.16f + i * 0.17f, out var d);
                    Place(z, "rose_arch", "RoseArch", new Vector3(rp.x, 0, rp.y), 6.4f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, Col.None, new Color(1f, 0.6f, 0.7f), true);
                }
                Place(z, "gazebo", "SpringGazebo", court + Polar(150f, 22f), 7.5f, YawTo(court + Polar(150f, 22f), court), Col.Box, new Color(0.8f, 0.85f, 1f));
                scatter("goddess_statue", 1, 4.8f, 5.2f, Col.Box, false, 2.6f);
            }
            else if (s == 1)
            {
                scatter("sunflowers", 26, 2.0f, 2.8f, Col.None, false, 2.2f);
                scatter("lotus_pond", 5, 6f, 8f, Col.None, true, 5f);
                scatter("market_cart", 3, 3.6f, 4f, Col.Box, false, 3f);
                scatter("windmill", 1, 13f, 14f, Col.Box, false, 7f);
            }
            else if (s == 2)
            {
                scatter("haystack", 10, 2.0f, 2.7f, Col.Box, false, 2.4f);
                scatter("onggi_jars", 8, 1.2f, 1.6f, Col.Box, false, 1.8f);
                scatter("pumpkin", 16, 0.9f, 1.8f, Col.None, false, 1.4f);
                scatter("persimmon_tree", 14, 6f, 7.5f, Col.Trunk, false, 3.5f);
                scatter("windmill", 1, 13f, 14f, Col.Box, false, 7f);
                scatter("stone_pagoda", 2, 4.5f, 5.5f, Col.Box, false, 2.6f);
            }
            else
            {
                scatter("ice_crystal", 22, 2.4f, 4.6f, Col.Box, false, 2.4f);
                scatter("snowman", 6, 2.8f, 3.6f, Col.Box, false, 2f);
                scatter("stone_pagoda", 3, 4.5f, 5.5f, Col.Box, false, 2.6f);
            }
            scatter("ruin_pillar", 8, 3.5f, 5.5f, Col.Box, false, 2f);
            if (s == 0 || s == 2) scatter("veg_garden", 3, 4.5f, 5f, Col.None, true, 3.5f);
            scatter("mossy_log", s == 3 ? 4 : 8, 2.8f, 3.6f, Col.Box, true, 2.2f);

            // 숲
            int placed = 0;
            for (int i = 0; i < 150; i++)
            {
                if (!FindSpot(s, 3.4f, 6.5f, out var p)) break;
                Place(z, TreeModel[s], "Tree", p, (s == 3 ? 7f : 6f) + Rnd(0f, 2.2f), Rnd(0, 360), Col.Trunk, TreeCol[s]);
                Reserve(p, 3.4f);
                if (placed % 2 == 0) anchors.Add(new Vector4(p.x, p.z, 2.6f, 0));
                placed++;
            }
            Debug.Log($"[FourSeasons] map {s}: trees={placed}");

            if (s != 3) scatter("mushrooms", s == 2 ? 14 : 9, 0.9f, 1.6f, Col.None, false, 1.2f);
            if (s != 3) scatter("flower_patch", s == 0 ? 36 : (s == 1 ? 20 : 10), 1.4f, 2.4f, Col.None, true, 1.4f);
            if (s != 3) scatter("barrels", 3, 1.4f, 1.7f, Col.Box, false, 1.6f);
            scatter("grass_tuft", s == 3 ? 20 : (s == 1 ? 150 : 60), 0.7f, s == 1 ? 1.6f : 1.2f, Col.None, false, 0.9f);
            lampColor = WarmLamp;
        }

        static float FaceYawTo(Vector3 p, Vector3 target)
        {
            Vector3 d = new Vector3(target.x - p.x, 0, target.z - p.z);
            if (d.sqrMagnitude < 0.01f) return 0f;
            return Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
        }

        // ------------------------------------------------------------------ 계절 마을
        static void BuildSeasonVillage(Transform z, int s)
        {
            var vc = WorldMap.VillageCenter(s);
            faceC = vc;
            Color[] pcol = { new Color(1f, 0.6f, 0.85f), new Color(0.45f, 0.95f, 0.9f), new Color(1f, 0.65f, 0.3f), new Color(0.65f, 0.85f, 1f) };
            // 귀환 포탈: 마을 가운데, 도착 지점(동쪽)을 바라본다
            BuildPortal(z, new Vector3(vc.x, 0.05f, vc.z), false, s, vc + new Vector3(10f, 0f, 0f), "ReturnPortal_" + s);
            Reserve(vc, 4.5f);

            // 집
            float[] angs = { 50f, 80f, 110f, 140f, 170f, 200f, 230f, 260f, 290f, 315f };
            for (int i = 0; i < angs.Length; i++)
            {
                var p = vc + Polar(angs[i], 22f + (i % 2) * 3f);
                bool tower = i % 4 == 2;
                Place(z, tower ? "house_tower" : "house_cottage", "House", p, tower ? 12f : 8f + (i % 3) * 0.4f, FaceCenterYaw(p), Col.Box, new Color(0.9f, 0.8f, 0.7f));
                Reserve(p, 6f);
            }
            // 가로등 · 꽃길
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36f + 18f;
                if (a > 330f || a < 30f) continue;
                AddLamp(z, vc + Polar(a, 15f), 5.0f);
            }
            string[] bedModel = { "bush_azalea", "sunflowers", "pumpkin", "ice_crystal" };
            float[] bedH = { 1.3f, 2.0f, 1.0f, 1.8f };
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + 22.5f + 180f;
                Place(z, bedModel[s], "Bed", vc + Polar(a, 12.2f), bedH[s], a, Col.None, pcol[s]);
            }
            foreach (float a in new[] { 120f, 240f }) { var p = vc + Polar(a, 17f); Place(z, "bench", "Bench", p, 1.5f, FaceCenterYaw(p), Col.Box, new Color(0.5f, 0.35f, 0.2f)); }
            // 계절 특색
            if (s == 0) { Place(z, "gazebo", "VGazebo", vc + Polar(180f, 14f), 7f, FaceCenterYaw(vc + Polar(180f, 14f)), Col.Box, new Color(0.8f, 0.85f, 1f)); Place(z, "market_stall", "Stall", vc + Polar(100f, 17f), 4f, FaceCenterYaw(vc + Polar(100f, 17f)), Col.Box, new Color(0.9f, 0.5f, 0.6f)); }
            if (s == 1) { Place(z, "lotus_pond", "VPond", vc + Polar(190f, 14f), 7f, 0f, Col.None, pcol[s], true); Place(z, "market_stall", "Stall", vc + Polar(100f, 17f), 4f, FaceCenterYaw(vc + Polar(100f, 17f)), Col.Box, new Color(0.5f, 0.8f, 0.5f)); }
            if (s == 2) { Place(z, "haystack", "Hay", vc + Polar(200f, 15f), 2.2f, 20f, Col.Box, new Color(0.9f, 0.8f, 0.4f)); Place(z, "onggi_jars", "Jars", vc + Polar(170f, 16f), 1.4f, 30f, Col.Box, new Color(0.45f, 0.3f, 0.2f)); Place(z, "market_stall", "Stall", vc + Polar(100f, 17f), 4f, FaceCenterYaw(vc + Polar(100f, 17f)), Col.Box, new Color(0.9f, 0.6f, 0.3f)); }
            if (s == 3) { Place(z, "stone_pagoda", "VPagoda", vc + Polar(185f, 15f), 5f, 0f, Col.Box, new Color(0.8f, 0.85f, 0.9f)); Place(z, "snowman", "VSnowman", vc + Polar(150f, 14f), 3f, FaceCenterYaw(vc + Polar(150f, 14f)), Col.Box, Color.white); }
            Place(z, "barrels", "Barrels", vc + Polar(80f, 18f), 1.5f, 40f, Col.Box, new Color(0.6f, 0.45f, 0.3f));
            Place(z, "crates", "Crates", vc + Polar(122f, 18f), 1.3f, 70f, Col.Box, new Color(0.6f, 0.45f, 0.3f));
            // 마을 입구(동쪽) 깃발
            foreach (int sd in new[] { -1, 1 })
            {
                var bp = vc + new Vector3(27f, 0, sd * 5f);
                Place(z, "banner_pole", "VillageBanner", bp, 6.5f, 90f + 180f, Col.Trunk, new Color(0.2f, 0.3f, 0.8f));
            }
            Place(z, "signpost", "VillageSign", vc + new Vector3(15.5f, 0, 4.5f), 2.8f, 90f, Col.None, new Color(0.6f, 0.45f, 0.3f));

            // NPC 둘
            var npcRoot = new GameObject("NPCs_" + WorldMap.SeasonNames[s]).transform; npcRoot.SetParent(z, false);
            BuildNpc(npcRoot, NpcFolderA[s], QuestManager.NpcId(s, 'a'), QuestManager.NpcA[s], QuestManager.NpcATitle[s], vc + new Vector3(6.2f, 0.05f, 7.0f), vc, NpcHA[s], LinesA[s], pcol[s]);
            BuildNpc(npcRoot, NpcFolderB[s], QuestManager.NpcId(s, 'b'), QuestManager.NpcB[s], QuestManager.NpcBTitle[s], vc + new Vector3(-6.8f, 0.05f, 6.2f), vc, NpcHB[s], LinesB[s], pcol[s]);
            Campfire(z, vc + new Vector3(0.5f, 0.05f, 11.5f));
        }

        // ------------------------------------------------------------------ 섬 가장자리 숲·바위
        /// <summary>섬 둘레 가장자리를 나무·바위·덤불·꽃으로 채워 휑하지 않게 한다(길·물길·건물 자리는 피한다).</summary>
        static void BuildIslandRim(Transform z, int s)
        {
            var o = WorldMap.Origin(s);
            string tree = TreeModel[s];
            int placed = 0;
            for (int i = 0; i < 260 && placed < 130; i++)
            {
                float ang = Rnd(0f, Mathf.PI * 2f);
                float R = WorldMap.Radius(s, ang);
                float inset = Rnd(1.8f, 12f);
                var p = o + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (R - inset);
                p.y = 0f;
                if (!WorldMap.InsideIsland(p, 1.2f) || WorldMap.MapIndex(p) != s) continue;
                if (RoadDist(p) < 5f) continue;
                int k = i % 8;
                float r = k < 4 ? 2.6f : 1.6f;
                if (!Free(p, r)) continue;
                if (k < 4)
                {
                    string m = (s == 2 && k == 1) ? "persimmon_tree" : tree;
                    Place(z, m, "RimTree", p, Rnd(6.5f, 10f), Rnd(0, 360), Col.Trunk, TreeCol[s]);
                    Reserve(p, 2.6f);
                }
                else if (k == 4 || k == 5)
                {
                    if (s == 3) Place(z, "ice_crystal", "RimCrystal", p, Rnd(1.8f, 3.4f), Rnd(0, 360), Col.Box, new Color(0.6f, 0.85f, 1f));
                    else Place(z, "rocks", "RimRocks", p, Rnd(2.2f, 4.2f), Rnd(0, 360), Col.Box, new Color(0.5f, 0.5f, 0.55f), true);
                    Reserve(p, 2f);
                }
                else if (k == 6)
                {
                    string[] bush = { "bush_azalea", "bush_azalea", "sunflowers", "mushrooms" };
                    Place(z, bush[s], "RimBush", p, Rnd(1.2f, 1.9f), Rnd(0, 360), Col.None, new Color(1f, 0.6f, 0.8f));
                    Reserve(p, 1.2f);
                }
                else
                {
                    Place(z, "flower_patch", "RimFlowers", p, Rnd(2.4f, 3.6f), Rnd(0, 360), Col.None, new Color(1f, 0.8f, 0.85f), true);
                    Reserve(p, 1.2f);
                }
                placed++;
            }
            Debug.Log($"[FourSeasons] island rim {s}: {placed} props");
        }

        // ------------------------------------------------------------------ 시냇물
        static Material waterMat;

        static void BuildStream(Transform z, int s)
        {
            var o = WorldMap.Origin(s);
            var m0 = WorldMap.RoadAt(s, 0.395f, out var d);
            var nrm = new Vector2(-d.y, d.x);
            var pts = new List<Vector3>();
            for (float t = -70f; t <= 190f; t += 10f)
            {
                var q = m0 + nrm * t + d * (Mathf.Sin(t * 0.07f + s) * 9f);
                var p = new Vector3(q.x, 0.07f, q.y);
                if (!WorldMap.InsideIsland(p, 3f) || WorldMap.MapIndex(p) != s) { if (pts.Count > 2 && t > 0) break; pts.Clear(); continue; }
                pts.Add(p);
            }
            if (pts.Count < 4) return;
            // 하류는 섬 가장자리까지 끊김 없이 이어 간다(끝은 폭포로 떨어진다)
            Vector3 fallDir;
            {
                Vector3 last = pts[pts.Count - 1]; fallDir = last - pts[pts.Count - 2]; fallDir.y = 0f; fallDir.Normalize();
                for (int k = 0; k < 60; k++)
                {
                    var np = last + fallDir * 3f;
                    if (!WorldMap.InsideIsland(np, 0.8f) || WorldMap.MapIndex(np) != s) break;
                    pts.Add(np); last = np;
                }
            }
            var smooth = new List<Vector3>();
            for (int i = 0; i + 1 < pts.Count; i++)
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 6f;
                    Vector3 p0 = pts[Mathf.Max(0, i - 1)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(pts.Count - 1, i + 2)];
                    smooth.Add(0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t));
                }
            smooth.Add(pts[pts.Count - 1]);
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            float along = 0f;
            for (int i = 0; i < smooth.Count; i++)
            {
                Vector3 dd = (smooth[Mathf.Min(i + 1, smooth.Count - 1)] - smooth[Mathf.Max(i - 1, 0)]); dd.y = 0; dd.Normalize();
                Vector3 nn = new Vector3(-dd.z, 0, dd.x);
                float w = 2.2f + 0.5f * Mathf.Sin(i * 0.7f);
                if (i > 0) along += (smooth[i] - smooth[i - 1]).magnitude;
                verts.Add(smooth[i] + nn * w); verts.Add(smooth[i] - nn * w);
                uvs.Add(new Vector2(0, along / 6f)); uvs.Add(new Vector2(1, along / 6f));
                if (i > 0) { int b = i * 2; tris.AddRange(new[] { b - 2, b, b - 1, b - 1, b, b + 1 }); }
                Reserve(smooth[i], w + 1.2f);
            }
            var m = new Mesh { name = "stream_" + s };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            if (m.normals.Length > 0 && m.normals[0].y < 0) { tris.Reverse(); m.SetTriangles(tris, 0); m.RecalculateNormals(); }
            var go = new GameObject("Stream");
            go.transform.SetParent(z, false);
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(m, "stream_" + s);
            var mr = go.AddComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off;
            // 겨울 시냇물은 꽁꽁 언 얼음, 나머지는 흐르는 물
            mr.sharedMaterial = s == 3 ? Lit("PondIce", new Color(0.78f, 0.9f, 1f), texSoft, 0.98f, new Color(0.12f, 0.2f, 0.32f))
                                       : WaterMat("StreamFlow", false, new Vector2(4.4f, 6f), 0.9f, 1f);
            // 물가: 젖은 흙·자갈 띠(물 아래로 비쳐 보이는 바닥, 잔디가 여기서 끝난다)
            {
                var bv = new List<Vector3>(); var buv = new List<Vector2>(); float al = 0f;
                for (int i = 0; i < smooth.Count; i++)
                {
                    Vector3 dd = (smooth[Mathf.Min(i + 1, smooth.Count - 1)] - smooth[Mathf.Max(i - 1, 0)]); dd.y = 0; dd.Normalize();
                    Vector3 nn = new Vector3(-dd.z, 0, dd.x);
                    float w = 2.2f + 0.5f * Mathf.Sin(i * 0.7f) + 0.9f + 0.3f * Mathf.Sin(i * 1.9f + s);
                    if (i > 0) al += (smooth[i] - smooth[i - 1]).magnitude;
                    var c0 = new Vector3(smooth[i].x, 0.05f, smooth[i].z);
                    bv.Add(c0 + nn * w); bv.Add(c0 - nn * w);
                    buv.Add(new Vector2(0, al / (2f * w))); buv.Add(new Vector2(1, al / (2f * w)));
                }
                var bm = new Mesh { name = "streambank_" + s };
                bm.SetVertices(bv); bm.SetUVs(0, buv); bm.SetTriangles(tris, 0); bm.RecalculateNormals(); bm.RecalculateBounds();
                var bgo = new GameObject("StreamBank"); bgo.transform.SetParent(z, false);
                bgo.AddComponent<MeshFilter>().sharedMesh = SaveMesh(bm, "streambank_" + s);
                var bmr = bgo.AddComponent<MeshRenderer>(); bmr.shadowCastingMode = ShadowCastingMode.Off;
                if (texBank == null) texBank = MakeBankTexture();
                var bankMat = Lit(s == 3 ? "StreamBankSnow" : "StreamBank", s == 3 ? new Color(0.92f, 0.95f, 1f) : Color.white, texBank, 0.2f);
                bankMat.SetFloat("_Surface", 1f); bankMat.SetFloat("_Blend", 0f); bankMat.SetFloat("_SrcBlend", 5f); bankMat.SetFloat("_DstBlend", 10f); bankMat.SetFloat("_ZWrite", 0f);
                bankMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); bankMat.SetOverrideTag("RenderType", "Transparent"); bankMat.renderQueue = 2460;
                EditorUtility.SetDirty(bankMat);
                bmr.sharedMaterial = bankMat;
            }
            for (int i = 2; i < smooth.Count - 2; i += 4)
            {
                Vector3 dv = (smooth[i + 1] - smooth[i - 1]).normalized; Vector3 nn = new Vector3(-dv.z, 0, dv.x);
                float sd = (i / 4) % 2 == 0 ? 1f : -1f;
                Place(z, i % 8 == 2 ? "rocks" : "grass_tuft", "StreamSide", new Vector3(smooth[i].x, 0, smooth[i].z) + nn * sd * 3.6f, i % 8 == 2 ? 1.1f : 0.9f, i * 37f, Col.None, new Color(0.5f, 0.5f, 0.55f));
            }
            // 물길 위에 먼저 놓인 소품은 치운다(길·다리 쪽은 아래 다리 처리에서 따로 정리)
            {
                var poly = new Vector2[smooth.Count];
                for (int i = 0; i < smooth.Count; i++) poly[i] = new Vector2(smooth[i].x, smooth[i].z);
                int removed = 0;
                foreach (var t in z.GetComponentsInChildren<Transform>())
                {
                    if (t == null || t.parent != z || t.Find("Model") == null || t.name == "StreamSide") continue;
                    if (WorldMap.DistToPolyline(new Vector2(t.position.x, t.position.z), poly) < 5.2f) { Object.DestroyImmediate(t.gameObject); removed++; }
                }
                if (removed > 0) Debug.Log($"[FourSeasons] stream {s}: cleared {removed} props in the water path");
            }
            // 상류: 바위 언덕에서 샘이 솟는다
            {
                Vector3 src = smooth[0]; Vector3 fwd = (smooth[Mathf.Min(6, smooth.Count - 1)] - src); fwd.y = 0f; fwd.Normalize();
                Vector3 side = new Vector3(-fwd.z, 0, fwd.x);
                Place(z, "rocks", "SpringRocks", src - fwd * 3.6f, 6.0f, Rnd(0, 360), Col.Box, new Color(0.5f, 0.5f, 0.55f), true);
                Place(z, "rocks", "SpringRocks", src - fwd * 2.2f + side * 4.4f, 3.8f, Rnd(0, 360), Col.Box, new Color(0.5f, 0.5f, 0.55f), true);
                Place(z, "rocks", "SpringRocks", src - fwd * 2.2f - side * 4.4f, 3.4f, Rnd(0, 360), Col.Box, new Color(0.5f, 0.5f, 0.55f), true);
                Place(z, "mossy_log", "SpringLog", src - fwd * 0.6f + side * 6.2f, 2.6f, Rnd(0, 360), Col.Box, new Color(0.4f, 0.3f, 0.2f), true);
                Blob(z, "SpringPool", src, 3.4f, s * 1.7f, WaterMat("PondFlow", true, new Vector2(13f, 13f), 0.08f, 0.6f), 0.06f);
                Reserve(src - fwd * 3f, 8f);
            }
            // 하류: 섬 가장자리에서 구름 바다로 떨어지는 폭포
            {
                Vector3 e = smooth[smooth.Count - 1]; Vector3 fd = fallDir;
                var fallMat = WaterMat("StreamFall", false, new Vector2(5.2f, 26f), 3.0f, 1.6f);
                var sheet = Prim(PrimitiveType.Quad, "StreamWaterfall", z, e + fd * 1.1f + Vector3.up * -13f, new Vector3(5.4f, 26f, 1f), fallMat);
                sheet.transform.rotation = Quaternion.LookRotation(-fd, Vector3.down);
                { var sr = sheet.GetComponent<Renderer>(); sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false; }
                var mistMat = Particle("StreamMist", texSoft, true);
                mistMat.SetColor("_TintColor", new Color(0.35f, 0.5f, 0.62f, 0.4f));
                LocalFx("FallMist", z, e + fd * 2.5f + Vector3.up * -23f, mistMat, new Color(0.8f, 0.9f, 1f, 0.35f), new Color(1f, 1f, 1f, 0.35f), 3f, 6f,
                    3.2f, 12f, ParticleSystemShapeType.Box, new Vector3(4f, 1f, 1f), 0.3f, 1.0f, -0.08f, 0.2f);
                LocalFx("FallSpray", z, e + fd * 1.2f + Vector3.up * -0.3f, mistMat, new Color(1f, 1f, 1f, 0.6f), new Color(0.8f, 0.9f, 1f, 0.6f), 0.5f, 1.2f,
                    1.2f, 10f, ParticleSystemShapeType.Box, new Vector3(4f, 0.2f, 0.5f), 0.2f, 0.6f, 0.2f, 0.2f);
                Reserve(e, 7f);
            }
            // 돌다리: 길이 물길을 건너는 지점. 다리 위로 올라가 건너도록 메시 그대로 충돌을 붙인다
            int bi = 1; float bestD = float.MaxValue;
            for (int i = 1; i < smooth.Count - 1; i++)
            {
                float dm = (new Vector2(smooth[i].x, smooth[i].z) - m0).sqrMagnitude;
                if (dm < bestD) { bestD = dm; bi = i; }
            }
            Vector3 bd = smooth[Mathf.Min(bi + 1, smooth.Count - 1)] - smooth[bi - 1]; bd.y = 0;
            var br = Place(z, "stone_bridge", "StoneBridge", new Vector3(smooth[bi].x, -0.15f, smooth[bi].z), 8.5f, 0f, Col.None, new Color(0.6f, 0.6f, 0.6f), true);
            var bb = GetBounds(br);
            float streamYaw = Mathf.Atan2(bd.x, bd.z) * Mathf.Rad2Deg;
            br.transform.rotation = Quaternion.Euler(0, bb.size.x >= bb.size.z ? streamYaw : streamYaw + 90f, 0);
            foreach (var bmf in br.GetComponentsInChildren<MeshFilter>())
            {
                if (bmf.sharedMesh == null) continue;
                var mc = bmf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = bmf.sharedMesh;
            }
            // 다리 위·다리 입구에 먼저 놓인 길가 소품(가로등·바위·풀 등)은 치운다: 다리 길이 방향으로 2m씩 더 넓게
            var span = GetBounds(br);
            Vector3 ax = br.transform.right, az = br.transform.forward;
            float ex = Mathf.Abs(span.extents.x * ax.x) + Mathf.Abs(span.extents.z * ax.z);
            float ez = Mathf.Abs(span.extents.x * az.x) + Mathf.Abs(span.extents.z * az.z);
            int cleared = 0;
            foreach (var t in z.GetComponentsInChildren<Transform>())
            {
                if (t == null || t == br.transform || t.Find("Model") == null || t.IsChildOf(br.transform)) continue;
                Vector3 dp = t.position - br.transform.position;
                if (Mathf.Abs(Vector3.Dot(dp, ax)) < ex + 2f && Mathf.Abs(Vector3.Dot(dp, az)) < ez + 0.8f)
                { Object.DestroyImmediate(t.gameObject); cleared++; }
            }
            Reserve(br.transform.position, Mathf.Max(ex, ez) + 2f);
            if (cleared > 0) Debug.Log($"[FourSeasons] bridge {s}: cleared {cleared} props on the bridge");
        }

        static Texture2D texBank;
        /// <summary>물가 바닥: 젖은 흙 위에 둥근 자갈이 박힌 반복 텍스처.</summary>
        static Texture2D MakeBankTexture()
        {
            const int N = 256;
            var rnd = new System.Random(21);
            var pebbles = new List<Vector4>();
            for (int k = 0; k < 40; k++) pebbles.Add(new Vector4((float)rnd.NextDouble() * N, (float)rnd.NextDouble() * N, 3f + (float)rnd.NextDouble() * 6f, (float)rnd.NextDouble()));
            return SavePng("stream_bank", N, N, (x, y) =>
            {
                float n = Noise(x, y, 0.05f) * 0.55f + Noise(x, y, 0.25f) * 0.45f;
                // 풀밭과 어우러지는 이끼 낀 젖은 흙(초록빛 갈색)
                Color c = Color.Lerp(new Color(0.17f, 0.24f, 0.10f), new Color(0.31f, 0.40f, 0.17f), n);
                float tuft = Noise(x * 1.9f, y * 1.9f, 0.4f);
                if (tuft > 0.62f) c = Color.Lerp(c, new Color(0.36f, 0.50f, 0.20f), Mathf.Clamp01((tuft - 0.62f) * 5f));
                foreach (var pb in pebbles)
                {
                    float dx = Mathf.Abs(x - pb.x); dx = Mathf.Min(dx, N - dx);
                    float dy = Mathf.Abs(y - pb.y); dy = Mathf.Min(dy, N - dy);
                    float r = Mathf.Sqrt(dx * dx + dy * dy * 1.4f) / pb.z;
                    if (r < 1f)
                    {
                        Color pc = Color.Lerp(new Color(0.40f, 0.36f, 0.27f), new Color(0.55f, 0.50f, 0.38f), pb.w) * (1.05f - r * 0.35f);
                        c = Color.Lerp(c, pc, Mathf.Clamp01((1f - r) * 6f));
                    }
                }
                // 가장자리는 투명하게 풀밭 속으로 사라진다
                float edge = Mathf.Min(x, N - 1 - x) / (N * 0.22f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge));
                return new Color(c.r, c.g, c.b, a);
            }, true, TextureWrapMode.Repeat, 256);
        }

        /// <summary>흐르는 물 재질. stream=false면 연못(가운데서 바깥으로 얕아짐, 흐름 거의 없음).</summary>
        static Material WaterMat(string name, bool pond, Vector2 uvScale, float flow, float foam)
        {
            string path = $"{MatDir}/{name}.mat";
            var sh = Shader.Find("FourSeasons/Water");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = sh;
            mat.SetVector("_UVScale", new Vector4(uvScale.x, uvScale.y, 0, 0));
            mat.SetFloat("_FlowSpeed", flow);
            mat.SetFloat("_Foam", foam);
            mat.SetFloat("_EdgeMode", pond ? 1f : 0f);
            mat.SetFloat("_Bump", pond ? 0.35f : 0.6f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ 계절 명소
        static Texture2D texMeadow;

        /// <summary>둥글지만 가장자리가 울퉁불퉁한 납작한 원판(연못·호숫가·꽃밭 바닥).</summary>
        static GameObject Blob(Transform parent, string name, Vector3 c, float r, float ph, Material mat, float y, int segs = 56)
        {
            var v = new List<Vector3> { Vector3.zero }; var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) }; var tri = new List<int>();
            for (int i = 0; i < segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                float rr = r * (1f + 0.09f * Mathf.Sin(3f * a + ph) + 0.05f * Mathf.Sin(5f * a + 2.3f * ph) + 0.03f * Mathf.Sin(9f * a + ph * 0.7f));
                v.Add(new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr));
                uv.Add(new Vector2(Mathf.Cos(a) * rr / (2.4f * r) + 0.5f, Mathf.Sin(a) * rr / (2.4f * r) + 0.5f));
                tri.AddRange(new[] { 0, (i + 1) % segs + 1, i + 1 });
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals();
            if (m.normals[0].y < 0f) { tri.Reverse(); m.SetTriangles(tri, 0); m.RecalculateNormals(); }
            m.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = c + Vector3.up * y;
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(m, name + "_" + Mathf.RoundToInt(Mathf.Abs(c.x * 7f + c.z * 13f)));
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>물에 들어가지 못하게 막는 낮은 원기둥 충돌(눈에 보이지 않음).</summary>
        static void WaterBlocker(Transform parent, Vector3 c, float r)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "WaterBlock";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
            go.transform.SetParent(parent, false);
            go.transform.position = c + Vector3.up * 0.2f;
            go.transform.localScale = new Vector3(r * 2f, 1f, r * 2f);
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; mc.convex = true;
        }

        /// <summary>바닥에 까는 꽃밭·낙엽 무늬(가장자리가 부드럽게 사라짐).</summary>
        static GameObject GroundDecal(Transform parent, string name, Vector3 c, float r, Color tint)
        {
            if (texMeadow == null)
                texMeadow = SavePng("fx_meadow", 256, 256, (x, y) =>
                {
                    float u = (x - 127.5f) / 127.5f, v = (y - 127.5f) / 127.5f, rr = Mathf.Sqrt(u * u + v * v);
                    float fall = Mathf.Clamp01((1f - rr) / 0.45f);
                    float n = Noise(x * 1.7f, y * 1.7f, 0.35f), n2 = Noise(x, y, 0.06f);
                    float dots = n > 0.55f ? 1f : (n > 0.45f ? 0.5f : 0.15f);
                    return new Color(1f, 1f, 1f, Mathf.Clamp01(fall * dots * (0.6f + 0.6f * n2)));
                });
            var mat = Particle("Decal_" + name, texMeadow, false);
            mat.SetColor("_TintColor", new Color(tint.r * 0.5f, tint.g * 0.5f, tint.b * 0.5f, tint.a));   // 파티클 셰이더는 색을 2배로 그린다
            var q = Prim(PrimitiveType.Quad, name, parent, c + Vector3.up * 0.09f, new Vector3(r * 2f, r * 2f, 1f), mat);
            q.transform.rotation = Quaternion.Euler(90f, Rnd(0f, 360f), 0f);
            var qr = q.GetComponent<Renderer>(); qr.shadowCastingMode = ShadowCastingMode.Off; qr.receiveShadows = false;
            return q;
        }

        static ParticleSystem LocalFx(string name, Transform parent, Vector3 pos, Material mat, Color c0, Color c1, float size0, float size1,
            float life, float rate, ParticleSystemShapeType shape, Vector3 scale, float speed0, float speed1, float gravity, float noise)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var mn = ps.main; mn.loop = true; mn.prewarm = true; mn.startLifetime = life; mn.startSpeed = new ParticleSystem.MinMaxCurve(speed0, speed1);
            mn.startSize = new ParticleSystem.MinMaxCurve(size0, size1); mn.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
            mn.gravityModifier = gravity; mn.maxParticles = 1500; mn.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = shape; sh.scale = scale; sh.radius = scale.x;
            if (noise > 0f) { var nz = ps.noise; nz.enabled = true; nz.strength = noise; nz.frequency = 0.5f; }
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.9f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static void PointLight(Transform parent, Vector3 pos, Color c, float range, float intensity)
        {
            var lg = new GameObject("FeatureLight"); lg.transform.SetParent(parent, false); lg.transform.position = pos;
            var lt = lg.AddComponent<Light>(); lt.type = LightType.Point; lt.color = c; lt.range = range; lt.intensity = intensity; lt.shadows = LightShadows.None;
        }

        /// <summary>섬 바깥쪽(가장자리 방향)으로 놓을 자리를 찾는다. 길·마을·진영과 떨어진 곳.</summary>
        static bool FeatureSpot(int s, float radius, float roadClear, out Vector3 p)
        {
            var o = WorldMap.Origin(s);
            return FindSpot(s, radius, roadClear, out p, q => WorldMap.InsideIsland(q, radius * 0.7f + 4f) && (q - o).magnitude > 30f, 600);
        }

        static void PondRim(Transform z, Vector3 c, float r, int s, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * 360f + Rnd(-10f, 10f);
                var p = c + Polar(a, r + Rnd(0.2f, 0.9f));
                if (i % 3 == 2) Place(z, "grass_tuft", "PondReed", p, Rnd(0.8f, 1.3f), Rnd(0, 360), Col.None, new Color(0.4f, 0.6f, 0.3f));
                else Place(z, "rocks", "PondRock", p, Rnd(0.7f, 1.3f), Rnd(0, 360), Col.Box, new Color(0.55f, 0.55f, 0.6f));
            }
        }

        static void BuildSeasonFeatures(Transform z, int s)
        {
            waterMat = WaterMat("PondFlow", true, new Vector2(13f, 13f), 0.08f, 0.6f);
            var shoreMat = Lit("PondShore_" + s, s == 3 ? new Color(0.93f, 0.96f, 1f) : new Color(0.70f, 0.64f, 0.52f), null, 0.12f);
            if (s == 0)
            {
                // 작은 연못 + 둘레 바위·갈대·벚나무
                if (FeatureSpot(s, 11f, 13f, out var c))
                {
                    var pc = new GameObject("SpringPond").transform; pc.SetParent(z, false);
                    Blob(pc, "PondShore", c, 6.6f, 1.1f, shoreMat, 0.03f);
                    Blob(pc, "PondWater", c, 5.4f, 1.1f, waterMat, 0.08f);
                    WaterBlocker(pc, c, 5.0f);
                    PondRim(z, c, 5.9f, s, 14);
                    GroundDecal(pc, "PondPetals", c, 10f, new Color(1f, 0.62f, 0.8f, 0.6f));
                    for (int i = 0; i < 3; i++)
                    {
                        var tp = c + Polar(i * 120f + Rnd(0f, 50f), Rnd(8.5f, 10f));
                        if (RoadDist(tp) > 4f) Place(z, "tree_cherry", "PondCherry", tp, Rnd(6.5f, 8f), Rnd(0, 360), Col.Trunk, TreeCol[s]);
                    }
                    LocalFx("PondPetals", pc, c + Vector3.up * 7f, Particle("PetalAlpha", texPetal, false), new Color(1f, 0.72f, 0.86f), new Color(1f, 0.9f, 0.95f),
                        0.2f, 0.36f, 8f, 14f, ParticleSystemShapeType.Box, new Vector3(16f, 1f, 16f), 0f, 0.2f, 0.05f, 1.5f);
                    Reserve(c, 11f);
                }
                // 분홍 꽃밭 세 곳
                for (int k = 0; k < 3; k++)
                {
                    if (!FeatureSpot(s, 8f, 6f, out var m2)) break;
                    var mc = new GameObject("PinkMeadow").transform; mc.SetParent(z, false);
                    GroundDecal(mc, "Meadow", m2, 8.5f, new Color(1f, 0.55f, 0.78f, 0.75f));
                    Reserve(m2, 8f);
                    for (int i = 0; i < 8; i++)
                    {
                        var fp = m2 + Polar(Rnd(0f, 360f), Mathf.Sqrt(Rnd()) * 6.5f);
                        Place(z, "flower_patch", "MeadowFlowers", fp, Rnd(1.4f, 2.4f), Rnd(0, 360), Col.None, new Color(1f, 0.7f, 0.85f), true);
                    }
                    for (int i = 0; i < 9; i++) Place(z, "bush_azalea", "MeadowAzalea", m2 + Polar(i * 40f + Rnd(0f, 30f), Rnd(1.5f, 7f)), Rnd(1.2f, 1.8f), Rnd(0, 360), Col.None, new Color(1f, 0.6f, 0.8f));
                }
            }
            else if (s == 1)
            {
                // 맑은 호수 + 바위 절벽에서 떨어지는 폭포
                if (FeatureSpot(s, 18f, 20f, out var c))
                {
                    var lc = new GameObject("SummerLake").transform; lc.SetParent(z, false);
                    float R = 9.5f;
                    var o = WorldMap.Origin(s);
                    Vector3 outw = c - o; outw.y = 0; outw.Normalize();
                    Blob(lc, "LakeShore", c, R + 1.6f, 2.4f, shoreMat, 0.03f);
                    var lakeMat = WaterMat("LakeFlow", true, new Vector2(24f, 24f), 0.12f, 0.7f);
                    Blob(lc, "LakeWater", c, R, 2.4f, lakeMat, 0.08f);
                    WaterBlocker(lc, c, R * 0.92f);
                    PondRim(z, c, R + 0.6f, s, 20);
                    // 절벽: 큰 바위 다섯 개를 호수 바깥쪽에 반원으로
                    Vector3 cliffC = c + outw * (R + 2.2f);
                    float baseYaw = Mathf.Atan2(outw.x, outw.z) * Mathf.Rad2Deg;
                    float[] off = { 0f, -24f, 24f, -46f, 46f }; float[] hh = { 9f, 7.2f, 7.2f, 5f, 5f };
                    GameObject main = null;
                    for (int i = 0; i < off.Length; i++)
                    {
                        float a = Mathf.Atan2(outw.z, outw.x) * Mathf.Rad2Deg + off[i];
                        var rp = c + Polar(a, R + 2.4f + (i == 0 ? 0.6f : 0f));
                        var g = Place(z, "rocks", "CliffRock", rp, hh[i], baseYaw + Rnd(-20f, 20f), Col.Box, new Color(0.5f, 0.52f, 0.5f), false);
                        if (i == 0) main = g;
                    }
                    var mb = GetBounds(main);
                    float top = mb.max.y * 0.9f;
                    Vector3 lip = new Vector3(cliffC.x, 0f, cliffC.z) - outw * (Mathf.Min(mb.extents.x, mb.extents.z) * 0.7f);
                    // 폭포: 길게 늘어진 물방울 입자 + 물보라
                    var fallMat = Particle("WaterfallAlpha", texSoft, false);
                    var wf = LocalFx("Waterfall", lc, lip + Vector3.up * top, fallMat, new Color(0.85f, 0.95f, 1f, 0.9f), new Color(0.6f, 0.82f, 1f, 0.8f),
                        0.7f, 1.1f, 1.15f, 160f, ParticleSystemShapeType.Box, new Vector3(2.6f, 0.2f, 0.4f), 0.2f, 0.6f, 1.25f, 0f);
                    wf.transform.rotation = Quaternion.Euler(0, baseYaw, 0);
                    var wr = wf.GetComponent<ParticleSystemRenderer>(); wr.renderMode = ParticleSystemRenderMode.Stretch; wr.velocityScale = 0.18f; wr.lengthScale = 1.5f;
                    LocalFx("WaterfallMist", lc, lip + Vector3.up * 0.4f - outw * 0.8f, Particle("MistAlpha", texSoft, false), new Color(1f, 1f, 1f, 0.55f), new Color(0.85f, 0.95f, 1f, 0.4f),
                        1.2f, 2.4f, 1.6f, 26f, ParticleSystemShapeType.Sphere, new Vector3(1.4f, 1f, 1f), 0.6f, 1.6f, -0.05f, 0.6f);
                    var foamMat = Particle("FoamAdd", texSoft, true);
                    var foam = Prim(PrimitiveType.Quad, "Foam", lc, lip + Vector3.up * 0.12f - outw * 1.2f, new Vector3(5f, 3.5f, 1f), foamMat);
                    foam.transform.rotation = Quaternion.Euler(90f, baseYaw, 0f);
                    // 무성한 여름 식물·반딧불
                    for (int i = 0; i < 18; i++)
                    {
                        var gp = c + Polar(Rnd(0f, 360f), R + Rnd(2f, 6f));
                        if ((gp - cliffC).magnitude < 6f) continue;
                        Place(z, i % 4 == 0 ? "sunflowers" : "grass_tuft", "LakePlant", gp, i % 4 == 0 ? Rnd(1.8f, 2.4f) : Rnd(1f, 1.6f), Rnd(0, 360), Col.None, new Color(0.4f, 0.7f, 0.3f));
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        float a = Mathf.Atan2(-outw.z, -outw.x) * Mathf.Rad2Deg + (i - 1.5f) * 40f;
                        var ltp = c + Polar(a, R + Rnd(6.5f, 8f)); if (RoadDist(ltp) > 4f) Place(z, "tree_summer", "LakeTree", ltp, Rnd(6.5f, 8f), Rnd(0, 360), Col.Trunk, TreeCol[s]);
                    }
                    LocalFx("LakeFireflies", lc, c + Vector3.up * 1.6f, Particle("FireflyAdd", texSoft, true), new Color(1f, 0.95f, 0.5f), new Color(0.7f, 1f, 0.5f),
                        0.18f, 0.34f, 5f, 16f, ParticleSystemShapeType.Box, new Vector3(R * 2.4f, 2f, R * 2.4f), 0f, 0.15f, 0f, 0.8f);
                    Reserve(c, R + 8f);
                }
                // 짙은 풀숲 두 곳
                for (int k = 0; k < 2; k++)
                {
                    if (!FeatureSpot(s, 7f, 6f, out var g2)) break;
                    GroundDecal(z, "LushGrass", g2, 8f, new Color(0.25f, 0.55f, 0.18f, 0.7f));
                    Reserve(g2, 7f);
                    for (int i = 0; i < 16; i++) Place(z, "grass_tuft", "LushGrass", g2 + Polar(Rnd(0f, 360f), Mathf.Sqrt(Rnd()) * 6f), Rnd(1.1f, 1.8f), Rnd(0, 360), Col.None, new Color(0.4f, 0.7f, 0.3f));
                }
            }
            else if (s == 2)
            {
                // 황금빛 정원: 낮은 산울타리 안에 금빛 화단·호박·건초·등불
                if (FeatureSpot(s, 13f, 12f, out var c))
                {
                    var gc = new GameObject("GoldenGarden").transform; gc.SetParent(z, false);
                    GroundDecal(gc, "GoldLeaves", c, 11f, new Color(1f, 0.66f, 0.2f, 0.75f));
                    var road = roadsCache[s];
                    float best = 1e9f; Vector2 near = Vector2.zero;
                    foreach (var rp in road) { float d = (rp - new Vector2(c.x, c.z)).sqrMagnitude; if (d < best) { best = d; near = rp; } }
                    float gate = Mathf.Atan2(near.y - c.z, near.x - c.x) * Mathf.Rad2Deg;
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * 30f + 15f;
                        if (Mathf.Abs(Mathf.DeltaAngle(a, gate)) < 25f) continue;   // 길 쪽은 입구
                        Place(z, "hedge", "GardenHedge", c + Polar(a, 9.5f), 1.3f, -a - 90f, Col.Box, new Color(0.35f, 0.5f, 0.2f));
                    }
                    Place(z, "persimmon_tree", "GardenPersimmon", c, 7f, Rnd(0, 360), Col.Trunk, TreeCol[s]);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * 60f + 30f;
                        var p = c + Polar(a, 5.5f);
                        if (i % 2 == 0) Place(z, "sunflowers", "GoldFlowers", p, 2f, Rnd(0, 360), Col.None, new Color(1f, 0.8f, 0.2f));
                        else Place(z, "pumpkin", "GardenPumpkin", p, 1.1f, Rnd(0, 360), Col.Box, new Color(1f, 0.55f, 0.1f));
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * 90f + 45f;
                        var p = c + Polar(a, 7.8f);
                        Place(z, "stone_lantern", "GardenLantern", p, 1.8f, FaceYawTo(p, c), Col.Box, new Color(0.7f, 0.7f, 0.7f));
                        PointLight(gc, p + Vector3.up * 1.4f, new Color(1f, 0.72f, 0.3f), 7f, 1.6f);
                    }
                    Place(z, "haystack", "GardenHay", c + Polar(gate + 150f, 7.6f), 2.1f, Rnd(0, 360), Col.Box, new Color(0.9f, 0.8f, 0.4f));
                    Place(z, "mushrooms", "GardenMush", c + Polar(gate + 200f, 6.8f), 1f, Rnd(0, 360), Col.None, new Color(0.9f, 0.3f, 0.2f));
                    Place(z, "bench", "GardenBench", c + Polar(gate + 100f, 7.4f), 1.5f, FaceYawTo(c + Polar(gate + 100f, 7.4f), c), Col.Box, new Color(0.5f, 0.35f, 0.2f));
                    PointLight(gc, c + Vector3.up * 5f, new Color(1f, 0.78f, 0.35f), 16f, 2.2f);
                    LocalFx("GoldMotes", gc, c + Vector3.up * 2f, Particle("DustAdd", texSoft, true), new Color(1f, 0.85f, 0.4f), new Color(1f, 0.7f, 0.2f),
                        0.12f, 0.26f, 5f, 18f, ParticleSystemShapeType.Box, new Vector3(16f, 3f, 16f), 0f, 0.2f, -0.02f, 0.6f);
                    LocalFx("GardenLeaves", gc, c + Vector3.up * 8f, Particle("LeafAlpha", texLeaf, false), new Color(1f, 0.6f, 0.12f), new Color(0.9f, 0.25f, 0.08f),
                        0.3f, 0.5f, 8f, 10f, ParticleSystemShapeType.Box, new Vector3(18f, 1f, 18f), 0f, 0.2f, 0.06f, 2f);
                    Reserve(c, 13f);
                }
                // 낙엽 더미
                for (int k = 0; k < 5; k++)
                {
                    if (!FeatureSpot(s, 5f, 5f, out var l2)) break;
                    GroundDecal(z, "LeafPile", l2, Rnd(4.5f, 6.5f), new Color(0.95f, 0.42f, 0.1f, 0.8f));
                    Place(z, "pumpkin", "LeafPumpkin", l2 + Polar(Rnd(0, 360), 1.5f), Rnd(0.9f, 1.3f), Rnd(0, 360), Col.Box, new Color(1f, 0.55f, 0.1f));
                    Reserve(l2, 4f);
                }
            }
            else
            {
                // 얼어붙은 연못: 반들반들한 얼음판(걸어서 건널 수 있음) + 얼음 결정 + 눈사람 + 푸른 조명
                if (FeatureSpot(s, 13f, 16f, out var c))
                {
                    var fc = new GameObject("FrozenPond").transform; fc.SetParent(z, false);
                    var iceMat = Lit("PondIce", new Color(0.78f, 0.9f, 1f), texSoft, 0.98f, new Color(0.12f, 0.2f, 0.32f));
                    Blob(fc, "PondSnow", c, 8.6f, 0.7f, shoreMat, 0.03f);
                    Blob(fc, "PondIce", c, 7.2f, 0.7f, iceMat, 0.07f);
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i / 7f * 360f + Rnd(-12f, 12f);
                        var p = c + Polar(a, Rnd(8.2f, 9.6f));
                        Place(z, "ice_crystal", "PondCrystal", p, Rnd(2.2f, 3.8f), Rnd(0, 360), Col.Box, new Color(0.6f, 0.85f, 1f));
                        if (i % 2 == 0) PointLight(fc, p + Vector3.up * 1.6f, new Color(0.45f, 0.7f, 1f), 9f, 2.2f);
                    }
                    var sp = c + Polar(Rnd(0, 360), 11f);
                    Place(z, "snowman", "PondSnowman", sp, 3f, FaceYawTo(sp, c), Col.Box, Color.white);
                    for (int i = 0; i < 4; i++)
                    { var ftp = c + Polar(i * 90f + Rnd(10f, 70f), Rnd(12f, 14f)); if (RoadDist(ftp) > 4f) Place(z, "tree_fir", "PondFir", ftp, Rnd(7f, 9f), Rnd(0, 360), Col.Trunk, TreeCol[s]); }
                    PointLight(fc, c + Vector3.up * 3f, new Color(0.55f, 0.78f, 1f), 14f, 1.8f);
                    LocalFx("IceSparkle", fc, c + Vector3.up * 0.6f, Particle("PortalStar", texStar, true), new Color(0.8f, 0.92f, 1f), new Color(0.55f, 0.8f, 1f),
                        0.15f, 0.35f, 1.6f, 14f, ParticleSystemShapeType.Box, new Vector3(12f, 0.6f, 12f), 0f, 0.1f, 0f, 0f);
                    Reserve(c, 13f);
                }
            }
        }

        // ------------------------------------------------------------------ 수집품
        /// <summary>반짝이며 떠 있는 퀘스트 수집품.</summary>
        static void MakeQuestItem(Transform parent, int s, Vector3 p, int idx)
        {
            var root = new GameObject("QuestItem_" + s + "_" + idx);
            root.transform.SetParent(parent, false);
            root.transform.position = p + Vector3.up * 0.9f;
            Color[] glow = { new Color(1f, 0.55f, 0.8f), new Color(0.9f, 1f, 0.45f), new Color(1f, 0.45f, 0.1f), new Color(0.55f, 0.9f, 1f) };
            var mat = Lit("QuestItem_" + s, glow[s], null, 0.85f, glow[s] * 1.8f);
            var t = root.transform;
            if (s == 0)
            {
                for (int i = 0; i < 5; i++)
                {
                    float a = i / 5f * Mathf.PI * 2f;
                    Prim(PrimitiveType.Sphere, "Petal", t, t.position + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.2f, new Vector3(0.28f, 0.14f, 0.28f), mat);
                }
                Prim(PrimitiveType.Sphere, "Core", t, t.position + Vector3.up * 0.04f, Vector3.one * 0.16f, Lit("QuestItemCore", new Color(1f, 0.95f, 0.6f), null, 0.8f, new Color(1f, 0.9f, 0.5f) * 1.5f));
            }
            else if (s == 1)
            {
                Prim(PrimitiveType.Capsule, "Jar", t, t.position, new Vector3(0.32f, 0.26f, 0.32f), Lit("QuestJar", new Color(0.8f, 0.95f, 0.9f, 1f), null, 0.95f, new Color(0.6f, 0.9f, 0.3f)));
                Prim(PrimitiveType.Sphere, "Light", t, t.position, Vector3.one * 0.2f, mat);
                Prim(PrimitiveType.Cylinder, "Cork", t, t.position + Vector3.up * 0.3f, new Vector3(0.14f, 0.05f, 0.14f), Lit("CampLog", new Color(0.35f, 0.22f, 0.12f), null, 0.1f));
            }
            else if (s == 2)
            {
                Prim(PrimitiveType.Sphere, "Fruit", t, t.position, new Vector3(0.5f, 0.42f, 0.5f), mat);
                Prim(PrimitiveType.Cube, "Leaf", t, t.position + Vector3.up * 0.22f, new Vector3(0.3f, 0.04f, 0.3f), Lit("QuestLeaf", new Color(0.25f, 0.5f, 0.15f), null, 0.3f));
            }
            else
            {
                var c1 = Prim(PrimitiveType.Cube, "Crystal", t, t.position, new Vector3(0.32f, 0.32f, 0.32f), mat);
                c1.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
                var c2 = Prim(PrimitiveType.Cube, "Crystal2", t, t.position, new Vector3(0.22f, 0.5f, 0.22f), mat);
                c2.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            }
            var l = new GameObject("Glow"); l.transform.SetParent(t, false);
            var lt = l.AddComponent<Light>(); lt.type = LightType.Point; lt.color = glow[s]; lt.range = 5f; lt.intensity = 2.2f; lt.shadows = LightShadows.None;
            var qi = root.AddComponent<QuestItem>();
            qi.season = s; qi.itemName = ItemNames[s];
            if (s != 0) root.SetActive(false);
        }

        // ------------------------------------------------------------------ NPC
        static Npc BuildNpc(Transform parent, string folder, string id, string dname, string title, Vector3 pos, Vector3 lookAt, float height, string[] lines, Color ph)
        {
            var root = new GameObject("NPC_" + id);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            var ca = BuildCharacter(root.transform, folder, "Model", height, NpcClipKeys);
            Transform model;
            if (ca != null)
            {
                ca.isPlayerControlled = false;
                model = ca.transform.parent;
            }
            else
            {
                var cap = Prim(PrimitiveType.Capsule, "Model", root.transform, pos + Vector3.up * height * 0.5f, new Vector3(0.6f, height * 0.5f, 0.6f), Lit("Npc_" + id, ph, null, 0.4f));
                model = cap.transform;
            }
            model.rotation = Quaternion.Euler(0, YawTo(pos, lookAt), 0);
            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, height * 0.5f, 0); col.radius = 0.4f; col.height = height;
            AddContactShadow(root.transform, 0.75f, 0.45f);
            var npc = root.AddComponent<Npc>();
            npc.id = id; npc.displayName = dname; npc.title = title; npc.model = model; npc.anim = ca; npc.idleLines = lines;
            Reserve(pos, 2.5f);
            return npc;
        }
    }
}
#endif
