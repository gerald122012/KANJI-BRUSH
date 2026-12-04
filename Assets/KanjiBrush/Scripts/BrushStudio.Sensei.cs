using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KanjiBrush
{
    // The goal of the game: earning the sensei's diploma. The sensei (a kneeling master in the
    // practice room) gives the tutorial, tells the player what is missing and, when everything is
    // done, hands over the diploma with the player's seals. Also the generic "press E" objects.
    public sealed partial class BrushStudio
    {
        // Something in the world the player can use with E (the sensei, the bell, the koi...).
        sealed class Interactable
        {
            public string prompt;
            public Vector3 position;
            public float range = 2.4f;
            public System.Func<bool> available;
            public System.Action use;
        }

        const string SenseiName = "Sensei Kaito";
        const int KanjiRequired = 12, ExamsRequired = 3, EmaRequired = 3;
        readonly List<Interactable> interactables = new List<Interactable>();
        Interactable targetedThing;
        Transform sensei, senseiTorso;
        float senseiYaw;
        bool dialogOpen, diplomaOpen;
        readonly List<string> dialogPages = new List<string>();
        int dialogPage;
        string playerName, diplomaMessage;
        Texture2D diplomaSeal;

        static int ExamsPassed => PlayerPrefs.GetInt("KanjiBrush.exams", 0);
        static bool HasDiploma => PlayerPrefs.GetInt("KanjiBrush.diploma", 0) == 1;
        bool GoalReached => CompletedCount() >= KanjiRequired && ExamsPassed >= ExamsRequired && EmaCount >= EmaRequired;

        Interactable AddInteractable(string prompt, Vector3 position, System.Action use, System.Func<bool> available = null, float range = 2.4f)
        {
            var thing = new Interactable { prompt = prompt, position = position, use = use, available = available, range = range };
            interactables.Add(thing);
            return thing;
        }

        // The object the player is looking at, close enough to use.
        Interactable FindInteractable()
        {
            if (desktopCamera == null) return null;
            Vector3 eye = desktopCamera.transform.position, forward = desktopCamera.transform.forward;
            Interactable best = null;
            float bestScore = float.MinValue;
            foreach (var thing in interactables)
            {
                if (thing.available != null && !thing.available()) continue;
                Vector3 to = thing.position - eye;
                float distance = to.magnitude;
                if (distance > thing.range || distance < .05f) continue;
                float look = Vector3.Dot(forward, to / distance);
                if (look < .8f) continue;
                float score = look - distance * .1f;
                if (score > bestScore) { bestScore = score; best = thing; }
            }
            return best;
        }

        // ---------- The sensei ----------

        void BuildSensei()
        {
            var position = new Vector3(-1.75f, 0, 1.7f);
            sensei = new GameObject("Sensei").transform;
            sensei.SetParent(transform);
            sensei.position = position;
            var toRoom = new Vector3(-.2f, 0, .3f) - position;
            senseiYaw = Quaternion.LookRotation(toRoom).eulerAngles.y;
            sensei.rotation = Quaternion.Euler(0, senseiYaw, 0);
            var collider = sensei.gameObject.AddComponent<BoxCollider>();
            collider.center = new Vector3(0, .6f, 0);
            collider.size = new Vector3(.75f, 1.2f, .75f);

            var cushion = MakeMaterial(new Color(.36f, .16f, .24f));
            var hakama = MakeMaterial(new Color(.13f, .14f, .22f));
            var kimono = MakeMaterial(new Color(.86f, .84f, .78f));
            var obi = MakeMaterial(new Color(.16f, .10f, .08f));
            var skin = MakeMaterial(new Color(.86f, .70f, .58f));
            var hair = MakeMaterial(new Color(.78f, .78f, .80f));
            var eyes = MakeMaterial(new Color(.05f, .04f, .04f));
            Part(sensei, PrimitiveType.Cube, new Vector3(0, .03f, 0), new Vector3(.78f, .06f, .78f), cushion);
            // Kneeling (seiza): a wide hakama base, the kimono torso and the obi.
            Part(sensei, PrimitiveType.Cylinder, new Vector3(0, .2f, -.02f), new Vector3(.62f, .14f, .58f), hakama);
            senseiTorso = new GameObject("Torso").transform;
            senseiTorso.SetParent(sensei, false);
            Part(senseiTorso, PrimitiveType.Cylinder, new Vector3(0, .62f, -.04f), new Vector3(.38f, .27f, .28f), kimono);
            Part(senseiTorso, PrimitiveType.Cylinder, new Vector3(0, .46f, -.04f), new Vector3(.39f, .045f, .29f), obi);
            // Collar: two dark stripes crossing over the chest.
            var collar = new GameObject("Collar").transform;
            collar.SetParent(senseiTorso, false);
            collar.localPosition = new Vector3(0, .74f, .1f);
            Part(collar, PrimitiveType.Cube, new Vector3(-.04f, 0, 0), new Vector3(.03f, .24f, .02f), hakama);
            Part(collar, PrimitiveType.Cube, new Vector3(.04f, 0, 0), new Vector3(.03f, .24f, .02f), hakama);
            collar.GetChild(0).localRotation = Quaternion.Euler(0, 0, -25);
            collar.GetChild(1).localRotation = Quaternion.Euler(0, 0, 25);
            // Arms resting on the knees.
            foreach (float side in new[] { -1f, 1f })
            {
                var arm = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                arm.transform.SetParent(senseiTorso, false);
                arm.transform.localPosition = new Vector3(side * .22f, .55f, .07f);
                arm.transform.localScale = new Vector3(.1f, .17f, .1f);
                arm.transform.localRotation = Quaternion.Euler(45, 0, side * -12);
                arm.GetComponent<Renderer>().sharedMaterial = kimono;
                Destroy(arm.GetComponent<Collider>());
                Part(senseiTorso, PrimitiveType.Sphere, new Vector3(side * .16f, .38f, .22f), new Vector3(.08f, .05f, .1f), skin);
            }
            // Head with grey hair, topknot (chonmage), small beard and eyes.
            Part(senseiTorso, PrimitiveType.Sphere, new Vector3(0, 1.0f, -.03f), new Vector3(.23f, .26f, .23f), skin);
            Part(senseiTorso, PrimitiveType.Sphere, new Vector3(0, 1.06f, -.07f), new Vector3(.25f, .2f, .23f), hair);
            Part(senseiTorso, PrimitiveType.Capsule, new Vector3(0, 1.16f, -.05f), new Vector3(.06f, .05f, .14f), hair);
            senseiTorso.GetChild(senseiTorso.childCount - 1).localRotation = Quaternion.Euler(90, 0, 0);
            Part(senseiTorso, PrimitiveType.Sphere, new Vector3(0, .88f, .07f), new Vector3(.11f, .12f, .07f), hair);
            foreach (float side in new[] { -1f, 1f })
            {
                Part(senseiTorso, PrimitiveType.Sphere, new Vector3(side * .045f, 1.01f, .085f), new Vector3(.025f, .018f, .01f), eyes);
                Part(senseiTorso, PrimitiveType.Cube, new Vector3(side * .045f, 1.04f, .087f), new Vector3(.045f, .008f, .01f), hair);
            }
            // The name floats over his head and always faces the camera (like the halos).
            halos.Add(Label(SenseiName, position + new Vector3(0, 1.45f, 0), .028f, new Color(.25f, .12f, .08f)));
            AddInteractable("E: hablar con el sensei", position + new Vector3(0, .9f, 0), TalkToSensei, null, 2.6f);
        }

        void UpdateSensei()
        {
            if (sensei == null) return;
            // Breathing, and he turns towards the player while they talk.
            float breath = 1 + .012f * Mathf.Sin(Time.time * 1.6f);
            senseiTorso.localScale = new Vector3(1, breath, 1);
            if (dialogOpen && player != null)
            {
                var to = player.position - sensei.position;
                to.y = 0;
                if (to.sqrMagnitude > .01f)
                {
                    float target = Quaternion.LookRotation(to).eulerAngles.y;
                    senseiYaw = Mathf.MoveTowardsAngle(senseiYaw, target, 120 * Time.deltaTime);
                }
            }
            sensei.rotation = Quaternion.Euler(0, senseiYaw, 0);
        }

        // ---------- Goal and dialogue ----------

        List<(string text, bool done)> GoalLines()
        {
            int completed = CompletedCount();
            return new List<(string, bool)>
            {
                ("Escribir los " + KanjiRequired + " kanji del dojo (" + completed + "/" + KanjiRequired + ")", completed >= KanjiRequired),
                ("Aprobar " + ExamsRequired + " examenes en la campana del templo (" + Mathf.Min(ExamsPassed, ExamsRequired) + "/" + ExamsRequired + ")", ExamsPassed >= ExamsRequired),
                ("Colgar " + EmaRequired + " deseos en las tablitas ema (" + Mathf.Min(EmaCount, EmaRequired) + "/" + EmaRequired + ")", EmaCount >= EmaRequired),
            };
        }

        string GoalText()
        {
            string text = "";
            foreach (var (line, done) in GoalLines()) text += (done ? "<color=#2f7a3a>[hecho]</color> " : "[  ] ") + line + "\n";
            return text.TrimEnd();
        }

        // The sensei's advice about the next thing to do.
        string NextStepAdvice()
        {
            if (HasDiploma) return "Ya eres maestro. Sigue practicando: un buen trazo se cultiva cada dia.";
            if (GoalReached) return "Has recorrido todo el camino. Estoy listo para entregarte tu diploma.";
            int completed = CompletedCount();
            int nextExam = ExamsPassed + 1;
            if (ExamsPassed < ExamsRequired && completed >= ExamCompletedNeeded(nextExam))
                return "Ya puedes dar tu examen " + nextExam + ". Ve al templo y toca la campana." +
                    (!KoiBlessing && BestScore(KanjiLibrary.Mon) >= StrokeReview.PassScore ? " Antes, da de comer a los koi del estanque: su bendicion te deja ver un ejemplo." : "");
            if (EmaCount < EmaRequired && CompoundsUnlockedCount() > EmaCount)
                return "Tienes un kanji compuesto nuevo. Escribelo en una tablita ema del templo como deseo.";
            foreach (var kanji in KanjiLibrary.All)
                if (BestScore(kanji) < StrokeReview.PassScore)
                    return "Busca la hoja de " + kanji.Reading + " (" + kanji.Meaning + "): esta en " + WhereIs(kanji) + ".";
            return "Practica tus kanji y vuelve a la campana cuando estes listo.";
        }

        int CompoundsUnlockedCount()
        {
            if (compounds == null) compounds = BuildCompounds();
            int count = 0;
            foreach (var compound in compounds) if (Unlocked(compound)) count++;
            return count;
        }

        void TalkToSensei()
        {
            dialogPages.Clear();
            if (PlayerPrefs.GetInt("KanjiBrush.metSensei", 0) == 0)
            {
                dialogPages.Add("Bienvenido a mi dojo. Soy el " + SenseiName + ".\nAqui cada objeto guarda su kanji en una hoja de papel pegada sobre el.");
                dialogPages.Add("Acercate a una hoja y presiona E para escribir sobre ella. Mira primero el ejemplo: te muestra el orden de los trazos y su grosor.");
                dialogPages.Add("Cuida como termina cada trazo: TOME (frenar), HARAI (barrer hasta una punta) y HANE (gancho).\nCuando el pincel se seque, mojalo en el suzuri con F.");
                dialogPages.Add("Cuando escribas bien un kanji, cobrara vida. Para ser maestro y recibir mi diploma, debes:\n" + GoalText());
                PlayerPrefs.SetInt("KanjiBrush.metSensei", 1);
                PlayerPrefs.Save();
            }
            else
            {
                dialogPages.Add("Tu camino del pincel:\n" + GoalText());
                dialogPages.Add(NextStepAdvice());
            }
            dialogPage = 0;
            dialogOpen = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void DrawDialog()
        {
            float width = Mathf.Min(680, Screen.width - 40);
            float height = 230;
            GUILayout.BeginArea(new Rect((Screen.width - width) * .5f, Screen.height - height - 24, width, height), GUI.skin.box);
            GUILayout.Label(Title(SenseiName));
            GUILayout.Label("<size=15>" + dialogPages[dialogPage] + "</size>");
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (dialogPage < dialogPages.Count - 1)
            {
                if (GUILayout.Button("Continuar (E)", GUILayout.Height(30))) dialogPage++;
            }
            else
            {
                if (GoalReached && !HasDiploma && GUILayout.Button("Recibir el diploma", GUILayout.Height(30))) GiveDiploma();
                if (HasDiploma && GUILayout.Button("Ver mi diploma", GUILayout.Height(30))) { dialogOpen = false; diplomaOpen = true; }
                if (GUILayout.Button("Repetir los consejos", GUILayout.Height(30)))
                {
                    PlayerPrefs.SetInt("KanjiBrush.metSensei", 0);
                    TalkToSensei();
                }
                if (GUILayout.Button("Adios (E)", GUILayout.Height(30))) dialogOpen = false;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void AdvanceDialog()
        {
            if (dialogPage < dialogPages.Count - 1) dialogPage++;
            else dialogOpen = false;
        }

        // ---------- Rank ----------

        string RankName(int completed)
        {
            if (HasDiploma) return "Maestro del pincel";
            if (ExamsPassed >= 3) return "Sandan (3er dan)";
            if (ExamsPassed == 2) return "Nidan (2do dan)";
            if (ExamsPassed == 1) return "Shodan (1er dan)";
            if (completed >= 9) return "Ikkyu (1 kyu)";
            if (completed >= 6) return "Sankyu (3 kyu)";
            if (completed >= 3) return "Gokyu (5 kyu)";
            if (completed >= 1) return "Hachikyu (8 kyu)";
            return "Principiante";
        }

        // ---------- Diploma ----------

        void GiveDiploma()
        {
            PlayerPrefs.SetInt("KanjiBrush.diploma", 1);
            PlayerPrefs.Save();
            dialogOpen = false;
            diplomaOpen = true;
            diplomaMessage = null;
            PlayGong();
            SakuraPetals(player != null ? player.position + new Vector3(0, 2.6f, 0) : new Vector3(0, 2.6f, .5f), new Vector3(3, .3f, 3), 30);
        }

        void DrawDiploma()
        {
            if (playerName == null) playerName = PlayerPrefs.GetString("KanjiBrush.name", "");
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(0, 0, 0, .55f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            float width = Mathf.Min(760, Screen.width - 40), height = Mathf.Min(600, Screen.height - 30);
            var area = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Space(6);
            GUILayout.Label("<size=30><b><color=" + RedHex + ">DIPLOMA DE CALIGRAFIA</color></b></size>");
            GUILayout.Label("<size=14>El dojo Kanji Brush otorga este diploma a</size>");
            GUILayout.BeginHorizontal();
            string typed = GUILayout.TextField(playerName, 28, GUILayout.Width(width * .55f), GUILayout.Height(28));
            if (typed != playerName) { playerName = typed; PlayerPrefs.SetString("KanjiBrush.name", playerName); }
            GUILayout.Label(string.IsNullOrEmpty(playerName) ? "<size=11>(escribe tu nombre)</size>" : "");
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=14>por completar el Camino del Pincel: " + KanjiRequired + " kanji, " + ExamsRequired + " examenes y " + EmaRequired + " deseos.\nRango: <b>Maestro del pincel</b>.</size>");
            GUILayout.Space(6);
            float cell = Mathf.Min(64, (width - 60) / 6 - 6);
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int column = 0; column < 6; column++)
                {
                    var kanji = KanjiLibrary.All[row * 6 + column];
                    GUILayout.Label(AlbumTexture(kanji), GUILayout.Width(cell), GUILayout.Height(cell));
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.Label("<size=13>" + System.DateTime.Now.ToString("dd/MM/yyyy") + "\nFirma: <i>" + SenseiName + "</i></size>");
            if (diplomaSeal == null) diplomaSeal = SealTexture(KanjiLibrary.Mon);
            GUILayout.Label(diplomaSeal, GUILayout.Width(84), GUILayout.Height(84));
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(diplomaMessage)) GUILayout.Label("<size=11>" + diplomaMessage + "</size>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Guardar como imagen", GUILayout.Height(28)))
            {
                string path = Path.Combine(Application.persistentDataPath, "diploma-kanji-brush.png");
                ScreenCapture.CaptureScreenshot(path);
                diplomaMessage = "Guardado en: " + path;
            }
            if (GUILayout.Button("Cerrar", GUILayout.Height(28))) diplomaOpen = false;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
