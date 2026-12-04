#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FourSeasons.EditorTools
{
    /// <summary>
    /// 광장 배경: 뭉게구름 띠, 하늘에 떠 있는 섬들(풀밭 윗면 + 지층 바위 + 늘어진 뿌리·바위 고드름·빛나는 수정 + 폭포).
    /// 하늘 자체(달·행성·오로라·옅은 구름)는 FantasySky 셰이더가 그린다.
    /// </summary>
    public static partial class GameBuilder
    {
        static Texture2D texCloudAtlas, texIsletRock;
        const bool BuildIslets = false;

        // ------------------------------------------------------------------ 뭉게구름 텍스처 (4가지 모양을 2x2 한 장에)
        static float CloudField(float u, float v, List<Vector3> lobes, int seedOff)
        {
            float f = 0f;
            foreach (var l in lobes)
            {
                float dx = u - l.x, dy = (v - l.y) * 1.15f;
                float k = 1f - Mathf.Sqrt(dx * dx + dy * dy) / l.z;
                if (k > 0f) f += k * k * (1.5f - 0.5f * k);
            }
            // 콜리플라워처럼 몽글몽글한 가장자리
            float n = Noise(u * 256f + seedOff * 37f, v * 256f, 0.035f) * 0.55f + Noise(u * 256f + seedOff * 11f, v * 256f, 0.09f) * 0.3f + Noise(u * 256f, v * 256f + seedOff * 5f, 0.22f) * 0.15f;
            return f + (n - 0.5f) * 0.55f * Mathf.Clamp01(f * 1.6f + 0.15f);
        }

        static Texture2D MakeCloudAtlas()
        {
            const int T = 256, A = 2;
            var tiles = new List<Vector3>[A * A];
            for (int t = 0; t < A * A; t++)
            {
                var rnd = new System.Random(100 + t * 17);
                var lobes = new List<Vector3>();
                int n = 10 + t * 2;
                float peak = 0.4f + 0.2f * (float)rnd.NextDouble();
                for (int i = 0; i < n; i++)
                {
                    float u = 0.14f + (float)rnd.NextDouble() * 0.72f;
                    float hump = Mathf.Clamp01(1f - Mathf.Abs(u - peak) * 1.7f);
                    float r = 0.07f + 0.12f * hump + (float)rnd.NextDouble() * 0.05f;
                    float v = 0.2f + 0.2f * hump + (float)rnd.NextDouble() * 0.08f + (i % 3 == 0 ? 0.08f : 0f);
                    lobes.Add(new Vector3(u, v, r));
                }
                tiles[t] = lobes;
            }
            return SavePng("fx_cloudatlas", T * A, T * A, (x, y) =>
            {
                int tx = x / T, ty = y / T;
                // 유니티 시트는 왼쪽 위 칸부터 번호가 붙는다: 위쪽 줄(ty=1)이 0,1번
                int idx = (A - 1 - ty) * A + tx;
                float u = (x % T + 0.5f) / T, v = (y % T + 0.5f) / T;
                var lobes = tiles[idx];
                float f = CloudField(u, v, lobes, idx);
                // 빛은 왼쪽 위에서: 빛 쪽으로 밀도가 늘어나면 그늘, 줄어들면 밝은 가장자리
                float fl = CloudField(u - 0.025f, v + 0.04f, lobes, idx);
                float a = Step(0.16f, 0.5f, f);
                float baseV = 0.1f + (Noise(x, y, 0.06f) - 0.5f) * 0.08f;
                a *= Step(baseV - 0.03f, baseV + 0.16f, v);
                float lit = Mathf.Clamp01(0.62f - (fl - f) * 3.2f);
                lit *= Mathf.Lerp(0.72f, 1f, Mathf.Clamp01(v * 1.8f));
                Color shade = new Color(0.58f, 0.56f, 0.80f), light = new Color(1f, 0.97f, 0.93f);
                Color c = Color.Lerp(shade, light, lit);
                c = Color.Lerp(c, new Color(0.98f, 0.78f, 0.80f), Mathf.Clamp01(1f - v / 0.34f) * 0.3f);
                return new Color(c.r, c.g, c.b, a);
            }, true, TextureWrapMode.Clamp, 512);
        }

        static ParticleSystem CloudBank(string name, Transform parent, Vector3 center, float radius, float thick, int count, Vector2 size, ParticleSystemShapeType shape, Vector3 boxScale, float alpha, float rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var mn = ps.main;
            mn.loop = false; mn.duration = 1f; mn.playOnAwake = true;
            mn.startLifetime = 1000000f; mn.startSpeed = 0f;
            mn.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            mn.startRotation = new ParticleSystem.MinMaxCurve(-rot * Mathf.Deg2Rad, rot * Mathf.Deg2Rad);
            mn.startColor = new ParticleSystem.MinMaxGradient(new Color(0.9f, 0.88f, 1f, alpha), new Color(1f, 0.94f, 0.94f, alpha));
            mn.maxParticles = count + 4;
            mn.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape; sh.shapeType = shape;
            if (shape == ParticleSystemShapeType.Donut) { sh.radius = radius; sh.donutRadius = thick; sh.radiusThickness = 1f; sh.rotation = new Vector3(-90f, 0f, 0f); }
            else { sh.scale = boxScale; }
            var ts = ps.textureSheetAnimation;
            ts.enabled = true; ts.mode = ParticleSystemAnimationMode.Grid; ts.numTilesX = 2; ts.numTilesY = 2;
            ts.animation = ParticleSystemAnimationType.WholeSheet;
            ts.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            ts.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.99f);
            ts.cycleCount = 1;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (texCloudAtlas == null) texCloudAtlas = MakeCloudAtlas();
            r.sharedMaterial = CloudMat("CloudPuffMat", texCloudAtlas, 1.0f);
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        static Material CloudMat(string name, Texture2D tex, float brightness)
        {
            string path = $"{MatDir}/{name}.mat";
            var sh = Shader.Find("FourSeasons/CloudPuff");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Brightness", brightness);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ 하늘섬 바위 텍스처
        /// <summary>위: 이끼가 흘러내린 가장자리 → 흙 → 지층이 보이는 보랏빛 바위. 가로로 이어 붙어도 이음매가 없다.</summary>
        static Texture2D MakeIsletRock()
        {
            const int W = 256, H = 256;
            System.Func<float, float, float, float> pn = (x, y, s) =>
            {
                float a = Noise(x, y, s), b = Noise(x - W, y, s);
                return Mathf.Lerp(a, b, x / W);
            };
            return SavePng("islet_rock", W, H, (x, y) =>
            {
                float t = 1f - (y + 0.5f) / H;                   // 0 위 ~ 1 아래
                float n1 = pn(x, y, 0.05f), n2 = pn(x, y, 0.16f), n3 = pn(x, y, 0.5f);
                float mossEdge = 0.07f + 0.12f * pn(x, 0f, 0.07f) + 0.05f * n2;
                float soilEdge = mossEdge + 0.05f + 0.03f * n1;
                Color moss = Color.Lerp(new Color(0.26f, 0.44f, 0.16f), new Color(0.42f, 0.60f, 0.24f), n2);
                Color soil = Color.Lerp(new Color(0.36f, 0.26f, 0.18f), new Color(0.48f, 0.35f, 0.24f), n1);
                float strata = Mathf.Sin(t * 70f + n1 * 7f) * 0.5f + 0.5f;
                float crack = Mathf.Abs(pn(x * 0.5f, y * 2.2f, 0.12f) - 0.5f) * 2f;
                Color stone = Color.Lerp(new Color(0.50f, 0.45f, 0.58f), new Color(0.70f, 0.63f, 0.74f), strata * 0.5f + n3 * 0.35f);
                stone *= 1f - Mathf.Clamp01(0.25f - crack) * 0.7f;
                stone *= 1f - t * 0.22f;
                Color c = stone;
                c = Color.Lerp(c, soil, 1f - Step(mossEdge, soilEdge + 0.02f, t));
                c = Color.Lerp(c, moss, 1f - Step(mossEdge - 0.02f, mossEdge + 0.01f, t));
                return new Color(c.r, c.g, c.b, 1f);
            }, true, TextureWrapMode.Repeat, 256);
        }

        // ------------------------------------------------------------------ 하늘섬 메시
        const int IsletN = 56, IsletM = 16;
        static float IsletProfileR(float t) { return Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(t, 1.45f)), 0.82f); }
        static float IsletDepth(float R) { return R * 1.45f; }
        static float IsletWob(float a, int sd) { return 1f + 0.07f * Mathf.Sin(a * 3f + sd) + 0.045f * Mathf.Sin(a * 5f + sd * 2f) + 0.02f * Mathf.Sin(a * 9f + sd * 3f); }

        /// <summary>위로 약간 볼록한 풀밭 윗면.</summary>
        static Mesh IsletTopMesh(string name, float R, int sd)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            v.Add(new Vector3(0, R * 0.06f, 0)); uv.Add(new Vector2(0.5f, 0.5f));
            const int rings = 6;
            for (int r = 1; r <= rings; r++)
            {
                float k = r / (float)rings;
                for (int j = 0; j < IsletN; j++)
                {
                    float a = j / (float)IsletN * Mathf.PI * 2f;
                    float rr = R * k * IsletWob(a, sd);
                    v.Add(new Vector3(Mathf.Cos(a) * rr, R * 0.06f * (1f - k * k) + (k > 0.5f ? Mathf.PerlinNoise(j * 0.4f, r + sd) * R * 0.02f : 0f), Mathf.Sin(a) * rr));
                    uv.Add(new Vector2(v[v.Count - 1].x / (R * 1.4f) + 0.5f, v[v.Count - 1].z / (R * 1.4f) + 0.5f));
                }
            }
            for (int j = 0; j < IsletN; j++) { tri.Add(0); tri.Add(1 + (j + 1) % IsletN); tri.Add(1 + j); }
            for (int r = 1; r < rings; r++)
            {
                int a0 = 1 + (r - 1) * IsletN, b0 = 1 + r * IsletN;
                for (int j = 0; j < IsletN; j++)
                {
                    int j1 = (j + 1) % IsletN;
                    tri.Add(a0 + j); tri.Add(b0 + j1); tri.Add(b0 + j);
                    tri.Add(a0 + j); tri.Add(a0 + j1); tri.Add(b0 + j1);
                }
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
            if (mesh.normals[1].y < 0f) { for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; } mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); }
            mesh.RecalculateBounds();
            return SaveMesh(mesh, name);
        }

        /// <summary>아래로 좁아지는 울퉁불퉁한 지층 바위. 층층이 튀어나온 턱과 거친 표면.</summary>
        static Mesh IsletRockMesh(string name, float R, int sd)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float D = IsletDepth(R);
            for (int i = 0; i < IsletM; i++)
            {
                float t = i / (float)(IsletM - 1);
                float baseR = IsletProfileR(t);
                float ledge = 1f + 0.07f * Mathf.Sin(t * 19f + sd);
                for (int j = 0; j <= IsletN; j++)
                {
                    float a = (j % IsletN) / (float)IsletN * Mathf.PI * 2f;
                    float crag = (Mathf.PerlinNoise((j % IsletN) * 0.5f + sd * 3f, i * 0.9f) - 0.5f) * 2f;
                    float fine = (Mathf.PerlinNoise((j % IsletN) * 1.7f + sd, i * 2.3f) - 0.5f) * 2f;
                    float amp = Mathf.Lerp(0.04f, 0.2f, Mathf.Clamp01(t * 2.2f)) * (1f - t * 0.5f);
                    float rr = R * baseR * ledge * IsletWob(a, sd) * (1f + crag * amp + fine * 0.035f);
                    float y = -D * t * (0.95f + 0.1f * (Mathf.PerlinNoise((j % IsletN) * 0.3f, i * 0.6f + sd) - 0.5f));
                    v.Add(new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr));
                    uv.Add(new Vector2(j / (float)IsletN * 3f, 1f - t));
                }
            }
            for (int i = 0; i < IsletM - 1; i++)
                for (int j = 0; j < IsletN; j++)
                {
                    int a = i * (IsletN + 1) + j, b = a + IsletN + 1;
                    tri.Add(a); tri.Add(b); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
            int probe = (IsletN + 1) * 3 + 3;
            if (Vector3.Dot(mesh.normals[probe], new Vector3(v[probe].x, 0, v[probe].z).normalized) < 0f)
            { for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; } mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); }
            mesh.RecalculateBounds();
            return SaveMesh(mesh, name);
        }

        /// <summary>아래로 뾰족한 원뿔(바위 고드름, 수정, 늘어진 뿌리). 위쪽 끝이 원점, 끝이 아래.</summary>
        static Mesh SpikeMesh(string name, float radius, float height, int sides, float bend, int sd)
        {
            var v = new List<Vector3>(); var tri = new List<int>();
            const int segs = 4;
            for (int s = 0; s <= segs; s++)
            {
                float t = s / (float)segs;
                float r = radius * (1f - t * 0.97f) * (1f + 0.15f * Mathf.Sin(t * 9f + sd));
                var c = new Vector3(bend * t * t * height, -height * t, 0f);
                for (int k = 0; k < sides; k++)
                {
                    float a = k / (float)sides * Mathf.PI * 2f + sd;
                    v.Add(c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                }
            }
            for (int s = 0; s < segs; s++)
                for (int k = 0; k < sides; k++)
                {
                    int a = s * sides + k, b = a + sides, a1 = s * sides + (k + 1) % sides, b1 = (s + 1) * sides + (k + 1) % sides;
                    tri.AddRange(new[] { a, a1, b, a1, b1, b });
                }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
            if (Vector3.Dot(mesh.normals[0], new Vector3(v[0].x, 0, v[0].z).normalized) < 0f)
            { for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; } mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); }
            mesh.RecalculateBounds();
            return SaveMesh(mesh, name);
        }

        static void AddSpike(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, float yaw)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void BuildPlazaBackdrop(Transform env)
        {
            var root = new GameObject("PlazaBackdrop").transform;
            root.SetParent(env, false);

            // 구름: 낮은 띠는 수평선의 구름바다, 높은 띠는 하늘에 흩어진 뭉게구름
            CloudBank("HorizonClouds", root, new Vector3(0f, 12f, 0f), 330f, 14f, 46, new Vector2(110f, 230f), ParticleSystemShapeType.Donut, Vector3.one, 0.95f, 4f);
            CloudBank("HorizonClouds2", root, new Vector3(0f, 26f, 0f), 400f, 28f, 30, new Vector2(120f, 240f), ParticleSystemShapeType.Donut, Vector3.one, 0.85f, 4f);
            CloudBank("SkyClouds", root, new Vector3(0f, 78f, 0f), 340f, 52f, 18, new Vector2(100f, 190f), ParticleSystemShapeType.Donut, Vector3.one, 0.7f, 6f);
            CloudBank("FarClouds", root, new Vector3(0f, 130f, 0f), 300f, 70f, 10, new Vector2(120f, 210f), ParticleSystemShapeType.Donut, Vector3.one, 0.55f, 6f);

            if (!BuildIslets) { Debug.Log("[FourSeasons] plaza backdrop: clouds only"); return; }
            string[][] props =
            {
                new[] { "tree_cherry", "tree_cherry", "lamppost" },
                new[] { "windmill", "tree_summer" },
                new[] { "tree_maple", "tree_maple", "pumpkin" },
                new[] { "tree_fir", "ice_crystal", "snowman" },
                new[] { "house_tower", "tree_summer" },
                new[] { "stone_pagoda", "tree_cherry" },
                new[] { "gazebo", "tree_maple" },
                new[] { "ice_crystal", "tree_fir", "ice_crystal" },
                new[] { "tree_summer", "mossy_log", "tree_summer" },
                new[] { "windmill", "tree_cherry" },
                new[] { "stone_lantern", "tree_maple", "stone_lantern" },
                new[] { "tree_fir", "tree_fir" },
            };
            float[] ang = { 20f, 52f, 86f, 118f, 150f, 188f, 222f, 252f, 284f, 314f, 340f, 5f };
            float[] dist = { 215f, 270f, 190f, 300f, 235f, 205f, 280f, 225f, 195f, 290f, 250f, 330f };
            float[] hgt = { 46f, 70f, 40f, 60f, 82f, 44f, 62f, 38f, 72f, 50f, 88f, 64f };
            float[] rad = { 20f, 28f, 15f, 26f, 32f, 18f, 23f, 17f, 21f, 24f, 19f, 30f };
            if (texIsletRock == null) texIsletRock = MakeIsletRock();
            var grassMat = Lit("IsletGrass2", new Color(0.40f, 0.60f, 0.24f), null, 0.1f);
            var rockMat = Lit("IsletRock2", Color.white, texIsletRock, 0.06f);
            var vineMat = Lit("IsletVine", new Color(0.22f, 0.36f, 0.14f), null, 0.05f);
            var crystalMat = Lit("IsletCrystal", new Color(0.55f, 0.82f, 1f), null, 0.7f, new Color(0.25f, 0.65f, 1f) * 1.6f);
            var sparkMat = Particle("DustAdd", texSoft, true);
            seed = 4242;
            for (int i = 0; i < props.Length; i++)
            {
                var c = Polar(ang[i], dist[i]); c.y = hgt[i];
                var isle = new GameObject("Islet_" + i).transform;
                isle.SetParent(root, false);
                isle.position = c;
                float R = rad[i], D = IsletDepth(R);
                var topGo = new GameObject("Top"); topGo.transform.SetParent(isle, false);
                topGo.AddComponent<MeshFilter>().sharedMesh = IsletTopMesh("islet_top_" + i, R, i + 1);
                topGo.AddComponent<MeshRenderer>().sharedMaterial = grassMat;
                var bodyGo = new GameObject("Rock"); bodyGo.transform.SetParent(isle, false);
                bodyGo.AddComponent<MeshFilter>().sharedMesh = IsletRockMesh("islet_rock_" + i, R, i + 1);
                bodyGo.AddComponent<MeshRenderer>().sharedMaterial = rockMat;

                // 아래쪽 뾰족한 바위, 빛나는 수정, 가장자리에서 늘어진 뿌리
                for (int k = 0; k < 7; k++)
                {
                    float a = k / 7f * 360f + Rnd(-20f, 20f);
                    float t = Rnd(0.30f, 0.62f);
                    float rr = R * IsletProfileR(t) * 0.78f;
                    var p = c + Polar(a, rr) + Vector3.down * (D * t * 0.9f);
                    AddSpike(isle, "RockSpike" + k, SpikeMesh("islet_spike_" + i + "_" + k, R * Rnd(0.05f, 0.09f), R * Rnd(0.22f, 0.5f), 7, Rnd(-0.1f, 0.1f), k + i), rockMat, p, a);
                }
                for (int k = 0; k < 3; k++)
                {
                    float a = k * 120f + Rnd(0f, 60f);
                    var p = c + Polar(a, R * Rnd(0.05f, 0.2f)) + Vector3.down * (D * Rnd(0.86f, 0.97f));
                    AddSpike(isle, "Crystal" + k, SpikeMesh("islet_crystal_" + i + "_" + k, R * 0.055f, R * Rnd(0.25f, 0.42f), 6, 0f, k), crystalMat, p, a);
                }
                for (int k = 0; k < 9; k++)
                {
                    float a = k / 9f * 360f + Rnd(-12f, 12f);
                    var p = c + Polar(a, R * 0.97f * IsletWob(a * Mathf.Deg2Rad, i + 1)) + Vector3.down * (R * 0.04f);
                    AddSpike(isle, "Root" + k, SpikeMesh("islet_root_" + i + "_" + k, R * 0.012f, R * Rnd(0.35f, 0.8f), 4, Rnd(-0.3f, 0.3f), k), vineMat, p, a);
                }

                // 윗면 소품
                for (int k = 0; k < props[i].Length; k++)
                {
                    float a = k * 2.4f + i;
                    float rr = k == 0 ? R * 0.16f : R * Rnd(0.35f, 0.6f);
                    var p = c + new Vector3(Mathf.Cos(a) * rr, R * 0.06f * (1f - (rr / R) * (rr / R)), Mathf.Sin(a) * rr);
                    string m = props[i][k];
                    float h = m.StartsWith("tree") ? Rnd(0.85f, 1.1f) * R : (m == "windmill" || m == "house_tower" || m == "stone_pagoda" || m == "gazebo") ? R * 0.95f : (m == "ice_crystal" ? R * 0.5f : R * 0.3f);
                    var pr = Place(isle, m, m + "_" + k, p, h, Rnd(0f, 360f), Col.None, new Color(0.5f, 0.6f, 0.4f));
                    foreach (var col in pr.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                }
                for (int k = 0; k < 8; k++)
                {
                    float a = Rnd(0f, 360f) * Mathf.Deg2Rad;
                    float rr = R * Rnd(0.6f, 0.92f);
                    var p = c + new Vector3(Mathf.Cos(a) * rr, R * 0.06f * (1f - (rr / R) * (rr / R)), Mathf.Sin(a) * rr);
                    string m = k % 4 == 3 ? "rocks" : (k % 4 == 1 ? "flower_patch" : "grass_tuft");
                    var pr = Place(isle, m, m + "_edge" + k, p, R * (m == "rocks" ? 0.12f : 0.1f), Rnd(0f, 360f), Col.None, new Color(0.4f, 0.6f, 0.3f));
                    foreach (var col in pr.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                }

                // 폭포: 몇몇 섬의 가장자리에서 아래로 떨어진다
                if (i % 3 == 0)
                {
                    float wa = Rnd(0f, 360f);
                    var lip = c + Polar(wa, R * 0.93f) + Vector3.up * (R * 0.02f);
                    var fallMat = Particle("WaterfallAlpha", texSoft, false);
                    var wf = LocalFx("IsletFall", isle, lip, fallMat, new Color(0.85f, 0.95f, 1f, 0.8f), new Color(0.65f, 0.85f, 1f, 0.7f),
                        R * 0.05f, R * 0.08f, 2.4f, 90f, ParticleSystemShapeType.Box, new Vector3(R * 0.12f, 0.2f, 0.4f), 0.2f, 0.5f, 0.9f, 0f);
                    wf.transform.rotation = Quaternion.Euler(0, wa, 0);
                    var wr = wf.GetComponent<ParticleSystemRenderer>(); wr.renderMode = ParticleSystemRenderMode.Stretch; wr.velocityScale = 0.12f; wr.lengthScale = 2.2f;
                }

                // 아래쪽을 감싸는 구름 자락 + 반짝이는 가루
                CloudBank("IsletClouds", isle, c + Vector3.down * (D * 0.85f), 0f, 0f, 5, new Vector2(R * 1.6f, R * 2.8f), ParticleSystemShapeType.Box, new Vector3(R * 1.8f, 2f, R * 1.8f), 0.85f, 5f);
                LocalFx("IsletSparkle", isle, c + Vector3.up * 3f, sparkMat, new Color(1f, 0.9f, 0.6f, 0.7f), new Color(0.8f, 0.85f, 1f, 0.7f),
                    0.35f, 0.9f, 6f, 5f, ParticleSystemShapeType.Box, new Vector3(R * 2f, 6f, R * 2f), 0.05f, 0.3f, -0.01f, 0.6f);
                var bob = isle.gameObject.AddComponent<FloatBob>();
                bob.amplitude = 0.8f + (i % 4) * 0.4f; bob.speed = 0.25f + (i % 3) * 0.08f; bob.phase = i * 1.3f; bob.spin = (i % 2 == 0 ? 1f : -1f) * 1.2f;
            }
            Debug.Log("[FourSeasons] plaza backdrop: " + props.Length + " sky islands");
        }
    }
}
#endif
