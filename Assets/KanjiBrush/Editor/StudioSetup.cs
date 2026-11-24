using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KanjiBrush.Editor
{
    [InitializeOnLoad]
    public static class StudioSetup
    {
        const string Folder = "Assets/KanjiBrush/Scenes/";
        static StudioSetup() { EditorApplication.delayCall += EnsureScenes; }

        static void EnsureScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (!System.IO.File.Exists(Folder + "BrushDesktop.unity")) Create(false);
            if (!System.IO.File.Exists(Folder + "BrushVR.unity")) Create(true);
        }

        static void Create(bool vr)
        {
            var active = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var root = new GameObject("Kanji Brush Studio");
            SceneManager.MoveGameObjectToScene(root, scene);
            var studio = root.AddComponent<BrushStudio>();
            studio.virtualReality = vr;
            studio.xrRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Variant.prefab");
            if (vr && studio.xrRigPrefab == null) Debug.LogError("Kanji Brush: no se encontro el prefab XR de la plantilla.");
            EditorSceneManager.SaveScene(scene, Folder + (vr ? "BrushVR.unity" : "BrushDesktop.unity"));
            if (active.IsValid()) SceneManager.SetActiveScene(active);
            EditorSceneManager.CloseScene(scene, true);
        }

        [MenuItem("Kanji Brush/Abrir prueba de escritorio")]
        static void OpenDesktop() { Open(false); }
        [MenuItem("Kanji Brush/Abrir prueba VR")]
        static void OpenVR() { Open(true); }
        static void Open(bool vr)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureScenes();
            EditorSceneManager.OpenScene(Folder + (vr ? "BrushVR.unity" : "BrushDesktop.unity"));
        }
    }
}
