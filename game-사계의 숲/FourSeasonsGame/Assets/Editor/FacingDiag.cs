using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FourSeasons.EditorTools
{
    /// <summary>캐릭터 클립별로 몸이 바라보는 방향(어깨선 기준)을 기록한다. 옆으로 달리는 문제 진단용.</summary>
    public static class FacingDiag
    {
        public static void Run()
        {
            foreach (var folder in new[] { "male", "female" })
            {
                string dir = "Assets/Art/Characters/" + folder;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "/idle.glb");
                if (prefab == null) continue;
                var inst = Object.Instantiate(prefab);
                foreach (var k in new[] { "idle", "walk", "run", "slash1", "cast" })
                {
                    var clip = AssetDatabase.LoadAllAssetsAtPath(dir + "/" + k + ".glb").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                    if (clip == null) { Debug.Log($"[DIAG] {folder}/{k} no clip"); continue; }
                    for (int i = 0; i < 3; i++)
                    {
                        float t = clip.length * i / 3f;
                        clip.SampleAnimation(inst, t);
                        Debug.Log($"[DIAG] {folder}/{k} t={t:F2} fwd={Fwd(inst)} hips={Find(inst, "hips")?.rotation.eulerAngles} root={inst.transform.GetChild(0).localRotation.eulerAngles}");
                    }
                }
                Object.DestroyImmediate(inst);
            }
        }

        static Transform Find(GameObject g, string part)
        {
            return g.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.ToLowerInvariant().Contains(part));
        }

        static Vector3 Fwd(GameObject g)
        {
            var tr = g.GetComponentsInChildren<Transform>();
            var l = tr.FirstOrDefault(t => t.name.ToLowerInvariant().Contains("leftarm") || t.name.ToLowerInvariant().Contains("leftshoulder") || t.name.ToLowerInvariant().Contains("l_upperarm"));
            var r = tr.FirstOrDefault(t => t.name.ToLowerInvariant().Contains("rightarm") || t.name.ToLowerInvariant().Contains("rightshoulder") || t.name.ToLowerInvariant().Contains("r_upperarm"));
            if (l == null || r == null) return Vector3.zero;
            var side = r.position - l.position; side.y = 0;
            return Vector3.Cross(side.normalized, Vector3.up);
        }
    }
}
