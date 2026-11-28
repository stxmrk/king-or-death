using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace KingOrDeath.Editor
{
    public static class PrototypeBuilder
    {
        const string UiRoot = "Assets/_Game/UI";
        static readonly string[] Scenes =
        {
            "Assets/_Game/Scenes/MainMenu.unity",
            "Assets/_Game/Scenes/Frontier.unity",
            "Assets/_Game/Scenes/StoneFord.unity",
        };

        static PanelSettings Panel()
        {
            string path = UiRoot + "/PanelSettings.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
            if (!panel)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, path);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(UiRoot + "/Theme.tss");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1600, 900);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1; // scale by height, like the IMGUI HUD
            EditorUtility.SetDirty(panel);
            return panel;
        }

        static GameObject Document(string name, string uxml, float order = 0)
        {
            var go = GameObject.Find(name);
            if (!go)
                go = new GameObject(name);
            // Unity's fake-null breaks ??, so test explicitly.
            var doc = go.GetComponent<UIDocument>();
            if (!doc)
                doc = go.AddComponent<UIDocument>();
            doc.panelSettings = Panel();
            doc.sortingOrder = order;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UiRoot + "/" + uxml);
            return go;
        }

        public static void AddPauseMenu() // and the HUD under it
        {
            var hud = Document("Hud", "Hud.uxml");
            if (!hud.GetComponent<Hud>())
                hud.AddComponent<Hud>();
            var go = Document("PauseMenu", "PauseMenu.uxml", 10);
            if (!go.GetComponent<PauseMenu>())
                go.AddComponent<PauseMenu>();
        }

        [MenuItem("KING OR DEATH/Rebuild menu scene and pause menu")]
        public static void BuildShell()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(UnityEngine.Camera), typeof(AudioListener));
            cam.tag = "MainCamera";
            var c = cam.GetComponent<UnityEngine.Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(.055f, .075f, .078f);
            Document("MainMenu", "MainMenu.uxml").AddComponent<MainMenu>();
            EditorSceneManager.SaveScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene(),
                Scenes[0]
            );
            EditorSceneManager.OpenScene(Scenes[1]);
            AddPauseMenu();
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorBuildSettings.scenes = Scenes
                .Select(s => new EditorBuildSettingsScene(s, true))
                .ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("KING OR DEATH MENU SCENE READY");
        }

        public static void BuildDeliverables()
        {
            FrontierBuilder.Build();
            BuildShell();
            Screenshot();
            BuildWindows();
        }

        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(
                new BuildPlayerOptions
                {
                    scenes = Scenes,
                    locationPathName = "Builds/Windows/KingOrDeath.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                }
            );
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("Windows build failed: " + report.summary.result);
            Debug.Log("KING OR DEATH WINDOWS BUILD SUCCEEDED");
        }

        public static void Screenshot()
        {
            EditorSceneManager.OpenScene(Scenes[1]);
            var camera = UnityEngine.Camera.main;
            var rt = new RenderTexture(1920, 1080, 24);
            camera.targetTexture = rt;
            camera.Render();
            camera.Render();
            camera.Render();
            RenderTexture.active = rt;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            Directory.CreateDirectory("Docs/Screenshots");
            File.WriteAllBytes("Docs/Screenshots/UnityScene.png", image.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(image);
            Debug.Log("UNITY SCENE SCREENSHOT SAVED");
        }
    }
}
