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
    /// 메뉴 FourSeasons/Build All 또는 배치 모드(-executeMethod FourSeasons.EditorTools.GameBuilder.BuildAll)로
    /// 렌더 파이프라인, 머티리얼, 텍스처, 메인 씬을 전부 다시 만든다.
    /// 배치: 가운데 「시작의 마을」, 사분면에 봄(남서)·여름(북서)·가을(북동)·겨울(남동) 구역 (WorldMap 참고).
    /// </summary>
    public static partial class GameBuilder
    {
        const string ModelDir = "Assets/Art/Models";
        const string TexDir = "Assets/Art/Textures";
        const string MatDir = "Assets/Art/Materials";
        const string MeshDir = "Assets/Art/Meshes";
        const string ScenePath = "Assets/Scenes/Main.unity";

        const int GroundRes = 2048;
        /// <summary>얼굴(머리) 모델을 몸 모델과 따로 만들어 머리 뼈에 붙인다.</summary>
        public static bool UseSeparateHeads = true;
        /// <summary>얼굴 검수를 통과한 캐릭터만 별도 머리를 쓴다. 나머지는 통짜 몸 모델 그대로.</summary>
        public static readonly HashSet<string> SeparateHeadOk = new HashSet<string>();   // 4차: 남녀 모두 통짜 고품질 모델 사용

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        static Texture2D texSoft, texLeaf, texStar, texGround, texPlaza, texRim, texPetal, texBarrier;
        static readonly Vector2[] Quad = { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };

        [MenuItem("FourSeasons/Build All")]
        public static void BuildAll()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory(TexDir);
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(MeshDir);
            Directory.CreateDirectory("Assets/Settings");
            Directory.CreateDirectory("Assets/StreamingAssets");
            SetupProject();
            SetupPipeline();
            MakeTextures();
            BuildMainScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[FourSeasons] BuildAll done");
        }

        // ------------------------------------------------------------------ 프로젝트/파이프라인
        static void SetupProject()
        {
            PlayerSettings.productName = "사계절 정원";
            PlayerSettings.companyName = "FourSeasonsGame";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
        }

        static void SetupPipeline()
        {
            const string rpPath = "Assets/Settings/URP-Asset.asset";
            const string rdPath = "Assets/Settings/URP-Renderer.asset";
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
            if (rp == null)
            {
                var rd = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rd, rdPath);
                rp = UniversalRenderPipelineAsset.Create(rd);
                AssetDatabase.CreateAsset(rp, rpPath);
            }
            rp.shadowDistance = 90f;
            rp.msaaSampleCount = 4;
            rp.supportsHDR = true;
            // 실사풍: 가까운 그림자를 선명하게(캐스케이드 4단), 부드러운 그림자, 접촉 그림자(SSAO)
            rp.shadowCascadeCount = 4;
            rp.shadowDepthBias = 0.5f; rp.shadowNormalBias = 0.25f;
            rp.mainLightShadowmapResolution = 4096;
            var rpo = new SerializedObject(rp);
            rpo.FindProperty("m_SoftShadowsSupported").boolValue = true;
            rpo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);
            var rdata = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rdPath);
            if (rdata != null && !rdata.rendererFeatures.Any(f => f is ScreenSpaceAmbientOcclusion))
            {
                var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "SSAO";
                AssetDatabase.AddObjectToAsset(ssao, rdata);
                rdata.rendererFeatures.Add(ssao);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string _, out long lid);
                var rdo = new SerializedObject(rdata);
                var map = rdo.FindProperty("m_RendererFeatureMap");
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = lid;
                rdo.ApplyModifiedPropertiesWithoutUndo();
                var so = new SerializedObject(ssao);
                so.FindProperty("m_Settings.Intensity").floatValue = 1.4f;
                so.FindProperty("m_Settings.Radius").floatValue = 0.25f;
                so.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.2f;
                so.ApplyModifiedPropertiesWithoutUndo();
                rdata.SetDirty();
                EditorUtility.SetDirty(rdata);
                AssetDatabase.SaveAssets();
            }
            GraphicsSettings.defaultRenderPipeline = rp;
            int prev = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = rp;
            }
            QualitySettings.SetQualityLevel(prev, false);
        }

        // ------------------------------------------------------------------ 텍스처
        static Texture2D SavePng(string name, int w, int h, System.Func<int, int, Color> f, bool mip = true, TextureWrapMode wrap = TextureWrapMode.Clamp, int maxSize = 2048)
        {
            string path = $"{TexDir}/{name}.png";
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = f(x, y);
            t.SetPixels(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = mip;
            imp.wrapMode = wrap;
            imp.maxTextureSize = maxSize;
            bool grassMask = name.StartsWith("grassmask");
            imp.isReadable = name == "ground_world" || grassMask;
            // 디테일 맵·잔디 마스크는 색이 아니라 데이터라 선형으로 읽어야 한다
            imp.sRGBTexture = name != "ground_detail" && !grassMask;
            if (grassMask)
            {
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.filterMode = FilterMode.Point;
            }
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Noise(float x, float y, float s) { return Mathf.PerlinNoise(x * s + 17.3f, y * s + 5.1f); }
        /// <summary>a~b 구간에서 0→1로 부드럽게 올라가는 계단 함수.</summary>
        static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>구역 길(마을 → 문 → 들판 → 성 앞마당 → 성문).</summary>
        static Vector2[] FullRoad(int s)
        {
            var r = WorldMap.Road(s).ToList();
            var c = WorldMap.CastlePos(s);
            r.Add(new Vector2(c.x, c.z) * 0.93f);
            return r.ToArray();
        }

        static void MakeTextures()
        {
            texSoft = SavePng("fx_soft", 64, 64, (x, y) =>
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                return new Color(1, 1, 1, a);
            });
            texPetal = SavePng("fx_petal", 64, 64, (x, y) =>
            {
                float u = (x - 31.5f) / 30f, v = (y - 31.5f) / 14f;
                float d = u * u + v * v;
                float a = Mathf.Clamp01(1f - d); a = Mathf.Sqrt(a);
                return new Color(1, 1, 1, a);
            });
            texLeaf = SavePng("fx_leaf", 64, 64, (x, y) =>
            {
                float u = (x - 31.5f) / 30f, v = (y - 31.5f) / 15f;
                float w = 1f - Mathf.Abs(u);
                float d = Mathf.Abs(v) / Mathf.Max(0.05f, w * 0.9f);
                float a = d < 1f && Mathf.Abs(u) < 1f ? 1f : 0f;
                float vein = Mathf.Abs(v) < 0.6f ? 0.75f : 1f;
                return new Color(vein, vein, vein, a);
            });
            texStar = SavePng("fx_star", 128, 128, (x, y) =>
            {
                float u = (x - 63.5f) / 63.5f, v = (y - 63.5f) / 63.5f;
                float r = Mathf.Sqrt(u * u + v * v);
                float glow = Mathf.Clamp01(1f - r * 1.2f); glow *= glow;
                float spike = Mathf.Clamp01(1f - Mathf.Abs(u) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(v) * 1.1f)
                            + Mathf.Clamp01(1f - Mathf.Abs(v) * 14f) * Mathf.Clamp01(1f - Mathf.Abs(u) * 1.1f);
                float a = Mathf.Clamp01(glow * 0.9f + spike);
                return new Color(1, 1, 1, a);
            });

            MakeMapTextures();

            // plaza: irregular cobblestones (voronoi) in warm pink-beige, faint rings around the fountain
            texPlaza = SavePng("plaza_stone", 1024, 1024, (x, y) =>
            {
                const float R = 26f, cell = 1.25f;
                float u = (x - 511.5f) / 511.5f * R, v = (y - 511.5f) / 511.5f * R;
                float r = Mathf.Sqrt(u * u + v * v);
                int cx = Mathf.FloorToInt(u / cell), cy = Mathf.FloorToInt(v / cell);
                float d1 = 9e9f, d2 = 9e9f; int bx = 0, by = 0;
                for (int j = -2; j <= 2; j++)
                    for (int i = -2; i <= 2; i++)
                    {
                        int gx = cx + i, gy = cy + j;
                        float hx = Mathf.Repeat(Mathf.Sin(gx * 127.1f + gy * 311.7f) * 43758.5f, 1f);
                        float hy = Mathf.Repeat(Mathf.Sin(gx * 269.5f + gy * 183.3f) * 24634.6f, 1f);
                        float px = (gx + 0.15f + hx * 0.7f) * cell, py = (gy + 0.15f + hy * 0.7f) * cell;
                        float d = Mathf.Sqrt((u - px) * (u - px) + (v - py) * (v - py));
                        if (d < d1) { d2 = d1; d1 = d; bx = gx; by = gy; } else if (d < d2) d2 = d;
                    }
                float e = d2 - d1;
                float h = Mathf.Repeat(Mathf.Sin(bx * 91.7f + by * 57.3f) * 31415.9f, 1f);
                Color pinkBeige = new Color(0.86f, 0.74f, 0.70f), cream = new Color(0.90f, 0.82f, 0.72f), mauve = new Color(0.74f, 0.64f, 0.68f);
                Color c = h < 0.5f ? Color.Lerp(pinkBeige, cream, h * 2f) : Color.Lerp(cream, mauve, (h - 0.5f) * 1.2f);
                float n = Noise(x, y, 0.05f) * 0.5f + Noise(x, y, 0.4f) * 0.5f;
                c *= 0.88f + n * 0.20f;
                c *= Mathf.Lerp(0.80f, 1.05f, Mathf.Clamp01(e / 0.22f));   // domed stones, darker toward the joints
                if (e < 0.07f) c = new Color(0.46f, 0.38f, 0.38f);          // joints
                if (h > 0.93f) c = Color.Lerp(c, new Color(0.55f, 0.65f, 0.42f), 0.28f);   // moss
                foreach (float gr in new[] { 8.6f, 14.5f })               // paler stone rings
                    if (Mathf.Abs(r - gr) < 0.35f && e >= 0.07f) c = Color.Lerp(c, new Color(0.97f, 0.92f, 0.86f), 0.55f);
                if (Mathf.Abs(r - 5.7f) < 0.06f) c = Color.Lerp(c, new Color(1f, 0.84f, 0.45f), 0.85f);
                if (r > R - 0.9f) c *= 0.8f;
                return new Color(c.r, c.g, c.b, 1f);
            }, true, TextureWrapMode.Clamp);

            texRim = SavePng("rim_stone", 256, 128, (x, y) =>
            {
                float row = Mathf.Floor(y / 32f);
                float xo = x + (row % 2) * 32f;
                float bx = Mathf.Repeat(xo, 64f), by = Mathf.Repeat(y, 32f);
                Color c = new Color(0.62f, 0.58f, 0.72f);
                float n = Noise(x, y, 0.15f);
                c *= 0.8f + n * 0.35f;
                if (bx < 2f || by < 2f) c *= 0.62f;
                return new Color(c.r, c.g, c.b, 1f);
            }, true, TextureWrapMode.Repeat);
        }


        // ------------------------------------------------------------------ 머티리얼
        static Material Lit(string name, Color color, Texture2D tex = null, float smooth = 0.25f, Color? emission = null, Vector2? tiling = null)
        {
            string path = $"{MatDir}/{name}.mat";
            if (matCache.TryGetValue(path, out var cached) && cached != null) return cached;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetTexture("_BaseMap", tex);
            if (tex != null && tiling.HasValue) { m.SetTextureScale("_BaseMap", tiling.Value); }
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(m);
            matCache[path] = m;
            return m;
        }

        static Material Particle(string name, Texture2D tex, bool additive)
        {
            string path = $"{MatDir}/{name}.mat";
            if (matCache.TryGetValue(path, out var cached) && cached != null) return cached;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            string sh = additive ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended";
            if (m == null) { m = new Material(Shader.Find(sh)); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find(sh);
            m.SetTexture("_MainTex", tex);
            m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            EditorUtility.SetDirty(m);
            matCache[path] = m;
            return m;
        }

        static Material Unlit(string name, Color c)
        {
            string path = $"{MatDir}/{name}.mat";
            if (matCache.TryGetValue(path, out var cached) && cached != null) return cached;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Sprites/Default");
            m.color = c;
            EditorUtility.SetDirty(m);
            matCache[path] = m;
            return m;
        }

        // ------------------------------------------------------------------ 배치 도우미
        static Bounds GetBounds(GameObject go)
        {
            var rs = System.Array.FindAll(go.GetComponentsInChildren<Renderer>(), r => r.name != "ContactShadow");
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        enum Col { None, Box, Trunk }

        /// <summary>모델을 높이(또는 fitWidth면 가로 최대 폭)에 맞춰 세운다.</summary>
        static GameObject Place(Transform parent, string model, string name, Vector3 pos, float height, float yaw, Col col, Color placeholder, bool fitWidth = false)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{model}.glb");
            GameObject inst;
            if (prefab != null) inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            else
            {
                if (missingWarned.Add(model)) Debug.LogWarning("[FourSeasons] missing model: " + model + " (placeholder used)");
                inst = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(inst.GetComponent<Collider>());
                inst.transform.SetParent(root.transform, false);
                inst.transform.localScale = new Vector3(height * 0.5f, height, height * 0.5f);
                inst.transform.localPosition = new Vector3(0, height * 0.5f, 0);
                inst.GetComponent<Renderer>().sharedMaterial = Lit("placeholder_" + ColorUtility.ToHtmlStringRGB(placeholder), placeholder);
            }
            inst.name = "Model";
            if (PlantModels.Contains(model)) plantRoots.Add(root.transform);
            Bounds b = GetBounds(inst);
            if (prefab != null)
            {
                float refSize = fitWidth ? Mathf.Max(b.size.x, b.size.z) : b.size.y;
                float s = height / Mathf.Max(0.001f, refSize);
                inst.transform.localScale = Vector3.one * s;
                b = GetBounds(inst);
                inst.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
                b = GetBounds(inst);
                if (SinkFrac.TryGetValue(model, out var sink)) { inst.transform.position -= new Vector3(0, height * sink, 0); b = GetBounds(inst); }
            }
            Vector3 size = b.size;
            if (col == Col.Box)
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, size.y * 0.5f, 0);
                bool solid = model.StartsWith("house_") || model.StartsWith("market_") || model == "gazebo" || model == "well" || model == "stone_pagoda" || model == "camp_tent" || model == "haystack";
                bc.size = new Vector3(size.x * (solid ? 0.97f : 0.8f), size.y, size.z * (solid ? 0.95f : 0.7f));
            }
            else if (col == Col.Trunk)
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, 1.2f, 0);
                bc.size = new Vector3(0.9f, 2.4f, 0.9f);
            }
            else if (prefab != null) AutoCollider(root, model, size);
            if (prefab != null && model != "stone_bridge" && !PlantModels.Contains(model) && (col != Col.None || height >= 2.2f || model.StartsWith("mon_") || model.StartsWith("boss_")))
                AddContactShadow(root.transform, Mathf.Clamp(Mathf.Max(size.x, size.z) * 0.58f, 0.5f, 9f), 0.5f);
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return root;
        }
        /// <summary>발밑에 깔리는 부드러운 접촉 그림자(땅에 붙어 보이게). 루트의 로컬 높이 0.045m에 눕힌다.</summary>
        static void AddContactShadow(Transform root, float radius, float alpha)
        {
            var mat = Particle("ContactShadow", texSoft, false);
            mat.SetColor("_TintColor", new Color(0f, 0f, 0f, alpha));
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "ContactShadow";
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(root, false);
            q.transform.localPosition = new Vector3(0, 0.045f, 0);
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        static readonly HashSet<string> missingWarned = new HashSet<string>();
        // 뿌리 끝만 땅에 닿고 몸통 밑동이 뾰족하게 떠 있는 모델은 땅속으로 묻어서 몸통이 땅에서 바로 솟게 한다.
        static readonly Dictionary<string, float> SinkFrac = new Dictionary<string, float> { { "tree_summer", 0.10f } };

        // 풀·꽃 같은 식물은 지나갈 수 있고, 나머지 소품은 몸이 통과하지 않게 충돌을 단다.
        static readonly HashSet<string> WalkThrough = new HashSet<string>
        { "grass_tuft", "flower_patch", "bush_azalea", "sunflowers", "mushrooms", "veg_garden", "stone_bridge", "lamppost" };

        static void AutoCollider(GameObject root, string model, Vector3 size)
        {
            if (WalkThrough.Contains(model) || model.StartsWith("mon_") || model.StartsWith("boss_")) return;
            bool arch = model.StartsWith("portal_") || model == "season_gate" || model == "stone_arch" || model == "rose_arch";
            if (arch)
            {
                // 아치: 양쪽 다리만 막고 가운데는 지나간다
                float off = model.StartsWith("portal_") ? 0.29f : 0.40f, lw = model.StartsWith("portal_") ? 0.2f : 0.16f;
                foreach (int sd in new[] { -1, 1 })
                {
                    var bc = root.AddComponent<BoxCollider>();
                    bc.center = new Vector3(sd * size.x * off, size.y * 0.5f, 0f);
                    bc.size = new Vector3(size.x * lw, size.y, Mathf.Max(0.5f, size.z * 0.45f));
                }
                return;
            }
            if (model == "signpost")
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.center = new Vector3(0, size.y * 0.5f, 0); bc.size = new Vector3(0.35f, size.y, 0.35f);
                return;
            }
            var b = root.AddComponent<BoxCollider>();
            b.center = new Vector3(0, size.y * 0.5f, 0);
            b.size = new Vector3(size.x * 0.8f, size.y, size.z * 0.7f);
        }

        static readonly string[] CharClipKeys = { "idle", "walk", "run", "jump", "slash1", "slash2", "slash3", "cast", "hit", "fall" };
        static readonly string[] NpcClipKeys = { "idle", "talk", "wave" };

        /// <summary>VARCO 리깅 캐릭터: idle.glb 메시를 세우고, 동작별 GLB의 클립을 Animation 하나에 모은다.</summary>
        static CharacterAnimator BuildCharacter(Transform parent, string folder, string name, float height, string[] keys = null, bool attachHead = false)
        {
            keys = keys ?? CharClipKeys;
            string dir = "Assets/Art/Characters/" + folder;
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/idle.glb");
            if (prefab == null) { Debug.LogWarning("[FourSeasons] missing character " + dir); return null; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Rig";
            if (inst.GetComponent<Animation>() == null) inst.AddComponent<Animation>();
            var list = new List<CharacterAnimator.Entry>();
            foreach (var k in keys)
            {
                AnimationClip clip = null;
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(dir + "/" + k + ".glb"))
                    if (a is AnimationClip c && !c.name.StartsWith("__preview")) { clip = c; break; }
                if (clip == null) { Debug.LogWarning("[FourSeasons] no clip in " + dir + "/" + k); continue; }
                list.Add(new CharacterAnimator.Entry { key = k, clip = clip, start = 0f, end = clip.length });
            }
            // 대기 자세로 맞춘 뒤 크기·위치 결정
            if (list.Count > 0) list[0].clip.SampleAnimation(inst, 0f);
            Bounds b = GetBounds(inst);
            inst.transform.localScale = Vector3.one * (height / Mathf.Max(0.001f, b.size.y));
            b = GetBounds(inst);
            Vector3 hp = holder.transform.position;
            inst.transform.position += new Vector3(hp.x - b.center.x, hp.y - b.min.y, hp.z - b.center.z);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) { smr.updateWhenOffscreen = true; }
            if (attachHead && UseSeparateHeads && SeparateHeadOk.Contains(folder)) AttachHead(inst, dir, folder);
            if (Weapons.TryGetValue(folder, out var wp)) AttachWeapon(inst, folder, height, wp);
            foreach (var e in list)
            {
                string k = e.key;
                if (k != "idle" && k != "walk" && k != "run" && k != "talk") ActiveWindow(inst, e.clip, k.StartsWith("slash"), out e.start, out e.end);
                e.yawFix = ClipYawFix(inst, e.clip, e.start, e.end);
                Debug.Log($"[FourSeasons] clip {folder}/{k}: '{e.clip.name}' len={e.clip.length:F2} window={e.start:F2}-{e.end:F2} yawFix={e.yawFix:F1}");
            }
            var ca = inst.AddComponent<CharacterAnimator>();
            ca.entries = list.ToArray();
            ca.hips = inst.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant().Contains("hips"));
            if (list.Count > 0) list[0].clip.SampleAnimation(inst, 0f);   // 씬에는 대기 자세로 저장
            return ca;
        }

        /// <summary>주인공 무기: 모델, 키 대비 길이, 손잡이 위치(아래에서 비율), 대기 자세에서 무기 끝이 향하는 방향(앞, 위).</summary>
        struct WeaponSpec { public string model; public float lenOfHeight, grip; public float fwd, up; }
        static readonly Dictionary<string, WeaponSpec> Weapons = new Dictionary<string, WeaponSpec>
        {
            { "female", new WeaponSpec { model = "Assets/Art/Weapons/staff_female.glb", lenOfHeight = 0.86f, grip = 0.38f, fwd = 0.22f, up = 1f } },
        };

        /// <summary>
        /// 오른손 뼈에 무기를 쥐여 준다. 대기 자세에서 손 위치에 손잡이를 맞추고 방향을 정한 뒤 손 뼈의 자식으로 붙여,
        /// 이후 모든 동작에서 손을 따라 움직인다.
        /// </summary>
        static void AttachWeapon(GameObject inst, string folder, float height, WeaponSpec spec)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.model);
            if (prefab == null) { Debug.LogWarning("[FourSeasons] missing weapon " + spec.model); return; }
            Transform hand = null; int best = 999;
            foreach (var t in inst.GetComponentsInChildren<Transform>())
            {
                string n = t.name.ToLowerInvariant();
                if (!n.Contains("righthand") || n.Contains("thumb") || n.Contains("index") || n.Contains("middle") || n.Contains("ring") || n.Contains("pinky")) continue;
                int d = 0; for (var q = t; q != null; q = q.parent) d++;
                if (d < best) { best = d; hand = t; }
            }
            if (hand == null) { Debug.LogWarning("[FourSeasons] right hand bone not found for " + folder); return; }
            // 손바닥 중심: 손 뼈와 가운데 손가락 시작점의 중간
            Vector3 palm = hand.position;
            var mid = hand.GetComponentsInChildren<Transform>().FirstOrDefault(t => t != hand && t.name.ToLowerInvariant().Contains("middle"));
            if (mid != null) palm = Vector3.Lerp(hand.position, mid.position, 0.6f);

            var w = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(w, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            w.name = "Weapon";
            var holder = new GameObject("WeaponGrip").transform;     // 손잡이 위치 = holder 원점, 무기 길이 방향 = holder +Y
            var b = GetBounds(w);
            float len = Mathf.Max(0.001f, b.size.y);
            float scale = height * spec.lenOfHeight / len;
            w.transform.localScale *= scale;
            b = GetBounds(w);
            Vector3 grip = new Vector3(b.center.x, b.min.y + b.size.y * spec.grip, b.center.z);
            w.transform.SetParent(holder, true);
            w.transform.position -= grip;                              // 손잡이를 원점으로
            Vector3 fwd = inst.transform.forward, up = Vector3.up;
            Vector3 dir = (fwd * spec.fwd + up * spec.up).normalized;
            // holder +Y(무기 길이) = dir, holder +Z(무기 정면) = 캐릭터 오른쪽 → 칼날 면이 몸과 나란하고 날은 앞을 향한다
            Vector3 face = Vector3.ProjectOnPlane(inst.transform.right, dir).normalized;
            holder.rotation = Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : fwd, dir);
            holder.position = palm;
            holder.SetParent(hand, true);
            foreach (var r in w.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            Debug.Log($"[FourSeasons] weapon {spec.model} -> {hand.name} ({folder}) scale={scale:F3} len={height * spec.lenOfHeight:F2}m");
        }

        /// <summary>
        /// 얼굴 따로·몸 따로: 고해상도 머리 모델(head.glb)을 몸 리그의 머리 뼈에 붙이고,
        /// 몸 메시에서 머리 뼈에 주로 묶인 삼각형(원래 머리·머리카락)은 지운다.
        /// </summary>
        static void AttachHead(GameObject inst, string dir, string folder)
        {
            var headPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/head.glb");
            if (headPrefab == null) { Debug.LogWarning("[FourSeasons] no head model in " + dir); return; }
            var smr = inst.GetComponentsInChildren<SkinnedMeshRenderer>().OrderByDescending(s => s.sharedMesh != null ? s.sharedMesh.vertexCount : 0).FirstOrDefault();
            if (smr == null || smr.sharedMesh == null) return;
            // 머리 뼈 찾기 (가장 얕은 'head' 이름, top/end 제외)
            Transform headBone = null; int bestDepth = 999;
            foreach (var t in smr.bones)
            {
                if (t == null) continue;
                string n = t.name.ToLowerInvariant();
                if (!n.Contains("head") || n.Contains("top") || n.Contains("end") || n.Contains("nub")) continue;
                int d = 0; for (var q = t; q != null; q = q.parent) d++;
                if (d < bestDepth) { bestDepth = d; headBone = t; }
            }
            if (headBone == null) { Debug.LogWarning("[FourSeasons] head bone not found: " + string.Join(",", smr.bones.Where(x => x != null).Select(x => x.name))); return; }
            var headSet = new HashSet<int>();
            for (int i = 0; i < smr.bones.Length; i++) if (smr.bones[i] != null && smr.bones[i].IsChildOf(headBone)) headSet.Add(i);

            var src = smr.sharedMesh;
            var bw = src.boneWeights;
            // 구운 정점을 렌더러의 실제 월드 경계에 맞춰 옮긴다 (BakeMesh 크기 처리 방식에 의존하지 않음)
            var baked = new Mesh(); smr.BakeMesh(baked);
            var verts = baked.vertices;
            var rot = smr.transform.rotation;
            for (int v = 0; v < verts.Length; v++) verts[v] = rot * verts[v];
            var vb = new Bounds(verts[0], Vector3.zero);
            foreach (var vv in verts) vb.Encapsulate(vv);
            var rb = smr.bounds;
            float fit = rb.size.y / Mathf.Max(1e-5f, vb.size.y);
            var toWorld = Matrix4x4.Translate(rb.center) * Matrix4x4.Scale(Vector3.one * fit) * Matrix4x4.Translate(-vb.center);
            Debug.Log($"[FourSeasons] {folder} body bounds={rb.center}/{rb.size} fit={fit:F3} headBone={headBone.position}");
            var isHead = new bool[bw.Length];
            bool any = false; Bounds hb = default;
            for (int v = 0; v < bw.Length; v++)
            {
                var w = bw[v]; float hw = 0f;
                if (headSet.Contains(w.boneIndex0)) hw += w.weight0;
                if (headSet.Contains(w.boneIndex1)) hw += w.weight1;
                if (headSet.Contains(w.boneIndex2)) hw += w.weight2;
                if (headSet.Contains(w.boneIndex3)) hw += w.weight3;
                if (hw > 0.3f)
                {
                    isHead[v] = true;
                    var wp = toWorld.MultiplyPoint3x4(verts[v]);
                    if (!any) { hb = new Bounds(wp, Vector3.zero); any = true; } else hb.Encapsulate(wp);
                }
            }
            Object.DestroyImmediate(baked);
            if (!any) { Debug.LogWarning("[FourSeasons] no head-weighted vertices for " + folder); return; }

            // 머리 모델 배치: 원래 머리 크기에 맞춤
            var head = (GameObject)PrefabUtility.InstantiatePrefab(headPrefab);
            PrefabUtility.UnpackPrefabInstance(head, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            head.name = "Head_Detail";
            head.transform.rotation = inst.transform.rotation;
            var b = GetBounds(head);
            float sx = hb.size.x / Mathf.Max(0.001f, b.size.x), sy = hb.size.y / Mathf.Max(0.001f, b.size.y);
            float s = Mathf.Lerp(sx, sy, 0.5f) * 1.04f;
            head.transform.localScale *= s;
            b = GetBounds(head);
            head.transform.position += new Vector3(hb.center.x - b.center.x, hb.max.y + hb.size.y * 0.2f - b.max.y, hb.center.z - b.center.z);
            head.transform.SetParent(headBone, true);
            foreach (var r in head.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            Debug.Log($"[FourSeasons] head attached to {headBone.name} ({folder}) origHead={hb.center}/{hb.size} scale={s:F3} newHead={GetBounds(head).center}/{GetBounds(head).size}");

            // 몸 메시에서 원래 머리 삼각형 제거
            string meshPath = $"{dir}/body_nohead.asset";
            AssetDatabase.DeleteAsset(meshPath);
            var m = Object.Instantiate(src);
            m.name = folder + "_body_nohead";
            for (int sm = 0; sm < m.subMeshCount; sm++)
            {
                var tris = m.GetTriangles(sm);
                var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int h = (isHead[tris[i]] ? 1 : 0) + (isHead[tris[i + 1]] ? 1 : 0) + (isHead[tris[i + 2]] ? 1 : 0);
                    if (h >= 1) continue;
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                m.SetTriangles(keep, sm);
            }
            AssetDatabase.CreateAsset(m, meshPath);
            smr.sharedMesh = m;
        }

        /// <summary>
        /// 클립 동안 어깨선 기준으로 몸이 평균적으로 바라보는 방향을 재서, 정면(+Z)에서 벗어난 만큼 되돌릴 각도를 준다.
        /// VARCO 달리기(jog) 클립은 몸이 약 90° 옆을 보고 있어 그대로 쓰면 옆으로 달린다.
        /// </summary>
        static float ClipYawFix(GameObject inst, AnimationClip clip, float start, float end)
        {
            var tr = inst.GetComponentsInChildren<Transform>();
            Transform l = tr.FirstOrDefault(t => t.name.ToLowerInvariant().Contains("leftarm")), r = tr.FirstOrDefault(t => t.name.ToLowerInvariant().Contains("rightarm"));
            if (l == null || r == null) return 0f;
            if (end <= start + 0.05f) { start = 0f; end = clip.length; }
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < 16; i++)
            {
                clip.SampleAnimation(inst, Mathf.Lerp(start, end, i / 15f));
                Vector3 side = inst.transform.InverseTransformDirection(r.position - l.position); side.y = 0f;
                sum += Vector3.Cross(side.normalized, Vector3.up);
            }
            float yaw = Mathf.Atan2(sum.x, sum.z) * Mathf.Rad2Deg;
            // 회전 베기처럼 몸이 한 바퀴 도는 동작은 평균 방향이 의미 없으므로 손대지 않는다
            if (sum.magnitude / 16f < 0.6f || Mathf.Abs(yaw) > 120f) return 0f;
            return Mathf.Abs(yaw) > 12f ? -yaw : 0f;
        }

        /// <summary>클립에서 실제로 움직이는 구간(앞뒤 정지 자세 제외)을 찾는다.</summary>
        static void ActiveWindow(GameObject inst, AnimationClip clip, bool attack, out float start, out float end)
        {
            var bones = inst.GetComponentsInChildren<Transform>();
            const float dt = 1f / 30f;
            int n = Mathf.Max(2, Mathf.CeilToInt(clip.length / dt));
            var energy = new float[n];
            var prev = new Quaternion[bones.Length];
            clip.SampleAnimation(inst, 0f);
            for (int j = 0; j < bones.Length; j++) prev[j] = bones[j].localRotation;
            float max = 0f; int peak = 1;
            for (int i = 1; i < n; i++)
            {
                clip.SampleAnimation(inst, i * dt);
                float s = 0f;
                for (int j = 0; j < bones.Length; j++) { s += Quaternion.Angle(prev[j], bones[j].localRotation); prev[j] = bones[j].localRotation; }
                energy[i] = s;
            }
            var sm = new float[n];
            for (int i = 4; i < n; i++)
            {
                float a = 0f; int c = 0;
                for (int d = -2; d <= 2; d++) { int q = i + d; if (q >= 4 && q < n) { a += energy[q]; c++; } }
                sm[i] = a / Mathf.Max(1, c);
                if (sm[i] > max) { max = sm[i]; peak = i; }
            }
            energy = sm;
            int first = 4, last = n - 1;
            float th = max * 0.15f;
            while (first < n - 1 && energy[first] < th) first++;
            while (last > first && energy[last] < th) last--;
            start = Mathf.Max(0f, (first - 3) * dt);
            end = Mathf.Min(clip.length, (last + 3) * dt);
            if (attack)
            {
                start = Mathf.Max(start, (peak - 18) * dt);
                end = Mathf.Min(end, Mathf.Max(start + 0.6f, (peak + 12) * dt));
            }
        }

        static float YawTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; d.y = 0;
            if (d.sqrMagnitude < 0.0001f) return 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        static float FaceCenterYaw(Vector3 p, float extra = 0f)
        {
            // 모델 정면(-Z)이 중앙(0,0,0)을 향하도록
            Vector3 d = new Vector3(faceC.x - p.x, 0, faceC.z - p.z);
            if (d.sqrMagnitude < 0.01f) return extra;
            return Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg + extra;
        }

        static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static readonly Color WarmLamp = new Color(1f, 0.78f, 0.5f);
        static Color lampColor = WarmLamp;   // 겨울 맵은 푸른 빛
        static void AddLamp(Transform parent, Vector3 pos, float height)
        {
            var root = Place(parent, "lamppost", "Lamp", pos, height, FaceCenterYaw(pos), Col.None, new Color(0.15f, 0.15f, 0.2f));
            var l = new GameObject("LampLight");
            l.transform.SetParent(root.transform, false);
            l.transform.position = pos + Vector3.up * (height * 0.86f);
            var light = l.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lampColor;
            light.intensity = 3.2f;
            light.range = 11f;
            light.shadows = LightShadows.None;
            var bc = root.AddComponent<CapsuleCollider>();
            bc.center = new Vector3(0, height * 0.5f, 0); bc.radius = 0.25f; bc.height = height;
        }

        // ------------------------------------------------------------------ 점유 영역 (겹침 방지)
        static readonly List<Vector4> occ = new List<Vector4>();   // x, z, r
        static void Reserve(Vector3 p, float r) { occ.Add(new Vector4(p.x, p.z, r, 0)); }
        static bool Free(Vector3 p, float r)
        {
            foreach (var o in occ)
            {
                float dx = p.x - o.x, dz = p.z - o.y, rr = r + o.z;
                if (dx * dx + dz * dz < rr * rr) return false;
            }
            return true;
        }
        static Vector2[][] roadsCache;
        static float RoadDist(Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var r in roadsCache) best = Mathf.Min(best, WorldMap.DistToPolyline(new Vector2(p.x, p.z), r));
            return best;
        }

        static int seed = 11;
        static float Rnd() { seed = seed * 1103515245 + 12345; return ((seed >> 8) & 0xFFFF) / 65535f; }
        static float Rnd(float a, float b) { return a + (b - a) * Rnd(); }


        // ------------------------------------------------------------------ 파티클
        static ParticleSystem MakeFx(string name, Transform parent, Material mat, Color c0, Color c1, float sizeMin, float sizeMax,
            float life, float gravity, Vector3 box, float noiseStr, float localY, float spin = 0f, bool world = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, localY, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.prewarm = false;
            main.startLifetime = life;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(c0, c1);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.gravityModifier = gravity;
            main.maxParticles = 4000;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            var noise = ps.noise; noise.enabled = true; noise.strength = noiseStr; noise.frequency = 0.25f; noise.scrollSpeed = 0.35f; noise.damping = true;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            if (spin > 0f)
            {
                var rot = ps.rotationOverLifetime; rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-spin, spin);
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        /// <summary>야영지 모닥불: 작은 불꽃 파티클 + 주황 점광원.</summary>
        static void Campfire(Transform parent, Vector3 pos)
        {
            var root = new GameObject("Campfire");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            var logMat = Lit("CampLog", new Color(0.35f, 0.22f, 0.12f), null, 0.1f);
            for (int i = 0; i < 3; i++)
            {
                var lg = Prim(PrimitiveType.Cylinder, "Log", root.transform, pos + Vector3.up * 0.12f, new Vector3(0.16f, 0.55f, 0.16f), logMat);
                lg.transform.rotation = Quaternion.Euler(90f, i * 60f, 0f);
            }
            var stoneMat = Lit("CampStone", new Color(0.5f, 0.48f, 0.5f), null, 0.1f);
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * Mathf.PI * 2f;
                Prim(PrimitiveType.Sphere, "Stone", root.transform, pos + new Vector3(Mathf.Cos(a), 0.08f, Mathf.Sin(a)) * 0.75f, new Vector3(0.32f, 0.22f, 0.3f), stoneMat);
            }
            var go = new GameObject("Flame");
            go.transform.SetParent(root.transform, false);
            go.transform.position = pos + Vector3.up * 0.2f;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f); main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.15f, 1f), new Color(1f, 0.85f, 0.35f, 1f));
            main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = 26f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.25f;
            sh.rotation = new Vector3(-90f, 0, 0);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.1f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Particle("FireAdd", texSoft, true);
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            var l = new GameObject("FireLight"); l.transform.SetParent(root.transform, false); l.transform.position = pos + Vector3.up * 0.8f;
            var lt = l.AddComponent<Light>(); lt.type = LightType.Point; lt.color = new Color(1f, 0.6f, 0.25f); lt.range = 9f; lt.intensity = 2.6f;
        }

        static LineRenderer MakeRing(string name, Transform parent, int plane, float radius, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.widthMultiplier = width;
            int n = 72;
            lr.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                float c = Mathf.Cos(a) * radius, s = Mathf.Sin(a) * radius;
                Vector3 p = plane == 0 ? new Vector3(c, s, 0) : (plane == 1 ? new Vector3(c, 0, s) : new Vector3(0, c, s));
                lr.SetPosition(i, p);
            }
            lr.sharedMaterial = Unlit("line_white", Color.white);   // 색은 정점 색으로(공유 재질 색이 섞이지 않게)
            lr.startColor = lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            return lr;
        }

        // ------------------------------------------------------------------ 메시

        static Mesh SaveMesh(Mesh m, string name)
        {
            string path = $"{MeshDir}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }


        // ------------------------------------------------------------------ 메인 씬

        // ------------------------------------------------------------------ 미리보기 렌더 (검증용)
        [MenuItem("FourSeasons/Render Previews")]
        public static void RenderPreviews()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var cam = Camera.main;
            var sm = Object.FindFirstObjectByType<SeasonManager>();
            string outDir = "../_previews";
            Directory.CreateDirectory(outDir);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            float[] times = { 1f, 9f, 15f, 21f, 27f, 33f, 38f, 40f };
            foreach (float t in times)
            {
                IntroCinematic.Evaluate(t, out var pos, out var look);
                ShotAt(cam, sm, rt, pos, look, $"{outDir}/intro_{(int)t:00}.png");
            }
            // 광장: 위에서, 분수 앞, 포탈
            ShotAt(cam, sm, rt, new Vector3(0, 150, -95), new Vector3(0, 0, -5), $"{outDir}/plaza_overview.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(0, 5f, -24f), new Vector3(0, 3f, 6f), $"{outDir}/village_start.png");
            ShotAt(cam, sm, rt, new Vector3(18, 22, -50), new Vector3(0, 2, 0), $"{outDir}/village_air.png");
            foreach (var po in Object.FindObjectsByType<Portal>(FindObjectsSortMode.None))
                foreach (var ps in po.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(6f, true, true);
            ShotAt(cam, sm, rt, new Vector3(0, 46, -62), new Vector3(0, 0, 4), $"{outDir}/plaza_hub_angle.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(0, 7, -24), new Vector3(0, 4.6f, 0), $"{outDir}/fountain_front.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(15, 5.5f, -17), new Vector3(0, 4.2f, 0), $"{outDir}/fountain_side.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(0, 2.2f, 31f), new Vector3(0, 1.5f, 46f), $"{outDir}/ground_house.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(0.6f, 1.0f, -10.2f), new Vector3(0, 0.5f, -14f), $"{outDir}/ground_char.png", Vector3.zero);
            ShotAt(cam, sm, rt, new Vector3(-24f, 2.5f, 34f), new Vector3(-30f, 1.8f, 42f), $"{outDir}/ground_tree.png", Vector3.zero);
            { var fall = GameObject.Find("StreamWaterfall"); if (fall != null) { var fp = fall.transform.position; var od = -fall.transform.forward; od.y = 0; od.Normalize(); ShotAt(cam, sm, rt, fp + od * 24f + Vector3.up * 8f, fp + Vector3.down * 4f, $"{outDir}/stream_fall.png", Vector3.zero); ShotAt(cam, sm, rt, fp - od * 14f + Vector3.up * 5f + Vector3.Cross(od, Vector3.up) * 6f, fp - od * 22f, $"{outDir}/stream_bank.png", Vector3.zero); } }
            { var sp = GameObject.Find("SpringPool"); if (sp != null) ShotAt(cam, sm, rt, sp.transform.position + new Vector3(0, 7f, -16f), sp.transform.position, $"{outDir}/stream_source.png", Vector3.zero); }
            for (int s = 0; s < 4; s++)
            {
                var hp = WorldMap.HubPortalPos(s);
                ShotAt(cam, sm, rt, hp * 0.6f + Vector3.up * 4.5f, hp + Vector3.up * 3.6f, $"{outDir}/plaza_portal{s}.png", Vector3.zero);
            }
            // 계절 맵: 전체, 마을, 포탈, 세 사냥터, 성 앞마당
            for (int s = 0; s < 4; s++)
            {
                var o = WorldMap.Origin(s);
                ShotAt(cam, sm, rt, o + new Vector3(0, 330, -170), o + new Vector3(0, 0, 0), $"{outDir}/map{s}_overview.png", o);
                var vc = WorldMap.VillageCenter(s);
                ShotAt(cam, sm, rt, vc + new Vector3(26, 20, -30), vc + new Vector3(0, 1, 0), $"{outDir}/map{s}_village_air.png");
                ShotAt(cam, sm, rt, vc + new Vector3(12, 3.2f, -9), vc + new Vector3(0, 1.5f, 0), $"{outDir}/map{s}_portal.png");
                for (int t = 0; t < 3; t++)
                {
                    var fc = WorldMap.FieldCenter(s, t);
                    var rd = WorldMap.RoadAt(s, 0.25f + 0.25f * t, out var dir2);
                    ShotAt(cam, sm, rt, new Vector3(rd.x, 9f, rd.y) - new Vector3(dir2.x, 0, dir2.y) * 10f, fc + Vector3.up * 1f, $"{outDir}/map{s}_field{t}.png");
                }
                var ct = WorldMap.CourtPos(s); var cpos = WorldMap.CastlePos(s);
                ShotAt(cam, sm, rt, ct + (ct - cpos).normalized * 26f + Vector3.up * 8f, cpos + Vector3.up * 8f, $"{outDir}/map{s}_castle.png");
            }
            // 계절 명소
            foreach (var nm in new[] { "SpringPond", "PinkMeadow", "SummerLake", "GoldenGarden", "FrozenPond" })
            {
                var go = GameObject.Find(nm);
                if (go == null) { Debug.LogWarning("[FourSeasons] feature missing: " + nm); continue; }
                foreach (var ps in go.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(6f, true, true);
                var fb = GetBounds(go);
                Vector3 fcen = new Vector3(fb.center.x, 0f, fb.center.z);
                float ext = Mathf.Max(fb.extents.x, fb.extents.z, 5f);
                Vector3 toward = (WorldMap.Origin(WorldMap.MapIndex(fcen)) - fcen); toward.y = 0; toward = toward.sqrMagnitude > 1f ? toward.normalized : Vector3.back;
                ShotAt(cam, sm, rt, fcen + toward * (ext * 1.7f + 6f) + Vector3.up * (ext * 0.7f + 4f), fcen + Vector3.up * 1.5f, $"{outDir}/feature_{nm}.png", fcen);
            }
            // 플레이어 시작 시점
            var player = Object.FindFirstObjectByType<ThirdPersonController>();
            Vector3 pp = player.transform.position;
            ShotAt(cam, sm, rt, pp + new Vector3(0, 4.2f, -8f), pp + new Vector3(0, 2.5f, 6f), $"{outDir}/play_start.png");
            // 캐릭터 얼굴/전신 (남, 여)
            var gf = Object.FindFirstObjectByType<GameFlow>();
            for (int i = 0; i < gf.characters.Length; i++)
            {
                for (int j = 0; j < gf.characters.Length; j++) if (gf.characters[j] != null) gf.characters[j].transform.parent.gameObject.SetActive(i == j);
                var c = gf.characters[i]; if (c == null) continue;
                var b = GetBounds(c.gameObject);
                var headT = c.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant() == "head" || t.name.ToLowerInvariant().EndsWith("_head") || t.name.ToLowerInvariant().EndsWith(":head"));
                foreach (var dz in new[] { 1f, -1f })
                {
                    string tag = dz > 0 ? "posz" : "negz";
                    var face = headT != null ? headT.position + Vector3.up * 0.08f : new Vector3(b.center.x, b.max.y - b.size.y * 0.1f, b.center.z);
                    ShotAt(cam, sm, rt, face + new Vector3(0, 0.02f, dz * 1.15f), face, $"{outDir}/char{i}_face_{tag}.png", null, 30f);
                    ShotAt(cam, sm, rt, b.center + new Vector3(0.6f, 0.1f, dz * 3.4f), b.center, $"{outDir}/char{i}_body_{tag}.png", null, 40f);
                }
                // 동작 자세 확인 (달리기·베기·스킬): 정면 기울기와 무기 쥔 모습
                foreach (var e in c.entries)
                {
                    if (e.key != "run" && e.key != "slash1" && e.key != "cast") continue;
                    e.clip.SampleAnimation(c.gameObject, Mathf.Lerp(e.start, e.end, 0.45f));
                    if (c.hips != null && Mathf.Abs(e.yawFix) > 0.1f) c.hips.rotation = Quaternion.AngleAxis(e.yawFix, c.transform.up) * c.hips.rotation;
                    ShotAt(cam, sm, rt, b.center + new Vector3(1.2f, 0.3f, 3.6f), b.center, $"{outDir}/char{i}_pose_{e.key}.png", null, 40f);
                    ShotAt(cam, sm, rt, b.center + new Vector3(3.8f, 0.3f, 0.2f), b.center, $"{outDir}/char{i}_pose_{e.key}_side.png", null, 40f);
                }
                if (c.entries.Length > 0) c.entries[0].clip.SampleAnimation(c.gameObject, 0f);
            }
            // NPC
            foreach (var npc in Object.FindObjectsByType<Npc>(FindObjectsSortMode.None))
            {
                var p = npc.transform.position; var f = npc.model.forward;
                ShotAt(cam, sm, rt, p + f * 3.2f + Vector3.up * 1.4f, p + Vector3.up * 1.0f, $"{outDir}/npc_{npc.id}.png", null, 40f);
            }
            cam.fieldOfView = 55f;
            Debug.Log("[FourSeasons] previews written to " + Path.GetFullPath(outDir));
        }

        static void ShotAt(Camera cam, SeasonManager sm, RenderTexture rt, Vector3 pos, Vector3 look, string path, Vector3? focus = null, float fov = 55f)
        {
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((look - pos).normalized);
            sm.focus.position = focus ?? look;
            sm.Apply();
            foreach (var ps in sm.fxRoot.GetComponentsInChildren<ParticleSystem>()) { ps.Simulate(9f, true, true); ps.Play(); }
            Shot(cam, rt, path);
        }

        static void Shot(Camera cam, RenderTexture rt, string path)
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            RenderTexture.active = null;
        }
    }
}
#endif
