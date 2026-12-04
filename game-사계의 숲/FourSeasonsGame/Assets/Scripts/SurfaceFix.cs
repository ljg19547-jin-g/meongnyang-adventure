using System.Collections.Generic;
using UnityEngine;

namespace FourSeasons
{
    /// <summary>
    /// VARCO 모델은 한쪽 면만 그려지는 얇은 면(잎, 치마, 지붕 모서리 등)이 있어 뒤에서 보면 구멍처럼 보인다.
    /// 씬이 시작될 때 모든 재질을 양면 렌더링으로 바꾼다. 나중에 생성되는 오브젝트는 Apply로 처리한다.
    /// </summary>
    public class SurfaceFix : MonoBehaviour
    {
        static readonly HashSet<Material> done = new HashSet<Material>();

        void Awake()
        {
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Fix(r);
            Debug.Log("[FourSeasons] SurfaceFix: two-sided materials=" + changed + " / checked=" + done.Count);
        }
        static int changed;

        public static void Apply(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) Fix(r);
        }

        static void Fix(Renderer r)
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return;
            // 얇은 면은 그림자도 양면으로(빛이 지붕·잎 틈으로 새지 않게)
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || m.shader == null || !done.Add(m)) continue;
                var sh = m.shader;
                for (int i = 0; i < sh.GetPropertyCount(); i++)
                {
                    if (sh.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Float &&
                        sh.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Range) continue;
                    string n = sh.GetPropertyName(i);
                    if (n == "_Cull" || n == "_CullMode") { m.SetFloat(n, 0f); changed++; }
                }
            }
        }
    }
}
