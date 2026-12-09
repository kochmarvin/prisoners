using UnityEditor;

namespace ProjectPrison.EditorTools
{
    /// <summary>macOS development build used by Tools/run_multiprocess_test.sh.</summary>
    public static class DevBuild
    {
        [MenuItem("Project Prison/macOS Development Build")]
        public static string Mac()
        {
            var options = new BuildPlayerOptions
            {
                scenes = new[]
                {
                    "Assets/_ProjectPrison/Scenes/Bootstrap.unity",
                    "Assets/_ProjectPrison/Scenes/MainMenu.unity",
                    "Assets/_ProjectPrison/Scenes/Lobby.unity",
                    "Assets/_ProjectPrison/Scenes/Prison_Prototype.unity",
                },
                locationPathName = "Builds/macOS/ProjectPrison.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development,
            };
            var report = BuildPipeline.BuildPlayer(options);
            return report.summary.result + " errors=" + report.summary.totalErrors;
        }
    }
}
