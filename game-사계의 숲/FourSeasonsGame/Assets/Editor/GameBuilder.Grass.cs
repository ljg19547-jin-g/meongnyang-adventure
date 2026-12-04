#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FourSeasons.EditorTools
{
    /// <summary>
    /// 실사풍 잔디: 풀 덤불 메시 2종(가까이/멀리), 맵마다 잔디 마스크(길·물·바닥돌·납작한 구조물 자리 비움),
    /// 런타임 GrassField 설정. 풀은 실행 중에 카메라 주변에만 인스턴싱으로 그린다.
    /// </summary>
    public static partial class GameBuilder
    {
        /// <summary>바닥 잔디 아래로 비워 두지 않는(풀이 같이 자라도 되는) 식물 모델.</summary>
        static readonly HashSet<string> PlantModels = new HashSet<string> { "grass_tuft", "flower_patch", "bush_azalea", "sunflowers", "mushrooms" };
        static readonly HashSet<Transform> plantRoots = new HashSet<Transform>();
        static readonly Vector2[][] grassRoads = new Vector2[4][];

        // ------------------------------------------------------------------ 풀 덤불 메시
        static Mesh GrassClumpMesh(string name, int blades, float radius, float width, int seed)
        {
            var rnd = new System.Random(seed);
            System.Func<float> R = () => (float)rnd.NextDouble();
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            const int S = 3;
            for (int b = 0; b < blades; b++)
            {
                float a = R() * Mathf.PI * 2f, rr = radius * Mathf.Sqrt(R());
                var root = new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr);
                float face = R() * Mathf.PI * 2f;
                var side = new Vector3(Mathf.Cos(face), 0f, Mathf.Sin(face));
                var fwd = new Vector3(-side.z, 0f, side.x);
                var outDir = rr > 0.001f ? root / rr : fwd;
                var lean = (outDir * 0.7f + fwd * (R() - 0.5f)) * (0.04f + 0.09f * R());
                float hRel = 0.55f + 0.45f * R();
                float w = width * (0.7f + 0.6f * R());
                float id = R();
                var n = (fwd + Vector3.up * 0.35f).normalized;
                int baseIdx = v.Count;
                for (int k = 0; k < S; k++)
                {
                    float t = k / (float)S;
                    var p = root + lean * t * t + Vector3.up * (t * hRel);
                    float wk = w * (1f - t * 0.75f);
                    v.Add(p - side * wk * 0.5f); v.Add(p + side * wk * 0.5f);
                    nr.Add(n); nr.Add(n);
                    uv.Add(new Vector2(id, t * hRel)); uv.Add(new Vector2(id, t * hRel));
                }
                v.Add(root + lean + Vector3.up * hRel); nr.Add(n); uv.Add(new Vector2(id, hRel));
                for (int k = 0; k < S - 1; k++)
                {
                    int i0 = baseIdx + k * 2;
                    tri.AddRange(new[] { i0, i0 + 2, i0 + 1, i0 + 1, i0 + 2, i0 + 3 });
                }
                int last = baseIdx + (S - 1) * 2;
                tri.AddRange(new[] { last, last + 2, last + 1 });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(nr); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return SaveMesh(mesh, name);
        }

        // ------------------------------------------------------------------ 길·바닥돌 (바닥 텍스처와 같은 계산)
        /// <summary>바닥 텍스처(MakeGroundTexture)의 돌길·마을 광장·성 앞마당 판정을 그대로 따른다. field = 사냥터 흙바닥 정도.</summary>
        static float GroundStone(int m, float wx, float wz, out float field)
        {
            float stone = 0f; field = 0f;
            float jitter = (Noise(wx, wz, 0.25f) - 0.5f) * 0.8f;
            if (m >= WorldMap.Plaza)
            {
                float r = Mathf.Sqrt(wx * wx + wz * wz);
                float pa = Mathf.Atan2(wz, wx) * Mathf.Rad2Deg;
                for (int s = 0; s < 4; s++)
                {
                    Vector3 pp = WorldMap.HubPortalPos(s);
                    float da = Mathf.Abs(Mathf.DeltaAngle(pa, WorldMap.HubPortalAngle[s])) * Mathf.Deg2Rad * r;
                    if (r > 23f && r < WorldMap.HubPortalR) stone = Mathf.Max(stone, 1f - Step(1.7f + jitter, 2.3f + jitter, da));
                    float dpad = new Vector2(wx - pp.x * 0.93f, wz - pp.z * 0.93f).magnitude;
                    stone = Mathf.Max(stone, 1f - Step(4.6f + jitter, 5.3f + jitter, dpad));
                }
                foreach (float ca in new[] { 0f, 90f, 180f, 270f })
                {
                    float da = Mathf.Abs(Mathf.DeltaAngle(pa, ca)) * Mathf.Deg2Rad * r;
                    if (r > 23f && r < 31f) stone = Mathf.Max(stone, 1f - Step(1.2f + jitter, 1.8f + jitter, da));
                }
                return stone;
            }
            if (grassRoads[m] == null) grassRoads[m] = FullRoad(m);
            Vector3 o = WorldMap.Origin(m);
            var wp = new Vector2(o.x + wx, o.z + wz);
            for (int t = 0; t < 3; t++)
            {
                var f = WorldMap.FieldCenter(m, t);
                float df = (wp - new Vector2(f.x, f.z)).magnitude + (Noise(wx, wz, 0.12f) - 0.5f) * 8f;
                field = Mathf.Max(field, 1f - Step(10f, 19f, df));
            }
            var vc = WorldMap.VillageCenter(m);
            float dvv = (wp - new Vector2(vc.x, vc.z)).magnitude;
            if (dvv < 9.6f) stone = 1f - Step(9f, 9.6f, dvv);
            float d = WorldMap.DistToPolyline(wp, grassRoads[m]);
            float width = 2.7f + Noise(wx, wz, 0.2f) * 0.6f;
            stone = Mathf.Max(stone, 1f - Step(width - 0.5f, width + 0.6f, d));
            var court = WorldMap.CourtPos(m);
            float dc = (wp - new Vector2(court.x, court.z)).magnitude;
            stone = Mathf.Max(stone, 1f - Step(12f, 13.2f, dc));
            return stone;
        }

        static bool IsPlant(Transform t)
        {
            for (; t != null; t = t.parent) if (plantRoots.Contains(t)) return true;
            return false;
        }

        // ------------------------------------------------------------------ 잔디 마스크
        /// <summary>
        /// 맵마다 0.5m 칸 마스크를 굽는다. R = 잔디 밀도, G = 키(÷1.5).
        /// 길·돌바닥은 바닥 텍스처 계산으로, 물·연못가·바닥판·바위 밑동처럼 땅 바로 위(0.45m 안)를 덮는
        /// 구조물은 위에서 아래로 광선을 쏴서 비운다(식물·파티클 바닥 무늬는 제외).
        /// </summary>
        static Texture2D[] BuildGrassMasks()
        {
            const int ProbeLayer = 31;
            var temps = new List<GameObject>();
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!mr.enabled) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0) continue;
                var b = mr.bounds;
                if (b.min.y > 0.45f || b.max.y < 0.03f) continue;
                if (mr.name == "Ground" || mr.name == "Rim" || mr.name == "Underside") continue;   // 섬 바닥 자체
                if (IsPlant(mr.transform)) continue;
                if (mr.sharedMaterials.Any(mt => mt != null && mt.shader != null && mt.shader.name.Contains("Particle"))) continue;
                var go = new GameObject("_grassProbe") { layer = ProbeLayer };
                go.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation);
                go.transform.localScale = mr.transform.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                temps.Add(go);
            }
            Physics.SyncTransforms();

            var masks = new Texture2D[5];
            int blocked = 0;
            for (int m = 0; m < 5; m++)
            {
                MapHalfExt(m, out float hx, out float hz);
                Vector3 o = WorldMap.Origin(m);
                int W = Mathf.CeilToInt(hx * 2f / GrassField.MaskTexel), H = Mathf.CeilToInt(hz * 2f / GrassField.MaskTexel);
                var dens = new float[W * H]; var hgt = new float[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float wx = -hx + (x + 0.5f) * GrassField.MaskTexel, wz = -hz + (y + 0.5f) * GrassField.MaskTexel;
                        var p = new Vector3(o.x + wx, o.y, o.z + wz);
                        int i = y * W + x;
                        if (!WorldMap.InsideIsland(p, 0.6f) || WorldMap.MapIndex(p) != m) continue;
                        float stone = GroundStone(m, wx, wz, out float field);
                        float d = 1f - Mathf.Clamp01(stone * 1.4f);
                        if (d > 0f && Physics.Raycast(new Vector3(p.x, o.y + 0.45f, p.z), Vector3.down, out var hit, 0.45f, 1 << ProbeLayer) && hit.point.y > o.y + 0.045f)
                        { d = 0f; blocked++; }
                        dens[i] = d * (1f - field * 0.45f);
                        hgt[i] = Mathf.Lerp(1f, 0.6f, field);
                    }
                // 가장자리를 부드럽게: 3x3 평균, 비운 자리 옆은 풀이 짧아진다
                var soft = new float[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float s = 0f; int c = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                                s += dens[yy * W + xx]; c++;
                            }
                        soft[y * W + x] = dens[y * W + x] <= 0f ? 0f : s / c;
                    }
                masks[m] = SavePng("grassmask_" + m, W, H, (x, y) =>
                {
                    int i = y * W + x;
                    float hh = hgt[i] * Mathf.Lerp(0.55f, 1f, soft[i]);
                    return new Color(soft[i], hh / 1.5f, 0f, 1f);
                }, false, TextureWrapMode.Clamp, 1024);
            }
            foreach (var t in temps) Object.DestroyImmediate(t);
            Debug.Log($"[FourSeasons] grass masks built probes={temps.Count} blockedTexels={blocked}");
            return masks;
        }

        // ------------------------------------------------------------------ 잔디 배치
        static void BuildGrass(Transform player)
        {
            var masks = BuildGrassMasks();
            var shader = Shader.Find("FourSeasons/Grass");
            if (shader == null) { Debug.LogError("[FourSeasons] grass shader missing"); return; }
            string matPath = $"{MatDir}/Grass.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = shader;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            var gf = new GameObject("GrassField").AddComponent<GrassField>();
            gf.material = mat;
            gf.nearMesh = GrassClumpMesh("grass_clump_near", 14, 0.17f, 0.03f, 5);
            gf.farMesh = GrassClumpMesh("grass_clump_far", 7, 0.22f, 0.055f, 9);
            gf.pusher = player;
            gf.maps = new GrassField.MapGrass[5];
            // 0 봄: 싱그러운 연두 / 1 여름: 짙고 긴 풀 / 2 가을: 누렇게 마른 풀 / 3 겨울: 눈 사이로 서리 앉은 짧은 풀 / 4 광장: 잘 깎인 잔디
            Color[] baseC = { new Color(0.10f, 0.17f, 0.05f), new Color(0.05f, 0.13f, 0.03f), new Color(0.17f, 0.14f, 0.06f), new Color(0.30f, 0.34f, 0.32f), new Color(0.08f, 0.15f, 0.04f) };
            Color[] tipC = { new Color(0.50f, 0.68f, 0.25f), new Color(0.30f, 0.52f, 0.13f), new Color(0.56f, 0.50f, 0.22f), new Color(0.88f, 0.92f, 0.96f), new Color(0.42f, 0.60f, 0.20f) };
            Color[] dryC = { new Color(0.72f, 0.70f, 0.38f), new Color(0.56f, 0.58f, 0.26f), new Color(0.80f, 0.62f, 0.30f), new Color(0.72f, 0.74f, 0.64f), new Color(0.66f, 0.64f, 0.34f) };
            float[] dryA = { 0.15f, 0.1f, 0.65f, 0.3f, 0.12f };
            float[] height = { 0.24f, 0.32f, 0.27f, 0.13f, 0.17f };
            float[] density = { 1f, 1f, 0.9f, 0.45f, 1f };
            float[] wind = { 0.1f, 0.12f, 0.13f, 0.04f, 0.08f };
            for (int m = 0; m < 5; m++)
            {
                MapHalfExt(m, out float hx, out float hz);
                gf.maps[m] = new GrassField.MapGrass
                {
                    mask = masks[m], halfExtent = new Vector2(hx, hz),
                    baseColor = baseC[m], tipColor = tipC[m], dryColor = dryC[m], dryAmount = dryA[m],
                    height = height[m], density = density[m], wind = wind[m],
                };
            }
        }
    }
}
#endif
