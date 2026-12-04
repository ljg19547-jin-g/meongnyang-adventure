using UnityEditor;
using UnityEngine;

namespace FourSeasons.EditorTools
{
    public static class BuildWindows
    {
        [MenuItem("FourSeasons/Build Windows Player")]
        public static void Build()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Main.unity" },
                locationPathName = "../Build/SeasonsGarden.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var r = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[FourSeasons] Build " + r.summary.result + " size=" + r.summary.totalSize);
        }
    }
}
