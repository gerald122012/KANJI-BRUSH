using UnityEngine;

namespace KanjiBrush
{
    // Title screen (Jugar / Como se juega / Opciones / Salir) and the pause menu (Esc while
    // exploring): volume, mouse sensitivity, graphics quality and back to the title.
    // Settings are saved in PlayerPrefs. Desktop only: in VR the game starts directly.
    public sealed partial class BrushStudio
    {
        bool titleOpen, pauseOpen, optionsOpen;
        int helpPage = -1;
        float masterVolume = 1, mouseSensitivity = .09f;
        int quality = 2;
        Quaternion titleRotation;
        Vector3 titlePosition;

        const string VolumeKey = "KanjiBrush.volume", SensitivityKey = "KanjiBrush.sensitivity", QualityKey = "KanjiBrush.quality";
        static readonly string[] QualityNames = { "Baja", "Media", "Alta" };

        static readonly string[] HelpPages =
        {
            "<b>El camino del pincel</b>\nEres aprendiz en un dojo de caligrafia. El Sensei Kaito te espera en la sala: " +
            "habla con el (E) para saber que hacer. Tu meta es su diploma: escribir los 12 kanji del dojo, aprobar 3 examenes " +
            "en la campana del templo y colgar 3 deseos en las tablillas ema.",
            "<b>Escribir</b>\nHay hojas de papel pegadas en los objetos. Mira una de cerca y pulsa E. Manten clic para pintar; " +
            "Shift afina el trazo hasta una punta. Al terminar, la hoja se revisa sola (forma, orden y final de cada trazo). " +
            "Desde 60 puntos el kanji queda aprobado y el objeto cobra vida.",
            "<b>Mas cosas por hacer</b>\nB abre el album de sellos. Los kanji aprobados forman kanji compuestos (sol + luna = 明) " +
            "que se escriben en el ema del templo; cada deseo trae un premio. Da de comer a los koi (E junto al agua): su " +
            "bendicion te deja ver un ejemplo en el examen. F moja el pincel en el suzuri cuando se seca.",
        };

        void LoadSettings()
        {
            masterVolume = PlayerPrefs.GetFloat(VolumeKey, 1);
            mouseSensitivity = PlayerPrefs.GetFloat(SensitivityKey, .09f);
            quality = PlayerPrefs.GetInt(QualityKey, 2);
            AudioListener.volume = masterVolume;
            ApplyQuality();
            if (!virtualReality) OpenTitle();
        }

        void ApplyQuality()
        {
            if (sunLight != null) sunLight.shadows = quality == 0 ? LightShadows.None : quality == 1 ? LightShadows.Hard : LightShadows.Soft;
            if (volume != null && !virtualReality) volume.enabled = quality > 0; // VR keeps post-processing off
        }

        void SaveSettings()
        {
            PlayerPrefs.SetFloat(VolumeKey, masterVolume);
            PlayerPrefs.SetFloat(SensitivityKey, mouseSensitivity);
            PlayerPrefs.SetInt(QualityKey, quality);
            PlayerPrefs.Save();
        }

        void OpenTitle()
        {
            if (practicing) SetPractice(false);
            titleOpen = true;
            pauseOpen = optionsOpen = false;
            helpPage = -1;
            Time.timeScale = 1;
            titlePosition = player.position;
            titleRotation = player.rotation;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void CloseTitle()
        {
            titleOpen = false;
            optionsOpen = false;
            player.rotation = titleRotation;
        }

        void OpenPause()
        {
            pauseOpen = true;
            optionsOpen = false;
            Time.timeScale = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void ClosePause()
        {
            pauseOpen = false;
            optionsOpen = false;
            Time.timeScale = 1;
            SaveSettings();
        }

        // While the title is open the view turns slowly over the dojo.
        void UpdateTitle()
        {
            player.position = titlePosition;
            player.rotation = titleRotation * Quaternion.Euler(0, Mathf.Sin(Time.time * .12f) * 14, 0);
        }

        void Dim(float alpha)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.color = new Color(0, 0, 0, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void DrawTitle()
        {
            Dim(.35f);
            float width = Mathf.Min(560, Screen.width - 40), height = Mathf.Min(helpPage >= 0 || optionsOpen ? 470 : 440, Screen.height - 30);
            GUILayout.BeginArea(new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height), GUI.skin.box);
            GUILayout.Label("<size=44><b><color=" + RedHex + ">KANJI BRUSH</color></b></size>");
            GUILayout.Label("<size=16><i>El camino del pincel</i></size>");
            GUILayout.Space(10);
            if (helpPage >= 0)
            {
                GUILayout.Label("<size=14>" + HelpPages[helpPage] + "</size>");
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Atras", GUILayout.Height(30))) helpPage = helpPage > 0 ? helpPage - 1 : -1;
                GUILayout.Label("<size=12>" + (helpPage + 1) + " / " + HelpPages.Length + "</size>", GUILayout.Width(50));
                if (helpPage < HelpPages.Length - 1) { if (GUILayout.Button("Siguiente", GUILayout.Height(30))) helpPage++; }
                else if (GUILayout.Button("Listo", GUILayout.Height(30))) helpPage = -1;
                GUILayout.EndHorizontal();
            }
            else if (optionsOpen)
            {
                DrawOptions();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Volver", GUILayout.Height(30))) { optionsOpen = false; SaveSettings(); }
            }
            else
            {
                int completed = CompletedCount();
                bool started = completed > 0 || PlayerPrefs.GetInt("KanjiBrush.metSensei", 0) == 1;
                if (started)
                    GUILayout.Label("<size=13>Tu camino: " + completed + " de " + KanjiLibrary.All.Length + " kanji | Rango: <b>" + RankName(completed) + "</b></size>");
                GUILayout.Space(8);
                if (GUILayout.Button(started ? "Continuar" : "Jugar", GUILayout.Height(40))) CloseTitle();
                if (GUILayout.Button("Como se juega", GUILayout.Height(32))) helpPage = 0;
                if (GUILayout.Button("Opciones", GUILayout.Height(32))) optionsOpen = true;
                if (GUILayout.Button("Salir", GUILayout.Height(32))) Quit();
                GUILayout.FlexibleSpace();
                GUILayout.Label("<size=11>Proyecto Kanji Brush - Unity 6 | Clic para mirar, WASD para caminar, E para interactuar</size>");
            }
            GUILayout.EndArea();
        }

        void DrawPause()
        {
            Dim(.45f);
            float width = Mathf.Min(460, Screen.width - 40), height = Mathf.Min(optionsOpen ? 400 : 330, Screen.height - 30);
            GUILayout.BeginArea(new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height), GUI.skin.box);
            GUILayout.Label("<size=26><b><color=" + RedHex + ">PAUSA</color></b></size>");
            GUILayout.Space(6);
            if (optionsOpen)
            {
                DrawOptions();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Volver", GUILayout.Height(30))) { optionsOpen = false; SaveSettings(); }
            }
            else
            {
                if (GUILayout.Button("Continuar (Esc)", GUILayout.Height(36))) ClosePause();
                if (GUILayout.Button("Opciones", GUILayout.Height(30))) optionsOpen = true;
                if (GUILayout.Button("Volver a la pantalla de inicio", GUILayout.Height(30))) { ClosePause(); OpenTitle(); }
                if (GUILayout.Button("Salir del juego", GUILayout.Height(30))) Quit();
                GUILayout.FlexibleSpace();
                GUILayout.Label("<size=11>Tu progreso se guarda solo al aprobar cada kanji.</size>");
            }
            GUILayout.EndArea();
        }

        void DrawOptions()
        {
            GUILayout.Label("<b>Volumen:</b> " + Mathf.RoundToInt(masterVolume * 100) + "%");
            float newVolume = GUILayout.HorizontalSlider(masterVolume, 0, 1);
            if (!Mathf.Approximately(newVolume, masterVolume)) { masterVolume = newVolume; AudioListener.volume = masterVolume; }
            GUILayout.Space(12);
            GUILayout.Label("<b>Sensibilidad del mouse:</b> " + Mathf.RoundToInt(mouseSensitivity / .09f * 100) + "%");
            mouseSensitivity = GUILayout.HorizontalSlider(mouseSensitivity, .03f, .25f);
            GUILayout.Space(12);
            GUILayout.Label("<b>Calidad grafica:</b> " + QualityNames[quality] + (quality == 0 ? " (sin sombras ni postproceso, para PCs lentas)" : quality == 1 ? " (sombras simples)" : " (sombras suaves y postproceso)"));
            int newQuality = GUILayout.Toolbar(quality, QualityNames, GUILayout.Height(28));
            if (newQuality != quality) { quality = newQuality; ApplyQuality(); }
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
