using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FourSeasons
{
    /// <summary>
    /// 맵 바닥 전체에 실사풍 잔디를 깐다. 맵이 넓어서 카메라 주변(farRadius)만 8m 칸 단위로
    /// 풀 덤불 위치를 만들어 GPU 인스턴싱으로 그린다. 길·물·바닥돌 자리는 맵마다 미리 구운
    /// 마스크(R: 밀도, G: 키)를 보고 비운다. 가까운 칸은 촘촘한 덤불, 먼 칸은 성긴 덤불.
    /// </summary>
    public class GrassField : MonoBehaviour
    {
        [System.Serializable]
        public class MapGrass
        {
            public Texture2D mask;
            public Vector2 halfExtent;
            public Color baseColor = new Color(0.1f, 0.18f, 0.05f);
            public Color tipColor = new Color(0.45f, 0.64f, 0.22f);
            public Color dryColor = new Color(0.68f, 0.64f, 0.34f);
            public float dryAmount = 0.2f;
            public float height = 0.22f;
            public float density = 1f;
            public float wind = 0.1f;
        }

        public Mesh nearMesh, farMesh;
        public Material material;
        public MapGrass[] maps;
        public Transform pusher;
        public float spacing = 0.3f;
        public float cellSize = 8f;
        public float nearRadius = 16f;
        public float farRadius = 40f;
        public const float MaskTexel = 0.5f;

        class Cell { public Matrix4x4[] near, far; public Bounds bounds; }

        readonly Dictionary<long, Cell> cache = new Dictionary<long, Cell>();
        readonly Plane[] planes = new Plane[6];
        MaterialPropertyBlock[] blocks;
        Color32[][] maskPx;
        int[] maskW, maskH;
        int lastMap = -1;
        static readonly int PusherId = Shader.PropertyToID("_GrassPusher");

        public int DrawnInstances { get; private set; }

        void Awake()
        {
            int n = maps != null ? maps.Length : 0;
            blocks = new MaterialPropertyBlock[n];
            maskPx = new Color32[n][];
            maskW = new int[n]; maskH = new int[n];
            if (material != null) material.enableInstancing = true;
            for (int i = 0; i < n; i++)
            {
                var g = maps[i];
                var b = new MaterialPropertyBlock();
                b.SetColor("_BaseColor", g.baseColor);
                b.SetColor("_TipColor", g.tipColor);
                b.SetColor("_DryColor", g.dryColor);
                b.SetFloat("_DryAmount", g.dryAmount);
                b.SetFloat("_Wind", g.wind);
                b.SetFloat("_FadeStart", farRadius - 12f);
                b.SetFloat("_FadeEnd", farRadius - 1f);
                b.SetFloat("_Translucency", 0.55f);
                blocks[i] = b;
            }
        }

        bool EnsureMask(int m)
        {
            if (maskPx[m] != null) return true;
            var t = maps[m].mask;
            if (t == null || !t.isReadable) return false;
            maskPx[m] = t.GetPixels32();
            maskW[m] = t.width; maskH[m] = t.height;
            return true;
        }

        /// <summary>마스크를 양선형으로 읽는다. 밀도(0~1)와 키 배율(0~1.5).</summary>
        void SampleMask(int m, float lx, float lz, out float dens, out float hgt)
        {
            var g = maps[m];
            float fx = (lx + g.halfExtent.x) / MaskTexel - 0.5f, fz = (lz + g.halfExtent.y) / MaskTexel - 0.5f;
            int w = maskW[m], h = maskH[m];
            int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, tz = fz - z0;
            float d = 0f, hh = 0f;
            for (int k = 0; k < 4; k++)
            {
                int xi = x0 + (k & 1), zi = z0 + (k >> 1);
                float wgt = ((k & 1) == 1 ? tx : 1f - tx) * ((k >> 1) == 1 ? tz : 1f - tz);
                if (xi < 0 || zi < 0 || xi >= w || zi >= h) continue;
                var c = maskPx[m][zi * w + xi];
                d += c.r * wgt; hh += c.g * wgt;
            }
            dens = d / 255f; hgt = hh / 255f * 1.5f;
        }

        static float Hash(int x, int z, int salt)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xffffff) / 16777216f;
        }

        Cell BuildCell(int m, int cx, int cz)
        {
            var g = maps[m];
            Vector3 o = WorldMap.Origin(m);
            float y = o.y + 0.02f;
            int per = Mathf.RoundToInt(cellSize / spacing);
            float sp = cellSize / per;
            var near = new List<Matrix4x4>(per * per);
            var far = new List<Matrix4x4>(per * per / 2);
            float maxH = 0f;
            for (int i = 0; i < per; i++)
                for (int j = 0; j < per; j++)
                {
                    int gx = cx * per + i, gz = cz * per + j;
                    float lx = (gx + Hash(gx, gz, 1)) * sp, lz = (gz + Hash(gx, gz, 2)) * sp;
                    SampleMask(m, lx, lz, out float dens, out float hgt);
                    dens *= g.density;
                    if (dens <= 0.02f || Hash(gx, gz, 3) > dens) continue;
                    float r = Hash(gx, gz, 4);
                    float hh = g.height * Mathf.Max(0.35f, hgt) * (0.7f + 0.6f * r);
                    float sxz = 0.85f + 0.35f * Hash(gx, gz, 5);
                    var rot = Quaternion.Euler(0f, Hash(gx, gz, 6) * 360f, 0f);
                    var pos = new Vector3(o.x + lx, y, o.z + lz);
                    near.Add(Matrix4x4.TRS(pos, rot, new Vector3(sxz, hh, sxz)));
                    if (Hash(gx, gz, 7) < 0.5f) far.Add(Matrix4x4.TRS(pos, rot, new Vector3(sxz * 1.35f, hh, sxz * 1.35f)));
                    maxH = Mathf.Max(maxH, hh);
                }
            var c = new Cell { near = near.ToArray(), far = far.ToArray() };
            var center = new Vector3(o.x + (cx + 0.5f) * cellSize, y + maxH * 0.5f, o.z + (cz + 0.5f) * cellSize);
            c.bounds = new Bounds(center, new Vector3(cellSize + 1f, maxH + 0.6f, cellSize + 1f));
            return c;
        }

        void LateUpdate()
        {
            DrawnInstances = 0;
            var cam = Camera.main;
            if (cam == null || maps == null || material == null || nearMesh == null) return;
            if (pusher != null) Shader.SetGlobalVector(PusherId, new Vector4(pusher.position.x, pusher.position.y, pusher.position.z, 0.75f));

            Vector3 cp = cam.transform.position;
            int m = WorldMap.MapIndex(cp);
            if (m < 0 || m >= maps.Length || !EnsureMask(m)) return;
            if (m != lastMap) { cache.Clear(); lastMap = m; }
            if (cache.Count > 700) cache.Clear();

            Vector3 o = WorldMap.Origin(m);
            float groundY = o.y + 0.02f;
            float camH = Mathf.Abs(cp.y - groundY);
            if (camH >= farRadius) return;
            float reach = Mathf.Sqrt(farRadius * farRadius - camH * camH);
            GeometryUtility.CalculateFrustumPlanes(cam, planes);

            var g = maps[m];
            float lx = cp.x - o.x, lz = cp.z - o.z;
            int c0x = Mathf.FloorToInt((lx - reach) / cellSize), c1x = Mathf.FloorToInt((lx + reach) / cellSize);
            int c0z = Mathf.FloorToInt((lz - reach) / cellSize), c1z = Mathf.FloorToInt((lz + reach) / cellSize);
            int minX = Mathf.FloorToInt(-g.halfExtent.x / cellSize), maxX = Mathf.FloorToInt(g.halfExtent.x / cellSize);
            int minZ = Mathf.FloorToInt(-g.halfExtent.y / cellSize), maxZ = Mathf.FloorToInt(g.halfExtent.y / cellSize);
            float half = cellSize * 0.70711f;

            var rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                matProps = blocks[m],
                layer = gameObject.layer,
            };

            for (int cx = Mathf.Max(c0x, minX); cx <= Mathf.Min(c1x, maxX); cx++)
                for (int cz = Mathf.Max(c0z, minZ); cz <= Mathf.Min(c1z, maxZ); cz++)
                {
                    float ccx = (cx + 0.5f) * cellSize, ccz = (cz + 0.5f) * cellSize;
                    float dxz = new Vector2(ccx - lx, ccz - lz).magnitude;
                    float d3 = Mathf.Sqrt(Mathf.Max(0f, dxz - half) * Mathf.Max(0f, dxz - half) + camH * camH);
                    if (d3 > farRadius) continue;
                    long key = ((long)(cx + 10000) << 20) | (long)(cz + 10000);
                    if (!cache.TryGetValue(key, out var cell)) { cell = BuildCell(m, cx, cz); cache[key] = cell; }
                    if (cell.near.Length == 0 || !GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
                    bool isNear = d3 < nearRadius;
                    var arr = isNear ? cell.near : cell.far;
                    if (arr.Length == 0) continue;
                    rp.worldBounds = cell.bounds;
                    var mesh = isNear || farMesh == null ? nearMesh : farMesh;
                    for (int s = 0; s < arr.Length; s += 1023)
                        Graphics.RenderMeshInstanced(rp, mesh, 0, arr, Mathf.Min(1023, arr.Length - s), s);
                    DrawnInstances += arr.Length;
                }
        }
    }
}
