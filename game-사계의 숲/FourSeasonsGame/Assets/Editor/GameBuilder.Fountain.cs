using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace FourSeasons.EditorTools
{
    public static partial class GameBuilder
    {
        // =====================================================================================
        // 별빛 분수대 (참고 이미지 기준)
        //  - 낮고 넓은 원형 석조 수조(둥근 여러 단 받침) + 가장자리 푸른 발광 보석·금 띠·별 장식 기둥
        //  - 가운데: 아래가 넓고 위가 가는 석조 기둥(아치 장식 4면) + 커다란 푸른/보라 마법 보석(금 틀)
        //    + 길고 가는 첨탑과 별
        //  - 보석을 중심으로 서로 다른 각도로 교차하며 도는 가늘고 섬세한 금빛 타원 궤도 + 궤도 위의 작은 별
        //  - 양옆에 수정이 솟은 작은 분수대, 수조 둘레에 화단
        //  기둥·보석·받침·궤도·별은 모두 실제 3D 메시(직접 생성)이고, 파티클은 물줄기와 반짝임에만 보조로 쓴다.
        // =====================================================================================

        // ---- 메시 도우미 -------------------------------------------------------------------
        static void FixWinding(List<Vector3> v, List<Vector3> n, List<int> t)
        {
            for (int i = 0; i < t.Count; i += 3)
            {
                var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                var g = Vector3.Cross(b - a, c - a);
                var nn = n[t[i]] + n[t[i + 1]] + n[t[i + 2]];
                if (Vector3.Dot(g, nn) < 0f) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
            }
        }

        /// <summary>단면(반지름, 높이) 점을 따라 한 바퀴 돌려 만든 회전체. 단마다 모서리가 살아 있게 선분별로 정점을 따로 둔다.</summary>
        static Mesh Lathe(string name, List<Vector2> pts, int segs)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            float acc = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 p0 = pts[i], p1 = pts[i + 1];
                float dr = p1.x - p0.x, dy = p1.y - p0.y, len = Mathf.Sqrt(dr * dr + dy * dy);
                if (len < 1e-5f) continue;
                var nr = new Vector2(dy, -dr) / len;
                int b = v.Count;
                for (int k = 0; k <= segs; k++)
                {
                    float a = k / (float)segs * Mathf.PI * 2f, cx = Mathf.Cos(a), sz = Mathf.Sin(a);
                    v.Add(new Vector3(p0.x * cx, p0.y, p0.x * sz)); n.Add(new Vector3(nr.x * cx, nr.y, nr.x * sz)); uv.Add(new Vector2(k / (float)segs, acc));
                    v.Add(new Vector3(p1.x * cx, p1.y, p1.x * sz)); n.Add(new Vector3(nr.x * cx, nr.y, nr.x * sz)); uv.Add(new Vector2(k / (float)segs, acc + len));
                }
                for (int k = 0; k < segs; k++)
                {
                    int a0 = b + k * 2, b0 = a0 + 1, c0 = a0 + 2, d0 = a0 + 3;
                    t.AddRange(new[] { a0, b0, c0, c0, b0, d0 });
                }
                acc += len;
            }
            FixWinding(v, n, t);
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds();
            return SaveMesh(m, name);
        }

        /// <summary>삼각형 목록(각면 평평하게)으로 만든 메시. 중심에서 바깥쪽이 앞면이 되도록 맞춘다(볼록·별 모양용).</summary>
        static Mesh Faceted(string name, List<Vector3[]> tris)
        {
            Vector3 c = Vector3.zero; int cnt = 0;
            foreach (var tr in tris) { c += tr[0] + tr[1] + tr[2]; cnt += 3; }
            c /= Mathf.Max(1, cnt);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            foreach (var tr in tris)
            {
                var a = tr[0]; var b = tr[1]; var d = tr[2];
                var g = Vector3.Cross(b - a, d - a);
                if (g.sqrMagnitude < 1e-12f) continue;
                if (Vector3.Dot(g, (a + b + d) / 3f - c) < 0f) { var tmp = b; b = d; d = tmp; g = -g; }
                g.Normalize();
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(d); n.Add(g); n.Add(g); n.Add(g);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
            return SaveMesh(m, name);
        }

        /// <summary>경로를 따라가는 가는 관(궤도·금 테두리·아치 틀).</summary>
        static Mesh Tube(string name, List<Vector3> path, bool closed, float radius, int sides)
        {
            int P = path.Count;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i < P; i++)
            {
                Vector3 tan = closed ? (path[(i + 1) % P] - path[(i + P - 1) % P]) : (path[Mathf.Min(P - 1, i + 1)] - path[Mathf.Max(0, i - 1)]);
                tan.Normalize();
                Vector3 nn = i == 0 ? Vector3.Cross(tan, Mathf.Abs(tan.y) < 0.9f ? Vector3.up : Vector3.right).normalized : (prevN - tan * Vector3.Dot(prevN, tan)).normalized;
                prevN = nn;
                Vector3 bb = Vector3.Cross(tan, nn);
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 off = nn * Mathf.Cos(a) + bb * Mathf.Sin(a);
                    v.Add(path[i] + off * radius); n.Add(off);
                }
            }
            int rows = closed ? P : P - 1;
            for (int i = 0; i < rows; i++)
            {
                int i2 = (i + 1) % P;
                for (int s = 0; s < sides; s++)
                {
                    int s2 = (s + 1) % sides;
                    int a = i * sides + s, b = i2 * sides + s, c = i2 * sides + s2, d = i * sides + s2;
                    t.AddRange(new[] { a, b, c, a, c, d });
                }
            }
            FixWinding(v, n, t);
            var m = new Mesh { name = name };
            m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
            return SaveMesh(m, name);
        }

        /// <summary>타원 궤도: x축 반지름 a, z축 반지름 b인 XZ 평면 타원의 점들.</summary>
        static List<Vector3> EllipsePath(float a, float b, int n)
        {
            var p = new List<Vector3>();
            for (int i = 0; i < n; i++) { float th = i / (float)n * Mathf.PI * 2f; p.Add(new Vector3(Mathf.Cos(th) * a, 0, Mathf.Sin(th) * b)); }
            return p;
        }

        /// <summary>6방향으로 뾰족한 반짝이 별(어느 쪽에서 봐도 별로 보인다).</summary>
        static Mesh SparkleMesh(string name, float R, float waist)
        {
            var tris = new List<Vector3[]>();
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                Vector3 u = Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 s1 = Vector3.Cross(d, u).normalized, s2 = Vector3.Cross(d, s1).normalized;
                float len = (d == Vector3.up || d == Vector3.down) ? R * 1.0f : R * 0.72f;
                Vector3 tip = d * len;
                Vector3[] ring = { s1 * waist, s2 * waist, -s1 * waist, -s2 * waist };
                for (int i = 0; i < 4; i++) tris.Add(new[] { tip, ring[i] + d * waist * 0.3f, ring[(i + 1) % 4] + d * waist * 0.3f });
            }
            return Faceted(name, tris);
        }

        /// <summary>마법 보석: 윗면이 뾰족한 다각 보석(8각).</summary>
        static Mesh GemMesh(string name, float r, float hTop, float hBottom)
        {
            int n = 8; var tris = new List<Vector3[]>();
            Vector3 top = new Vector3(0, hTop, 0), bot = new Vector3(0, -hBottom, 0);
            var g = new Vector3[n]; var cr = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f + Mathf.PI / n;
                g[i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                cr[i] = new Vector3(Mathf.Cos(a) * r * 0.55f, hTop * 0.55f, Mathf.Sin(a) * r * 0.55f);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(new[] { bot, g[i], g[j] });
                tris.Add(new[] { g[i], g[j], cr[j] }); tris.Add(new[] { g[i], cr[j], cr[i] });
                tris.Add(new[] { cr[i], cr[j], top });
            }
            return Faceted(name, tris);
        }

        /// <summary>수정 기둥: 6각 뾰족 수정.</summary>
        static Mesh CrystalMesh(string name, float r, float h)
        {
            int n = 6; var tris = new List<Vector3[]>();
            var b = new Vector3[n]; var m1 = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                b[i] = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                m1[i] = new Vector3(Mathf.Cos(a) * r * 0.9f, h * 0.72f, Mathf.Sin(a) * r * 0.9f);
            }
            Vector3 tip = new Vector3(0, h, 0), cen = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(new[] { b[i], b[j], m1[j] }); tris.Add(new[] { b[i], m1[j], m1[i] });
                tris.Add(new[] { m1[i], m1[j], tip });
                tris.Add(new[] { cen - Vector3.up * 0.02f, b[i], b[j] });
            }
            return Faceted(name, tris);
        }

        /// <summary>아치(윗부분이 둥근 문 모양) 평면: 앞면은 +Z 쪽.</summary>
        static List<Vector3> ArchOutline(float halfW, float legH, int arcN)
        {
            var p = new List<Vector3> { new Vector3(-halfW, 0, 0) };
            p.Add(new Vector3(-halfW, legH, 0));
            for (int i = 1; i < arcN; i++) { float a = Mathf.PI - i / (float)arcN * Mathf.PI; p.Add(new Vector3(Mathf.Cos(a) * halfW, legH + Mathf.Sin(a) * halfW, 0)); }
            p.Add(new Vector3(halfW, legH, 0));
            p.Add(new Vector3(halfW, 0, 0));
            return p;
        }

        static Mesh ArchPanel(string name, float halfW, float legH)
        {
            var ol = ArchOutline(halfW, legH, 10);
            var tris = new List<Vector3[]>();
            var c = new Vector3(0, legH * 0.6f, 0);
            for (int i = 0; i < ol.Count; i++) tris.Add(new[] { c + Vector3.forward * 0.0f, ol[i], ol[(i + 1) % ol.Count] });
            // 평면이라 Faceted의 바깥 판정이 안 맞으므로 앞면(+Z)을 직접 맞춘다
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            foreach (var tr in tris)
            {
                var a = tr[0]; var b = tr[1]; var d = tr[2];
                if (Vector3.Cross(b - a, d - a).z > 0f) { var tmp = b; b = d; d = tmp; }   // Unity 앞면은 시계 방향
                int i0 = v.Count; v.Add(a); v.Add(b); v.Add(d); n.Add(-Vector3.forward); n.Add(-Vector3.forward); n.Add(-Vector3.forward);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);
            }
            var m = new Mesh { name = name }; m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0); m.RecalculateBounds();
            return SaveMesh(m, name);
        }

        static GameObject MeshObj(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3? scale = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot;
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static List<Vector2> P2(params float[] f) { var l = new List<Vector2>(); for (int i = 0; i + 1 < f.Length; i += 2) l.Add(new Vector2(f[i], f[i + 1])); return l; }

        // ---- 분수대 ----------------------------------------------------------------------
        static ArmillarySphere BuildFountain(Transform env)
        {
            var root = new GameObject("StarFountain").transform;
            root.SetParent(env, false);
            const float y0 = 0.02f;
            root.position = new Vector3(0, y0, 0);
            Vector3 W(Vector3 local) { return local + Vector3.up * y0; }

            var stone = Lit("FtStone", new Color(0.92f, 0.87f, 0.78f), null, 0.3f);
            var stoneWarm = Lit("FtStoneWarm", new Color(0.95f, 0.90f, 0.80f), null, 0.3f);
            var gold = Lit("FtGold", new Color(0.93f, 0.78f, 0.50f), null, 0.8f, new Color(1f, 0.75f, 0.35f) * 0.25f);
            var goldGlow = Lit("FtOrbitGold", new Color(1f, 0.88f, 0.55f), null, 0.5f, new Color(1f, 0.82f, 0.4f) * 3.0f);
            var starGlow = Lit("FtStarGlow", new Color(1f, 0.92f, 0.65f), null, 0.5f, new Color(1f, 0.88f, 0.5f) * 3.5f);
            var gemMat = Lit("FtGem", new Color(0.62f, 0.62f, 1f), null, 0.95f, new Color(0.55f, 0.6f, 1.6f) * 1.6f);
            var gemSmall = Lit("FtGemSmall", new Color(0.55f, 0.85f, 1f), null, 0.9f, new Color(0.4f, 0.9f, 1.4f) * 1.6f);
            var crystal = Lit("FtCrystal", new Color(0.6f, 0.9f, 1f), null, 0.95f, new Color(0.3f, 0.85f, 1.3f) * 1.4f);
            var archGlow = Lit("FtArchGlow", new Color(0.55f, 0.75f, 1f), null, 0.6f, new Color(0.5f, 0.7f, 1.5f) * 1.2f);

            // ---- 받침과 수조: 둥근 단을 겹친 하나의 회전체
            var basin = Lathe("FtBasin", P2(
                6.6f, 0f, 6.6f, 0.16f, 6.5f, 0.24f, 6.3f, 0.24f, 6.3f, 0.34f, 6.15f, 0.42f, 5.95f, 0.42f,
                5.9f, 0.5f, 5.78f, 1.0f, 5.86f, 1.08f, 5.9f, 1.18f, 5.8f, 1.26f, 5.52f, 1.28f, 5.38f, 1.2f,
                5.3f, 1.08f, 5.22f, 0.55f, 3.5f, 0.5f), 72);
            MeshObj(root, "FtBasin", basin, stone, Vector3.zero, Quaternion.identity);
            // 금 띠 · 수조 둘레의 푸른 발광 보석
            MeshObj(root, "FtBandOuter", Tube("FtBandOuter", EllipsePath(5.82f, 5.82f, 96), true, 0.045f, 6), gold, new Vector3(0, 0.78f, 0), Quaternion.identity);
            MeshObj(root, "FtBandLip", Tube("FtBandLip", EllipsePath(5.64f, 5.64f, 96), true, 0.04f, 6), gold, new Vector3(0, 1.29f, 0), Quaternion.identity);
            MeshObj(root, "FtBandStep", Tube("FtBandStep", EllipsePath(6.34f, 6.34f, 96), true, 0.035f, 6), gold, new Vector3(0, 0.36f, 0), Quaternion.identity);
            var lens = GemMesh("FtLens", 0.14f, 0.2f, 0.12f);
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f;
                MeshObj(root, "FtRimGem", lens, gemSmall, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 5.86f + Vector3.up * 0.78f, Quaternion.identity, new Vector3(1f, 1.4f, 1f));
            }

            // ---- 수면
            var waterMat = WaterMat("FtWater", true, new Vector2(9f, 9f), 0.25f, 0.5f);
            waterMat.SetColor("_ShallowColor", new Color(0.55f, 0.88f, 0.98f, 1f));
            waterMat.SetColor("_DeepColor", new Color(0.2f, 0.62f, 0.9f, 1f));
            var water = Prim(PrimitiveType.Quad, "FtWaterSurface", root, W(new Vector3(0, 0.86f, 0)), new Vector3(11.6f, 11.6f, 1f), waterMat);
            water.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            { var wr = water.GetComponent<Renderer>(); wr.shadowCastingMode = ShadowCastingMode.Off; wr.receiveShadows = false; }

            var dropMat = Particle("FtDrop", texSoft, true);
            var starMat = Particle("FtSpark", texStar, true);
            var glowMat = Particle("FtSplash", texSoft, true);

            // ---- 수조 가장자리 별 장식 기둥 6개
            var sparkleSmall = SparkleMesh("FtSparkleSmall", 0.42f, 0.09f);
            for (int i = 0; i < 6; i++)
            {
                float a = (30f + i * 60f) * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 5.58f;
                var postMesh = Lathe("FtPost", P2(0.34f, 0f, 0.34f, 0.12f, 0.26f, 0.16f, 0.22f, 0.9f, 0.3f, 0.98f, 0.32f, 1.06f, 0.2f, 1.1f, 0f, 1.12f), 14);
                MeshObj(root, "FtPost", postMesh, stoneWarm, p + Vector3.up * 1.26f, Quaternion.identity);
                MeshObj(root, "FtPostGold", Tube("FtPostRing", EllipsePath(0.25f, 0.25f, 24), true, 0.03f, 5), gold, p + Vector3.up * 2.12f, Quaternion.identity);
                MeshObj(root, "FtPostStar", sparkleSmall, starGlow, p + Vector3.up * 2.68f, Quaternion.identity, new Vector3(1f, 1.2f, 1f));
                PointLight(root, W(p + Vector3.up * 2.7f), new Color(1f, 0.88f, 0.55f), 5f, 0.5f);
            }

            // ---- 중앙: 둥근 3단 받침 + 아래가 넓고 위가 가늘어지는 석조 기둥
            var col = new List<Vector2> { new Vector2(3.0f, 0.5f), new Vector2(3.0f, 0.82f), new Vector2(2.82f, 0.95f), new Vector2(2.4f, 0.98f), new Vector2(2.4f, 1.3f), new Vector2(2.2f, 1.42f), new Vector2(1.9f, 1.45f), new Vector2(1.9f, 1.75f), new Vector2(1.72f, 1.86f) };
            float pillarBase = 1.9f, pillarTop = 5.45f;
            for (int i = 0; i <= 16; i++)
            {
                float tt = i / 16f; float yy = Mathf.Lerp(pillarBase, pillarTop, tt);
                col.Add(new Vector2(0.34f + 1.0f * Mathf.Pow(1f - tt, 3.0f), yy));
            }
            col.AddRange(P2(0.5f, 5.55f, 0.72f, 5.66f, 0.82f, 5.76f, 0.5f, 5.84f, 0.12f, 5.86f));
            Mesh colMesh = Lathe("FtPillar", col, 40);
            MeshObj(root, "FtPillar", colMesh, stoneWarm, Vector3.zero, Quaternion.identity);
            Func_PillarR pr = yy => 0.34f + 1.0f * Mathf.Pow(1f - Mathf.Clamp01((yy - pillarBase) / (pillarTop - pillarBase)), 3.0f);
            // 기둥 둘레 금 띠
            foreach (float by in new[] { 2.3f, 3.5f, 4.9f })
                MeshObj(root, "FtPillarBand", Tube("FtPillarBand", EllipsePath(pr(by) + 0.02f, pr(by) + 0.02f, 56), true, 0.04f, 6), gold, new Vector3(0, by, 0), Quaternion.identity);
            MeshObj(root, "FtPedestalBand", Tube("FtPedestalBand", EllipsePath(3.0f, 3.0f, 72), true, 0.04f, 6), gold, new Vector3(0, 0.9f, 0), Quaternion.identity);
            MeshObj(root, "FtPedestalBand2", Tube("FtPedestalBand2", EllipsePath(2.4f, 2.4f, 72), true, 0.04f, 6), gold, new Vector3(0, 1.34f, 0), Quaternion.identity);

            // 기둥 4면의 아치 장식(금 틀 + 안쪽 푸른 빛 유리)
            var archPanel = ArchPanel("FtArchPanel", 0.32f, 0.62f);
            var archFrame = new List<Vector3>();
            foreach (var q in ArchOutline(0.36f, 0.62f, 12)) archFrame.Add(q);
            var archTube = Tube("FtArchFrame", archFrame, false, 0.035f, 6);
            for (int k = 0; k < 4; k++)
            {
                float ang = 45f + k * 90f; float a = ang * Mathf.Deg2Rad;
                float ay = 2.55f; float rr = pr(ay + 0.5f) + 0.035f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var rot = Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(0, 180f, 0);   // 앞면(+Z)이 바깥으로
                rot = Quaternion.LookRotation(dir, Vector3.up);   // +Z가 바깥
                MeshObj(root, "FtArchPanel", archPanel, archGlow, dir * rr + Vector3.up * ay, rot);
                MeshObj(root, "FtArchFrame", archTube, gold, dir * (rr + 0.01f) + Vector3.up * ay, rot);
                // 아치 위 작은 보석
                MeshObj(root, "FtArchGem", GemMesh("FtArchGem", 0.1f, 0.14f, 0.1f), gemMat, dir * (rr + 0.04f) + Vector3.up * (ay + 1.2f), rot * Quaternion.Euler(-90f, 0, 0), new Vector3(1f, 1.2f, 1f));
            }

            // ---- 마법 보석 + 금 틀 + 첨탑 + 별
            float gemY = 7.0f;
            MeshObj(root, "FtGem", GemMesh("FtGemBig", 0.68f, 0.95f, 0.85f), gemMat, new Vector3(0, gemY, 0), Quaternion.identity, Vector3.one * 1.4f);
            var gemCore = Lit("FtGemCore", new Color(1f, 1f, 1f), null, 0.9f, new Color(1f, 0.95f, 1f) * 2.2f);
            MeshObj(root, "FtGemCore", GemMesh("FtGemCore", 0.3f, 0.45f, 0.4f), gemCore, new Vector3(0, gemY, 0), Quaternion.identity, Vector3.one * 1.4f);
            foreach (float yawF in new[] { 0f, 90f })
            {
                var path = new List<Vector3>();
                for (int i = 0; i < 48; i++) { float a = i / 48f * Mathf.PI * 2f; path.Add(new Vector3(Mathf.Cos(a) * 1.25f, Mathf.Sin(a) * 1.7f, 0)); }
                MeshObj(root, "FtGemFrame", Tube("FtGemFrame", path, true, 0.045f, 6), gold, new Vector3(0, gemY, 0), Quaternion.Euler(0, yawF, 0));
            }
            // 받침 컵
            MeshObj(root, "FtGemCup", Lathe("FtGemCup", P2(0.2f, 5.8f, 0.75f, 5.88f, 0.62f, 6.0f, 0.2f, 6.1f), 24), gold, Vector3.zero, Quaternion.identity);
            MeshObj(root, "FtSpire", Lathe("FtSpire", P2(0.2f, 8.1f, 0.15f, 8.6f, 0.09f, 9.4f, 0.05f, 10.0f, 0f, 10.3f), 16), gold, Vector3.zero, Quaternion.identity);
            var bigStar = SparkleMesh("FtTipStarMesh", 0.9f, 0.12f);
            var tip = MeshObj(root, "FtTipStar", bigStar, starGlow, new Vector3(0, 10.65f, 0), Quaternion.identity, new Vector3(0.9f, 1.25f, 0.9f));
            foreach (int sd in new[] { -1, 1 })
            {
                MeshObj(root, "FtSpireStar", sparkleSmall, starGlow, new Vector3(sd * 0.6f, 9.0f, 0), Quaternion.identity, new Vector3(0.8f, 0.8f, 0.8f));
                MeshObj(root, "FtSpireStar", sparkleSmall, starGlow, new Vector3(0, 9.5f, sd * 0.5f), Quaternion.identity, new Vector3(0.6f, 0.6f, 0.6f));
            }

            // ---- 교차하는 금빛 궤도(가는 선) + 궤도 위의 작은 별 (ArmillarySphere가 회전시킨다)
            var arm = new GameObject("Armillary");
            arm.transform.SetParent(root, false);
            arm.transform.localPosition = new Vector3(0, gemY, 0);
            var pivots = new Transform[3];
            for (int i = 0; i < 3; i++) { var pv = new GameObject("OrbitPivot" + i); pv.transform.SetParent(arm.transform, false); pivots[i] = pv.transform; }
            var sparkleOrbit = SparkleMesh("FtOrbitStar", 0.3f, 0.07f);
            var orbits = new[]
            {
                new { piv = 0, a = 4.6f, b = 1.5f, tilt = new Vector3(8f, 0f, 12f), stars = 5 },
                new { piv = 0, a = 4.0f, b = 1.3f, tilt = new Vector3(70f, 0f, 0f), stars = 4 },
                new { piv = 1, a = 3.6f, b = 1.2f, tilt = new Vector3(20f, 0f, 62f), stars = 4 },
                new { piv = 2, a = 4.2f, b = 1.4f, tilt = new Vector3(0f, 0f, -38f), stars = 5 },
                new { piv = 2, a = 3.0f, b = 1.0f, tilt = new Vector3(10f, 0f, -78f), stars = 3 },
            };
            int oi = 0;
            foreach (var o in orbits)
            {
                var holder = new GameObject("Orbit" + oi); holder.transform.SetParent(pivots[o.piv], false);
                holder.transform.localRotation = Quaternion.Euler(o.tilt);
                MeshObj(holder.transform, "OrbitLine", Tube("FtOrbit" + oi, EllipsePath(o.a, o.b, 120), true, 0.035f, 5), goldGlow, Vector3.zero, Quaternion.identity);
                for (int s = 0; s < o.stars; s++)
                {
                    float th = (s + (oi % 2) * 0.5f) / o.stars * Mathf.PI * 2f;
                    MeshObj(holder.transform, "OrbitStar", sparkleOrbit, starGlow, new Vector3(Mathf.Cos(th) * o.a, 0, Mathf.Sin(th) * o.b), Quaternion.identity, Vector3.one * (s % 2 == 0 ? 1f : 0.7f));
                }
                oi++;
            }
            var aLightGo = new GameObject("ArmLight");
            aLightGo.transform.SetParent(arm.transform, false);
            var aLight = aLightGo.AddComponent<Light>();
            aLight.type = LightType.Point; aLight.color = new Color(0.85f, 0.85f, 1f); aLight.range = 28f; aLight.intensity = 1.6f;
            var armillary = arm.AddComponent<ArmillarySphere>();
            armillary.rings = pivots;
            armillary.glow = aLight;
            armillary.core = tip.GetComponent<Renderer>();

            // 반짝이는 마법 입자(보조)
            LocalFx("FtSparkle", root, W(new Vector3(0, gemY, 0)), starMat, new Color(1f, 0.9f, 0.6f, 1f), new Color(0.8f, 0.85f, 1f, 1f), 0.15f, 0.4f,
                3.4f, 40f, ParticleSystemShapeType.Sphere, Vector3.one * 4.4f, 0.05f, 0.25f, 0f, 0.6f);

            // ---- 수조 안 물줄기(가운데 받침 둘레 4 + 바깥 4)
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < 4; i++)
                {
                    float a = (ring == 0 ? 45f + i * 90f : i * 90f) * Mathf.Deg2Rad;
                    float rr = ring == 0 ? 3.9f : 4.55f;
                    var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rr + Vector3.up * 0.88f;
                    MeshObj(root, "FtJetNozzle", Lathe("FtNozzle", P2(0.28f, 0f, 0.28f, 0.08f, 0.14f, 0.12f), 16), gold, p, Quaternion.identity);
                    var jet = LocalFx("FtJet", root, W(p + Vector3.up * 0.1f), dropMat, new Color(0.55f, 0.85f, 1f, 0.9f), new Color(1f, 1f, 1f, 0.9f), 0.1f, 0.2f,
                        ring == 0 ? 1.7f : 1.35f, ring == 0 ? 120f : 90f, ParticleSystemShapeType.Cone, new Vector3(0.05f, 0.05f, 0.05f),
                        ring == 0 ? 6.4f : 5.2f, ring == 0 ? 7.2f : 6f, 1f, 0f);
                    jet.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                    var jsh = jet.shape; jsh.angle = 5f;
                }

            // ---- 가장자리에서 흘러내리는 폭포 4곳 (립 위로 넘쳐 바깥 벽을 타고 내려온다)
            var fallMat = WaterMat("FtFall", false, new Vector2(1.2f, 1.6f), 2.2f, 1.4f);
            fallMat.SetColor("_ShallowColor", new Color(0.75f, 0.93f, 1f, 1f));
            fallMat.SetColor("_DeepColor", new Color(0.4f, 0.76f, 0.96f, 1f));
            glowMat.SetColor("_TintColor", new Color(0.35f, 0.65f, 0.9f, 0.55f));
            foreach (float fa in new[] { 0f, 90f, 180f, 270f })
            {
                float a = fa * Mathf.Deg2Rad;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var over = Prim(PrimitiveType.Quad, "FtFallLip", root, W(d * 5.55f + Vector3.up * 1.31f), new Vector3(1.3f, 0.75f, 1f), fallMat);
                over.transform.rotation = Quaternion.LookRotation(-Vector3.up, d);
                var sheet = Prim(PrimitiveType.Quad, "FtWaterfall", root, W(d * 5.95f + Vector3.up * 0.68f), new Vector3(1.3f, 1.25f, 1f), fallMat);
                sheet.transform.rotation = Quaternion.LookRotation(-d, Vector3.down);
                foreach (var go in new[] { over, sheet }) { var sr = go.GetComponent<Renderer>(); sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false; }
                var splash = Prim(PrimitiveType.Quad, "FtSplashGlow", root, W(d * 6.6f + Vector3.up * 0.1f), new Vector3(2.6f, 1.8f, 1f), glowMat);
                splash.transform.rotation = Quaternion.LookRotation(d, Vector3.up) * Quaternion.Euler(90f, 0, 0);
                { var sr2 = splash.GetComponent<Renderer>(); sr2.shadowCastingMode = ShadowCastingMode.Off; sr2.receiveShadows = false; }
                LocalFx("FtMist", root, W(d * 6.2f + Vector3.up * 0.2f), glowMat, new Color(0.7f, 0.9f, 1f, 0.5f), new Color(1f, 1f, 1f, 0.5f), 0.4f, 0.9f,
                    1.6f, 14f, ParticleSystemShapeType.Box, new Vector3(0.9f, 0.1f, 0.2f), 0.1f, 0.4f, -0.05f, 0.2f);
                PointLight(root, W(d * 6.4f + Vector3.up * 0.8f), new Color(0.5f, 0.8f, 1f), 5f, 0.6f);
            }

            // ---- 수조 둘레 화단(작은 꽃과 푸른 풀)
            for (int i = 0; i < 16; i++)
            {
                float a = (i * 22.5f + 11.25f);
                var p = Polar(a, 7.4f);
                bool bush = i % 2 == 0;
                Place(root, bush ? "bush_azalea" : "flower_patch", "FtBed", p, bush ? 1.1f : 2.2f, a * 3f, Col.None, new Color(1f, 0.8f, 0.85f), !bush);
            }
            for (int i = 0; i < 8; i++)
                Place(root, "grass_tuft", "FtTuft", Polar(i * 45f + 22.5f, 6.95f), 0.9f, i * 40f, Col.None, new Color(0.4f, 0.7f, 0.4f));

            // ---- 좌우 보조 분수: 수정이 솟고 물이 솟구친다
            foreach (int sd in new[] { -1, 1 })
            {
                var sc = new Vector3(sd * 11.2f, 0, 1.5f);
                var sroot = new GameObject("CrystalFountain").transform; sroot.SetParent(root, false); sroot.localPosition = sc;
                var sb = Lathe("FtSmallBasin", P2(2.1f, 0f, 2.1f, 0.2f, 2.0f, 0.28f, 1.85f, 0.28f, 1.8f, 0.7f, 1.9f, 0.78f, 1.84f, 0.86f, 1.55f, 0.88f, 1.48f, 0.8f, 1.42f, 0.38f, 0.5f, 0.35f), 40);
                MeshObj(sroot, "FtSmallBasin", sb, stone, Vector3.zero, Quaternion.identity);
                MeshObj(sroot, "FtSmallBand", Tube("FtSmallBand", EllipsePath(1.86f, 1.86f, 56), true, 0.035f, 6), gold, new Vector3(0, 0.55f, 0), Quaternion.identity);
                var sw = Prim(PrimitiveType.Quad, "FtSmallWater", sroot, W(sc + new Vector3(0, 0.6f, 0)), new Vector3(4.1f, 4.1f, 1f), waterMat);
                sw.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                { var wr = sw.GetComponent<Renderer>(); wr.shadowCastingMode = ShadowCastingMode.Off; wr.receiveShadows = false; }
                MeshObj(sroot, "FtSmallPedestal", Lathe("FtSmallPedestal", P2(0.9f, 0.3f, 0.9f, 0.55f, 0.6f, 0.7f, 0.35f, 1.0f, 0.12f, 1.1f), 20), stoneWarm, Vector3.zero, Quaternion.identity);
                var cr = new[] { new { x = 0f, z = 0f, h = 2.3f, r = 0.32f, tx = 0f, tz = 0f }, new { x = 0.4f, z = 0.1f, h = 1.6f, r = 0.22f, tx = 0f, tz = -14f }, new { x = -0.38f, z = -0.05f, h = 1.5f, r = 0.2f, tx = 0f, tz = 16f },
                                 new { x = 0.05f, z = 0.4f, h = 1.3f, r = 0.18f, tx = 16f, tz = 0f }, new { x = -0.05f, z = -0.4f, h = 1.2f, r = 0.17f, tx = -16f, tz = 0f } };
                int ci = 0;
                foreach (var c in cr)
                {
                    MeshObj(sroot, "FtCrystal", CrystalMesh("FtCrystal" + ci, c.r, c.h), crystal, new Vector3(c.x, 0.95f, c.z), Quaternion.Euler(c.tx, 0, c.tz));
                    ci++;
                }
                MeshObj(sroot, "FtCrystalStar", sparkleSmall, starGlow, new Vector3(0, 3.55f, 0), Quaternion.identity, new Vector3(0.8f, 0.9f, 0.8f));
                for (int j = 0; j < 4; j++)
                {
                    float a = (j * 90f + 45f) * Mathf.Deg2Rad;
                    var p = sc + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.15f + Vector3.up * 0.62f;
                    var jet = LocalFx("FtSmallJet", root, W(p), dropMat, new Color(0.45f, 0.95f, 0.95f, 0.9f), new Color(0.7f, 0.9f, 1f, 0.9f), 0.08f, 0.16f,
                        1.3f, 70f, ParticleSystemShapeType.Cone, new Vector3(0.04f, 0.04f, 0.04f), 4.6f, 5.4f, 1f, 0f);
                    jet.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                    var jsh = jet.shape; jsh.angle = 5f;
                }
                LocalFx("FtSmallSparkle", root, W(sc + Vector3.up * 2f), starMat, new Color(0.7f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 1f), 0.12f, 0.3f,
                    2.5f, 14f, ParticleSystemShapeType.Sphere, Vector3.one * 1.8f, 0.05f, 0.2f, 0f, 0.5f);
                PointLight(root, W(sc + Vector3.up * 2.2f), new Color(0.5f, 0.9f, 1f), 8f, 1.0f);
                WaterBlocker(root, sc, 2.2f);
                Reserve(W(sc), 3f);
            }

            // 수조에는 들어가지 못한다
            WaterBlocker(root, Vector3.zero, 6.6f);
            PointLight(root, W(new Vector3(0, 1.6f, 0)), new Color(0.6f, 0.85f, 1f), 9f, 1.0f);
            PointLight(root, W(new Vector3(0, gemY, 0)), new Color(0.6f, 0.6f, 1f), 12f, 1.2f);
            return armillary;
        }

        delegate float Func_PillarR(float y);
    }
}
