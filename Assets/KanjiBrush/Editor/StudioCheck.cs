using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KanjiBrush.Editor
{
    // Automatic check of what screenshots cannot show:
    // - Sound: every generated clip is analysed (level, peak, silence, loop seam) and saved as WAV
    //   so it can be listened to; every AudioSource in the scene is listed.
    // - Frame rate: average and slow frames in each zone, with quality Alta / Media / Baja, plus a
    //   worst case (night, rain and every reaction at once). Measured in the editor's Game view,
    //   so a built game runs somewhat faster.
    // - VR scene: starts it (without a headset) and counts errors from the game's own code.
    // Unity.exe -projectPath <proyecto> -executeMethod KanjiBrush.Editor.StudioCheck.Run -checkDir <carpeta> [-checkVR]
    // Saved progress is not changed: the preferences it touches are put back at the end.
    [InitializeOnLoad]
    public static class StudioCheck
    {
        const string DirKey = "KanjiBrush.CheckDir", ModeKey = "KanjiBrush.CheckMode";
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
        static readonly string[] SavedKeys = { "KanjiBrush.rain", "KanjiBrush.night", "KanjiBrush.koi", "KanjiBrush.metSensei" };

        struct Spot
        {
            public string name;
            public Vector3 position, target;
            public Spot(string name, Vector3 position, Vector3 target) { this.name = name; this.position = position; this.target = target; }
        }

        static readonly Spot[] Spots =
        {
            new Spot("sala", new Vector3(1.9f, 1.65f, -1.15f), new Vector3(-.5f, 1f, .7f)),
            new Spot("jardin", new Vector3(3.1f, 1.7f, -.4f), new Vector3(8.5f, 1.2f, 1.5f)),
            new Spot("templo", new Vector3(-2.9f, 1.7f, -.4f), new Vector3(-8.5f, 1.4f, 1.5f)),
            new Spot("estanque", new Vector3(-1.2f, 1.7f, -1.2f), new Vector3(.3f, 0, -3.3f)),
            new Spot("templo_campana", new Vector3(-5.0f, 1.7f, 1.5f), new Vector3(-9.0f, 1.4f, -3.0f)),
        };

        static int step = -1;
        static double stepStart;
        static readonly List<float> samples = new List<float>();
        static readonly StringBuilder report = new StringBuilder();
        static readonly Dictionary<string, int?> saved = new Dictionary<string, int?>();
        static int gameErrors, otherErrors;
        static readonly List<string> errorLines = new List<string>();
        static bool listening;

        static StudioCheck()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(DirKey, ""))) EditorApplication.update += Tick;
        }

        public static void Run()
        {
            string dir = Path.GetFullPath("Capturas/revision");
            bool vr = false;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-checkDir" && i + 1 < args.Length) dir = args[i + 1];
                if (args[i] == "-checkVR") vr = true;
            }
            Directory.CreateDirectory(dir);
            SessionState.SetString(DirKey, dir);
            SessionState.SetString(ModeKey, vr ? "vr" : "desktop");
            EditorSceneManager.OpenScene(vr ? "Assets/KanjiBrush/Scenes/BrushVR.unity" : "Assets/KanjiBrush/Scenes/BrushDesktop.unity");
            var gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
            gameView.maximized = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error) return;
            bool game = (stack != null && stack.Contains("KanjiBrush.BrushStudio")) || message.Contains("KanjiBrush");
            if (game) gameErrors++; else otherErrors++;
            if (errorLines.Count < 30) errorLines.Add((game ? "[JUEGO] " : "[otro] ") + message.Split('\n')[0]);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (!listening) { Application.logMessageReceived += OnLog; listening = true; }
            var studio = Object.FindFirstObjectByType<BrushStudio>();
            if (studio == null) return;
            double now = EditorApplication.timeSinceStartup;
            if (step < 0)
            {
                step = 0;
                stepStart = now;
                foreach (var key in SavedKeys) saved[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
                return;
            }
            if (SessionState.GetString(ModeKey, "desktop") == "vr") { TickVR(studio, now); return; }
            TickDesktop(studio, now);
        }

        // ---------- VR ----------

        static void TickVR(BrushStudio studio, double now)
        {
            if (now - stepStart < 12) return;
            report.AppendLine("ESCENA VR (sin visor conectado)");
            report.AppendLine("virtualReality activo: " + Get(studio, "virtualReality"));
            report.AppendLine("Pantalla de inicio abierta: " + Get(studio, "titleOpen") + " (en VR debe ser False)");
            int stations = ((System.Collections.ICollection)Get(studio, "stations")).Count;
            report.AppendLine("Hojas construidas: " + stations);
            Finish(studio);
        }

        // ---------- Desktop: sound, then frame rate ----------

        // Steps: 0 wait, 1 sound, 2.. frame rate (3 qualities x spots), then worst case.
        static void TickDesktop(BrushStudio studio, double now)
        {
            var type = typeof(BrushStudio);
            var camera = Camera.main;
            if (step == 0)
            {
                if (now - stepStart < 4) return;
                if ((bool)Get(studio, "titleOpen")) Call(studio, "CloseTitle");
                // Everything that makes sound: night (crickets), rain, gong, bell.
                type.GetField("nightTarget", Flags).SetValue(studio, 1f);
                Call(studio, "BuildRain");
                Set(studio, "rainUnlocked", true);
                Call(studio, "SetRain", true);
                Call(studio, "PlayGong");
                Call(studio, "PlayBell");
                step = 1;
                stepStart = now;
                return;
            }
            if (step == 1)
            {
                if (now - stepStart < 6) return;
                CheckSound(studio);
                // Back to an ordinary evening for the frame rate.
                Call(studio, "SetRain", false);
                type.GetField("nightTarget", Flags).SetValue(studio, 0f);
                step = 2;
                stepStart = now;
                samples.Clear();
                report.AppendLine("FPS (Game view del editor, " + Screen.width + "x" + Screen.height + ", vSync " + QualitySettings.vSyncCount + ")");
                return;
            }
            int index = step - 2;
            int perQuality = Spots.Length;
            int total = 3 * perQuality + 1;
            if (index >= total) { Finish(studio); return; }
            bool worst = index == total - 1;
            int quality = worst ? 2 : 2 - index / perQuality;
            var spot = worst ? Spots[2] : Spots[index % perQuality];
            double elapsed = now - stepStart;
            if (elapsed < .05)
            {
                Set(studio, "quality", quality);
                Call(studio, "ApplyQuality");
                if (worst)
                {
                    type.GetField("nightTarget", Flags).SetValue(studio, 1f);
                    Call(studio, "SetRain", true);
                    var react = type.GetMethod("React", Flags);
                    foreach (var id in new[] { "uno", "dos", "tres", "puerta", "arbol", "rio", "montana", "piedra", "fuego", "agua" })
                        react.Invoke(studio, new object[] { id, false });
                }
            }
            if (camera != null) camera.transform.SetPositionAndRotation(spot.position, Quaternion.LookRotation(spot.target - spot.position));
            // 1.5 s to settle (night fades in for 4 s in the worst case), then 4 s of samples.
            double settle = worst ? 5 : 1.5;
            if (elapsed < settle) return;
            if (elapsed < settle + 4) { samples.Add(Time.unscaledDeltaTime); return; }
            samples.Sort();
            float sum = 0;
            foreach (var s in samples) sum += s;
            float average = sum / Mathf.Max(1, samples.Count);
            float slow = samples.Count > 0 ? samples[(int)(samples.Count * .95f)] : 0;
            string[] names = { "Baja", "Media", "Alta" };
            report.AppendLine(string.Format("  {0,-6} {1,-26} {2,5:0.0} FPS promedio | 5% mas lentos: {3,5:0.0} FPS ({4} cuadros)",
                names[quality], worst ? "PEOR CASO noche+lluvia+todo" : spot.name, 1 / Mathf.Max(average, 1e-4f), 1 / Mathf.Max(slow, 1e-4f), samples.Count));
            samples.Clear();
            step++;
            stepStart = now;
        }

        static void CheckSound(BrushStudio studio)
        {
            string dir = Path.Combine(SessionState.GetString(DirKey, "."), "audio");
            Directory.CreateDirectory(dir);
            report.AppendLine("SONIDO");
            report.AppendLine("AudioListener: " + (Object.FindFirstObjectByType<AudioListener>() != null) + " | volumen general " + AudioListener.volume);
            report.AppendLine("Diagnostico: timeScale " + Time.timeScale + " | time " + Time.time.ToString("0.0") + " | night " + Get(studio, "night") + " -> " + Get(studio, "nightTarget") +
                " | rainLevel " + Get(studio, "rainLevel") + " raining " + Get(studio, "raining") + " | titulo " + Get(studio, "titleOpen") + " pausa " + Get(studio, "pauseOpen"));
            report.AppendLine("Fuentes de audio en la escena:");
            foreach (var source in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
                report.AppendLine(string.Format("  {0,-22} clip {1,-9} vol {2:0.00} {3} {4} {5}",
                    source.gameObject.name, source.clip != null ? source.clip.name : "(PlayOneShot)", source.volume,
                    source.loop ? "loop" : "una vez", source.isPlaying ? "SONANDO" : "parado", source.spatialBlend > 0 ? "3D hasta " + source.maxDistance + " m" : "2D"));
            report.AppendLine("Clips generados (nivel RMS, pico, silencio, salto en el bucle):");
            foreach (AudioClip clip in (System.Collections.IEnumerable)Get(studio, "clips"))
            {
                var data = new float[clip.samples * clip.channels];
                clip.GetData(data, 0);
                double squares = 0;
                float peak = 0;
                int bad = 0, quiet = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    float v = data[i];
                    if (float.IsNaN(v) || float.IsInfinity(v)) { bad++; continue; }
                    squares += v * v;
                    peak = Mathf.Max(peak, Mathf.Abs(v));
                    if (Mathf.Abs(v) < 1e-4f) quiet++;
                }
                float rms = Mathf.Sqrt((float)(squares / Mathf.Max(1, data.Length)));
                // A loop must join smoothly: compare the jump at the seam with the usual sample step.
                double steps = 0;
                for (int i = 1; i < data.Length; i++) steps += Mathf.Abs(data[i] - data[i - 1]);
                float usual = (float)(steps / Mathf.Max(1, data.Length - 1));
                float seam = Mathf.Abs(data[0] - data[data.Length - 1]);
                report.AppendLine(string.Format("  {0,-9} {1,5:0.0} s  RMS {2,6:0.0} dB  pico {3:0.00}  silencio {4,3:0}%  NaN {5}  salto bucle x{6:0.0} del normal",
                    clip.name, clip.length, 20 * Mathf.Log10(Mathf.Max(rms, 1e-6f)), peak, 100f * quiet / data.Length, bad, seam / Mathf.Max(usual, 1e-6f)));
                SaveWav(Path.Combine(dir, clip.name + ".wav"), data, clip.frequency, clip.channels);
            }
            report.AppendLine();
        }

        static void SaveWav(string path, float[] data, int rate, int channels)
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + data.Length * 2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)channels);
                writer.Write(rate);
                writer.Write(rate * channels * 2);
                writer.Write((short)(channels * 2));
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(data.Length * 2);
                foreach (float v in data) writer.Write((short)(Mathf.Clamp(v, -1, 1) * 32767));
            }
        }

        static void Finish(BrushStudio studio)
        {
            foreach (var pair in saved)
                if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                else PlayerPrefs.DeleteKey(pair.Key);
            PlayerPrefs.Save();
            report.AppendLine();
            report.AppendLine("Errores del juego: " + gameErrors + " | otros (paquetes, XR sin visor): " + otherErrors);
            foreach (var line in errorLines) report.AppendLine("  " + line);
            string dir = SessionState.GetString(DirKey, ".");
            string name = SessionState.GetString(ModeKey, "desktop") == "vr" ? "revision-vr.txt" : "revision.txt";
            File.WriteAllText(Path.Combine(dir, name), report.ToString());
            Application.logMessageReceived -= OnLog;
            SessionState.EraseString(DirKey);
            EditorApplication.update -= Tick;
            EditorApplication.Exit(0);
        }

        static object Get(BrushStudio studio, string field) => typeof(BrushStudio).GetField(field, Flags).GetValue(studio);
        static void Set(BrushStudio studio, string field, object value) => typeof(BrushStudio).GetField(field, Flags).SetValue(studio, value);
        static void Call(BrushStudio studio, string method, params object[] args) => typeof(BrushStudio).GetMethod(method, Flags).Invoke(studio, args.Length == 0 ? null : args);
    }
}
