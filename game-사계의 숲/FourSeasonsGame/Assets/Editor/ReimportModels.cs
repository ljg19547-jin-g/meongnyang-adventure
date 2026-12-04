using UnityEditor;
using UnityEngine;

namespace FourSeasons.EditorTools
{
    public static class ReimportModels
    {
        public static void Run()
        {
            var guids = AssetDatabase.FindAssets("", new[] { "Assets/Art/Models" });
            foreach (var g in guids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (p.EndsWith(".glb")) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[FourSeasons] Reimported models, RP=" + UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline);
        }

        /// <summary>캐릭터 GLB의 애니메이션을 Legacy 방식으로 다시 가져온다(Animation 컴포넌트로 재생하기 위해).</summary>
        public static void CharactersLegacy()
        {
            var guids = AssetDatabase.FindAssets("", new[] { "Assets/Art/Characters" });
            int n = 0;
            foreach (var g in guids)
            {
                var p = AssetDatabase.GUIDToAssetPath(g);
                if (!p.EndsWith(".glb")) continue;
                var imp = AssetImporter.GetAtPath(p);
                if (imp == null) continue;
                var so = new SerializedObject(imp);
                var prop = so.FindProperty("importSettings.animationMethod");
                if (prop == null) { Debug.LogWarning("[FourSeasons] no animationMethod on " + p + " (" + imp.GetType() + ")"); continue; }
                prop.intValue = 1; // AnimationMethod.Legacy
                var nm = so.FindProperty("importSettings.nodeNameMethod");
                if (nm != null) nm.intValue = 1; // OriginalUnique
                var mip = so.FindProperty("importSettings.generateMipMaps");
                if (mip != null) mip.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                imp.SaveAndReimport();
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[FourSeasons] characters set to legacy: " + n);
        }
    }
}
