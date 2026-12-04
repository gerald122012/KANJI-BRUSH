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
            public string setup; // something to prepare first: tinta, album, vivos, noche
            public View(string name, Vector3 position, Vector3 target, int station = -1, bool screen = false, bool celebrate = false, string setup = null)
            { this.name = name; this.position = position; this.target = target; this.station = station; this.screen = screen; this.celebrate = celebrate; this.setup = setup; }
        }

        static readonly View[] Views =
        {
            // Title screen, pause menu and options (need the editor window).
            new View("0a_titulo", Vector3.zero, Vector3.zero, -1, true, false, "titulo"),
            new View("0b_pausa", Vector3.zero, Vector3.zero, -1, true, false, "pausa"),
            new View("0c_opciones", Vector3.zero, Vector3.zero, -1, true, false, "opciones"),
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
            // Ink running out (kasure) and the album; both need the editor window.
            new View("11_tinta_seca", Vector3.zero, Vector3.zero, -1, true, false, "tinta"),
            new View("12_album", Vector3.zero, Vector3.zero, -1, true, false, "album"),
            // The goal: the sensei, the exam bell, an exam and the diploma.
            new View("12a_sensei", new Vector3(-.5f, 1.6f, .5f), new Vector3(-1.75f, 1.0f, 1.7f), -1, true, false, "sensei"),
            new View("12b_campana", new Vector3(-6.0f, 1.7f, .6f), new Vector3(-7.2f, 1.5f, -3.0f)),
            new View("12c_examen", Vector3.zero, Vector3.zero, -1, true, false, "examen"),
            new View("12d_diploma", Vector3.zero, Vector3.zero, -1, true, false, "diploma"),
            // Kanji that come alive: the reactions are played only for these shots (nothing is saved).
            new View("13_vivo_puerta", new Vector3(.3f, 1.65f, .4f), new Vector3(-1.3f, 1.0f, -2.6f), -1, false, false, "vivos"),
            new View("14_vivo_estanque_koi", new Vector3(-1.2f, 1.7f, -1.2f), new Vector3(.3f, 0, -3.3f)),
            new View("15_vivo_arbol_piedras", new Vector3(3.0f, 1.9f, 1.6f), new Vector3(6.5f, 1.8f, -2.2f)),
            new View("16_vivo_aves_montana", new Vector3(6f, 1.6f, -2f), new Vector3(7f, 5f, 14f)),
            new View("17_vivo_linterna_fuego", new Vector3(-3.9f, 1.7f, -.8f), new Vector3(-4.9f, 1.4f, -2.6f)),
            new View("18_vivo_fuente", new Vector3(-5.6f, 1.5f, 2.6f), new Vector3(-6.8f, 1.1f, 4.4f)),
            new View("19_vivo_velas_mesa", new Vector3(.2f, 1.35f, .1f), new Vector3(-.62f, .9f, 1.08f)),
            // Ema wishes and their rewards (scores are set only for a moment and then restored).
            new View("19a_ema_deseos", new Vector3(-4.4f, 1.75f, 2.5f), new Vector3(-6.0f, 1.65f, 2.5f), -1, false, false, "ema"),
            new View("19b_lluvia_piedra_secreta", new Vector3(-3.6f, 1.65f, 2.2f), new Vector3(-4.9f, 1.2f, 4.9f)),
            new View("19c_yozakura_hana", new Vector3(-8.6f, 1.6f, .1f), new Vector3(-9.6f, 1.7f, -3.0f)),
            new View("19d_escribir_ema", Vector3.zero, Vector3.zero, -1, true, false, "emaescribir"),
            new View("19e_interfaz_lluvia", new Vector3(-4.4f, 1.75f, 2.5f), new Vector3(-6.0f, 1.65f, 2.5f), -1, true),
            // Feeding the koi, and an exam using their blessing (the example shows once).
            new View("19f_koi_comida", new Vector3(1.0f, 1.45f, -1.7f), new Vector3(.2f, 0, -2.8f), -1, false, false, "koi"),
            new View("19g_examen_bendicion", Vector3.zero, Vector3.zero, -1, true, false, "examenkoi"),
            new View("20_noche_jardin", new Vector3(3.1f, 1.7f, -.4f), new Vector3(8.5f, 1.6f, 1.5f), -1, false, false, "noche"),
            new View("21_noche_templo", new Vector3(-2.9f, 1.7f, -.4f), new Vector3(-8.5f, 1.6f, 1.5f)),
            new View("22_noche_estanque", new Vector3(-1.2f, 1.7f, -1.2f), new Vector3(.3f, 0, -3.3f)),
        };
        static bool setupDone;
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
                // The game starts on the title screen: close it for every other view.
                if (view.setup != "titulo" && (bool)typeof(BrushStudio).GetField("titleOpen", Flags).GetValue(studio))
                    typeof(BrushStudio).GetMethod("CloseTitle", Flags).Invoke(studio, null);
                if (!string.IsNullOrEmpty(view.setup) && !setupDone)
                {
                    Setup(studio, view.setup);
                    setupDone = true;
                    startTime += view.setup == "noche" ? 5.5 : view.setup == "vivos" || view.setup == "ema" ? 4 : view.setup == "emaescribir" ? 6 : view.setup == "koi" ? 4 : view.setup == "examenkoi" ? 2.5 : 1.5;
                    return;
                }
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
                setupDone = false;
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
                    else if (view.position != Vector3.zero) camera.transform.SetPositionAndRotation(view.position, Quaternion.LookRotation(view.target - view.position));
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
                    if (view.station >= 0 || view.setup == "tinta") Invoke(studio, "SetPractice", false);
                    if (view.setup == "album") typeof(BrushStudio).GetField("albumOpen", Flags).SetValue(studio, false);
                    if (view.setup == "pausa" || view.setup == "opciones") typeof(BrushStudio).GetMethod("ClosePause", Flags).Invoke(studio, null);
                    if (view.setup == "sensei") typeof(BrushStudio).GetField("dialogOpen", Flags).SetValue(studio, false);
                    if (view.setup == "diploma") typeof(BrushStudio).GetField("diplomaOpen", Flags).SetValue(studio, false);
                    if (view.setup == "examen" || view.setup == "emaescribir" || view.setup == "examenkoi") Invoke(studio, "SetPractice", false);
                    phase = 0;
                    setupDone = false;
                    shot++;
                    return;
            }
        }

        static void Setup(BrushStudio studio, string kind)
        {
            var type = typeof(BrushStudio);
            switch (kind)
            {
                case "tinta":
                    // Two strokes on the door sheet: the first with a full brush, the second almost dry.
                    Invoke(studio, "EnterStation", Stations(studio)[1]);
                    type.GetMethod("StopDemo", Flags).Invoke(studio, null);
                    var paint = type.GetMethod("Paint", Flags);
                    var end = type.GetMethod("EndStroke", Flags);
                    var ink = type.GetField("inkLoad", Flags);
                    foreach (float y in new[] { .64f, .4f })
                    {
                        ink.SetValue(studio, y > .5f ? 1f : .05f);
                        for (int i = 0; i <= 60; i++)
                        {
                            ink.SetValue(studio, Mathf.Min((float)ink.GetValue(studio), y > .5f ? 1f : .05f));
                            paint.Invoke(studio, new object[] { new Vector2(.2f + .6f * i / 60f, y + .02f * Mathf.Sin(i * .1f)), 1f });
                        }
                        end.Invoke(studio, null);
                    }
                    ink.SetValue(studio, .05f);
                    break;
                case "sensei":
                    // Talking marks the sensei as met: keep the player's saved value as it was.
                    int met = PlayerPrefs.GetInt("KanjiBrush.metSensei", 0);
                    PlayerPrefs.SetInt("KanjiBrush.metSensei", 0);
                    type.GetMethod("TalkToSensei", Flags).Invoke(studio, null);
                    type.GetField("dialogPage", Flags).SetValue(studio, 3);
                    PlayerPrefs.SetInt("KanjiBrush.metSensei", met);
                    break;
                case "examen":
                    var list = new System.Collections.Generic.List<KanjiData> { KanjiLibrary.Ki, KanjiLibrary.Yama, KanjiLibrary.Hi };
                    type.GetMethod("StartExam", Flags).Invoke(studio, new object[] { list });
                    break;
                case "diploma":
                    type.GetField("diplomaOpen", Flags).SetValue(studio, true);
                    break;
                case "album":
                    type.GetMethod("OpenAlbum", Flags).Invoke(studio, null);
                    break;
                case "vivos":
                    var react = type.GetMethod("React", Flags);
                    foreach (var id in new[] { "uno", "dos", "tres", "puerta", "arbol", "rio", "montana", "piedra", "fuego", "agua" })
                        react.Invoke(studio, new object[] { id, true });
                    break;
                case "noche":
                    type.GetField("nightTarget", Flags).SetValue(studio, 1f);
                    break;
                case "ema":
                    // Three wishes hung: master brush, rain with 雨 and the night cherry with 花.
                    WithScores(new[] { "sol", "luna", "arbol", "ema_mei", "ema_hayashi", "ema_mori" }, () =>
                    {
                        var list = (System.Collections.IList)type.GetField("compounds", Flags).GetValue(studio);
                        var hang = type.GetMethod("HangEma", Flags);
                        for (int i = 0; i < 3; i++) hang.Invoke(studio, new object[] { list[i], true });
                    });
                    break;
                case "titulo":
                    break; // already open at start
                case "pausa":
                    type.GetMethod("OpenPause", Flags).Invoke(studio, null);
                    break;
                case "opciones":
                    type.GetMethod("OpenPause", Flags).Invoke(studio, null);
                    type.GetField("optionsOpen", Flags).SetValue(studio, true);
                    break;
                case "koi":
                    type.GetMethod("FeedKoi", Flags).Invoke(studio, new object[] { type.GetField("pondKoi", Flags).GetValue(studio), new Vector3(.2f, .02f, -2.75f) });
                    break;
                case "examenkoi":
                {
                    int had = PlayerPrefs.GetInt("KanjiBrush.koi", 0);
                    PlayerPrefs.SetInt("KanjiBrush.koi", 1);
                    type.GetMethod("StartExam", Flags).Invoke(studio, new object[] { new System.Collections.Generic.List<KanjiData> { KanjiLibrary.Mizu, KanjiLibrary.Ki, KanjiLibrary.Hi } });
                    type.GetMethod("UseKoiBlessing", Flags).Invoke(studio, null);
                    PlayerPrefs.SetInt("KanjiBrush.koi", had);
                    PlayerPrefs.Save();
                    break;
                }
                case "emaescribir":
                    WithScores(new[] { "sol", "luna" }, () =>
                        Invoke(studio, "EnterStation", type.GetField("emaStation", Flags).GetValue(studio)));
                    break;
            }
        }

        // Runs an action as if these kanji were approved, then puts the saved scores back.
        static void WithScores(string[] ids, System.Action action)
        {
            var keys = new System.Collections.Generic.List<string> { "KanjiBrush.rain" };
            foreach (var id in ids) keys.Add("KanjiBrush.best." + id);
            var saved = new System.Collections.Generic.Dictionary<string, int?>();
            foreach (var key in keys) saved[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            foreach (var id in ids) PlayerPrefs.SetInt("KanjiBrush.best." + id, 85);
            try { action(); }
            finally
            {
                foreach (var pair in saved)
                    if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                    else PlayerPrefs.DeleteKey(pair.Key);
                PlayerPrefs.Save();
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
