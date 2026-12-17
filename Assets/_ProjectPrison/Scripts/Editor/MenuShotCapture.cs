using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectPrison.EditorTools
{
    /// <summary>
    /// Renders the main menu backdrop shots from the real prison map (Resources/MenuShots, shown by MenuBackdrop).
    /// Re-run after map changes: Project Prison/Capture Menu Shots.
    /// </summary>
    public static class MenuShotCapture
    {
        public const string OutputFolder = "Assets/_ProjectPrison/Resources/MenuShots";

        public static readonly (string name, Vector3 position, Vector3 lookAt, float fov)[] Shots =
        {
            ("01_Zellentrakt", new Vector3(-18f, 26f, 6f), new Vector3(-62f, 0f, -36f), 50f),
            ("02_Zellenfluegel", new Vector3(-101f, 1.75f, -23.6f), new Vector3(-70f, 1.3f, -24.2f), 60f),
            ("03_Zelle", new Vector3(-88.9f, 1.6f, -15.4f), new Vector3(-88.4f, 1.2f, -22f), 62f),
            ("04_Elektrischer_Stuhl", new Vector3(-66.2f, 4.75f, -22.6f), new Vector3(-62.8f, 3.9f, -20.9f), 55f),
            ("05_Kantine", new Vector3(4.2f, 2.3f, 25.4f), new Vector3(20f, 0.7f, 13f), 62f),
            ("06_Hof", new Vector3(-82f, 7f, 47f), new Vector3(-105f, 0f, 14f), 55f),
            ("07_Haupttor", new Vector3(-4f, 2.2f, 92f), new Vector3(-11f, 2.5f, 74f), 55f),
            ("08_Werkstatt", new Vector3(5.2f, 1.75f, 51.2f), new Vector3(20f, 0.8f, 40.5f), 60f),
        };

        [MenuItem("Project Prison/Capture Menu Shots")]
        public static void CaptureMenu() => Debug.Log(Capture(1920, 1080));

        public static string Capture(int width, int height, string folder = OutputFolder)
        {
            if (EditorSceneManager.GetActiveScene().path != PrisonMapBuilder.ScenePath)
                EditorSceneManager.OpenScene(PrisonMapBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(folder);
            foreach (var shot in Shots)
                File.WriteAllBytes(Path.Combine(folder, shot.name + ".png"), Render(shot.position, shot.lookAt, shot.fov, width, height).EncodeToPNG());
            if (folder.StartsWith("Assets/"))
            {
                AssetDatabase.Refresh();
                foreach (var shot in Shots)
                {
                    var importer = (TextureImporter)AssetImporter.GetAtPath($"{folder}/{shot.name}.png");
                    if (importer == null) continue;
                    importer.mipmapEnabled = false;
                    importer.maxTextureSize = 2048;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }
            }
            return $"captured {Shots.Length} shots to {folder}";
        }

        public static Texture2D Render(Vector3 position, Vector3 lookAt, float fov, int width, int height)
        {
            var go = new GameObject("__MenuShotCamera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 800f;
                go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
                go.transform.position = position;
                go.transform.LookAt(lookAt);
                var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.aspect = width / (float)height;
                cam.Render();
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = previous;
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                return tex;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
