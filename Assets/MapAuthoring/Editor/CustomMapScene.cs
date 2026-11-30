using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KingOrDeath.Mapping.Editor {
    // The custom-map match scene: every match system, HUD, pause menu, water, camera and sun, but no world.
    // CustomMapLoader builds the world from the player's .kodmap when the scene starts. Safe to re-run.
    public static class CustomMapScene {
        public const string Path = "Assets/_Game/Scenes/" + SaveSystem.CustomMapScene + ".unity";

        [MenuItem("KING OR DEATH/Build custom-map match scene")]
        public static void Build() {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var home = new Vector3(128, 0, 128);
            var (level, session, _) = KingOrDeath.Editor.LevelBuilder.Systems("CUSTOM MAP", null, 256, home);
            level.bounds = new Rect(0, 0, 256, 256);
            session.posts = new Outpost[0];
            level.gameObject.AddComponent<CustomMapLoader>();
            KingOrDeath.Editor.LevelBuilder.AddWater(256);
            KingOrDeath.Editor.LevelBuilder.AddCameraAndLight(home);
            KingOrDeath.Editor.LevelBuilder.SaveScene(Path);
            Debug.Log("CUSTOM MAP SCENE READY");
        }
    }
}
