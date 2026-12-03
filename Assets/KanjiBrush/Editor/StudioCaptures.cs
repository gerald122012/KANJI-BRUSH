using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KanjiBrush.Editor
{
    // Takes screenshots of every zone from fixed viewpoints, to compare visual changes.
    // From the menu (Kanji Brush > Capturas de las zonas) or in batch mode:
    // Unity.exe -batchmode -projectPath <proyecto> -executeMethod KanjiBrush.Editor.StudioCaptures.Run -captureDir <carpeta>
    [InitializeOnLoad]
    public static class StudioCaptures
    {
        const string DirKey = "KanjiBrush.CaptureDir";
        const string BatchKey = "KanjiBrush.CaptureBatch";
        static int frames;
        static double startTime;
        static int shot;
        static bool entered;

        struct View
        {
            public string name;
            public Vector3 position, target;
            public int station; // >= 0: writing view of that sheet
            public bool screen, celebrate; // screen: whole Game view with the interface (needs the editor window)
            public View(string name, Vector3 position, Vector3 target, int station = -1, bool screen = false, bool celebrate = false)
            { this.name = name; this.position = position; this.target = target; this.station = station; this.screen = screen; this.celebrate = celebrate; }
        }

        static readonly View[] Views =
        {
            new View("1_sala", new Vector3(1.9f, 1.65f, -1.15f), new Vector3(-.5f, 1f, .7f)),
            new View("2_puerta", new Vector3(-1.2f, 1.6f, .35f), new Vector3(-1.2f, 1.25f, -1.4f)),
            new View("3_jardin", new Vector3(3.1f, 1.7f, -.4f), new Vector3(8.5f, 1.2f, 1.5f)),
            new View("4_jardin_arbol", new Vector3(2.9f, 1.6f, -.2f), new Vector3(4.6f, 1.6f, -1.2f)),
            new View("5_templo", new Vector3(-2.9f, 1.7f, -.4f), new Vector3(-8.5f, 1.4f, 1.5f)),
            new View("6_templo_linterna", new Vector3(-3.2f, 1.5f, -1.3f), new Vector3(-4.9f, 1.2f, -2.6f)),
            new View("7_escribir_puerta", Vector3.zero, Vector3.zero, 1),
            // With the interface: only when the editor has a window (not -batchmode).
            new View("8_interfaz_explorar", new Vector3(-1.2f, 1.6f, -.2f), new Vector3(-1.2f, 1.3f, -1.4f), -1, true),
            new View("9_interfaz_escribir", Vector3.zero, Vector3.zero, 1, true),
            new View("10_sello_aprobado", Vector3.zero, Vector3.zero, 1, true, true),
        };
        static int phase;

        static StudioCaptures()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(DirKey, "")))
                EditorApplication.update += Tick;
        }

        [MenuItem("Kanji Brush/Capturas de las zonas")]
        static void FromMenu() => Begin(Path.GetFullPath("Capturas"), false);

        public static void Run()
        {
            string dir = Path.GetFullPath("Capturas");
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-captureDir") dir = args[i + 1];
            Begin(dir, true);
        }

        static void Begin(string dir, bool batch)
        {
            Directory.CreateDirectory(dir);
            SessionState.SetString(DirKey, dir);
            SessionState.SetBool(BatchKey, batch);
            EditorSceneManager.OpenScene("Assets/KanjiBrush/Scenes/BrushDesktop.unity");
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            if (!Application.isBatchMode)
            {
                // A big Game view, so the interface shots look like the real game window.
                var gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                gameView.maximized = true;
            }
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            frames++;
            if (frames == 1) { startTime = EditorApplication.timeSinceStartup; shot = 0; }
            // Let the world build and settle a little between shots.
            if (EditorApplication.timeSinceStartup - startTime < 2 + shot * 1.5) return;
            var studio = Object.FindFirstObjectByType<BrushStudio>();
            var camera = Camera.main;
            if (studio == null || camera == null) return;
            while (shot < Views.Length && Views[shot].screen && Application.isBatchMode) shot++;
            if (shot < Views.Length)
            {
                var view = Views[shot];
                if (view.screen) { ScreenShot(studio, camera, view); return; }
                if (view.station >= 0 && !entered)
                {
                    // Sit at the sheet first and let the example play for a moment.
                    Invoke(studio, "EnterStation", Stations(studio)[view.station]);
                    entered = true;
                    startTime += 6;
                    return;
                }
                Capture(studio, camera, view);
                entered = false;
                shot++;
                return;
            }
            Finish();
        }

        // Steps: set up the view, wait, ask Unity for a Game view screenshot, wait for it to be written.
        static void ScreenShot(BrushStudio studio, Camera camera, View view)
        {
            string path = Path.Combine(SessionState.GetString(DirKey, "Capturas"), view.name + ".png");
            switch (phase)
            {
                case 0:
                    if (view.station >= 0) Invoke(studio, "EnterStation", Stations(studio)[view.station]);
                    else camera.transform.SetPositionAndRotation(view.position, Quaternion.LookRotation(view.target - view.position));
                    startTime += view.station >= 0 ? 6 : 1;
                    phase = view.celebrate ? 1 : 2;
                    return;
                case 1:
                    // Pretend the kanji was approved and catch the seal right after it lands.
                    typeof(BrushStudio).GetMethod("Celebrate", Flags)?.Invoke(studio, null);
                    startTime += .55;
                    phase = 2;
                    return;
                case 2:
                    ScreenCapture.CaptureScreenshot(path);
                    startTime += 1;
                    phase = 3;
                    return;
                default:
                    if (view.station >= 0) Invoke(studio, "SetPractice", false);
                    phase = 0;
                    shot++;
                    return;
            }
        }

        static void Capture(BrushStudio studio, Camera camera, View view)
        {
            if (view.station < 0)
                camera.transform.SetPositionAndRotation(view.position, Quaternion.LookRotation(view.target - view.position));
            const int width = 1280, height = 720;
            var target = new RenderTexture(width, height, 24);
            var rect = camera.rect;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            camera.rect = rect;
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            string dir = SessionState.GetString(DirKey, "Capturas");
            File.WriteAllBytes(Path.Combine(dir, view.name + ".png"), image.EncodeToPNG());
            Object.DestroyImmediate(image);
            target.Release();
            Object.DestroyImmediate(target);
            if (view.station >= 0) Invoke(studio, "SetPractice", false);
        }

        const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        static System.Collections.IList Stations(BrushStudio studio) =>
            (System.Collections.IList)typeof(BrushStudio).GetField("stations", Flags).GetValue(studio);

        static void Invoke(BrushStudio studio, string method, object argument) =>
            typeof(BrushStudio).GetMethod(method, Flags).Invoke(studio, new[] { argument });

        static void Finish()
        {
            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.EraseString(DirKey);
            EditorApplication.update -= Tick;
            frames = 0;
            Debug.Log("Kanji Brush: capturas guardadas.");
            if (batch) EditorApplication.Exit(0);
            else EditorApplication.ExitPlaymode();
        }
    }
}
