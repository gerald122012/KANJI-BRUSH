using System.Collections.Generic;
using UnityEngine;

namespace KanjiBrush
{
    // The temple bell (tsurigane) and the rank exams. Pulling the bell rope calls an exam: three
    // kanji the player already knows, chosen at random, written from memory on the exam desk
    // (no faint guide, no example). Passing all three raises the rank (1st, 2nd, 3rd dan).
    public sealed partial class BrushStudio
    {
        Transform bellPivot, strikerPivot;
        AudioSource gongSource;
        AudioClip gongClip;
        Station examStation;
        bool examActive, examFinished;
        int examIndex;
        readonly List<KanjiData> examKanji = new List<KanjiData>();
        readonly List<int> examScores = new List<int>();
        string bellMessage;
        float bellMessageUntil;

        // Kanji the player must have completed before each exam.
        static int ExamCompletedNeeded(int exam) => exam <= 1 ? 4 : exam == 2 ? 8 : 12;

        void BuildBellTower()
        {
            var center = new Vector3(-7.2f, 0, -3.0f);
            var dark = MakeMaterial(new Color(.20f, .12f, .08f));
            var roof = MakeMaterial(new Color(.12f, .11f, .12f));
            var bronze = MakeMaterial(new Color(.30f, .38f, .32f));
            bronze.SetFloat("_Smoothness", .62f);
            bronze.SetFloat("_Metallic", .55f);
            Box("Bell platform", center + new Vector3(0, .1f, 0), new Vector3(1.9f, .2f, 1.9f), stone);
            foreach (float x in new[] { -.72f, .72f })
                foreach (float z in new[] { -.72f, .72f })
                    Box("Bell post", center + new Vector3(x, 1.45f, z), new Vector3(.14f, 2.7f, .14f), dark);
            foreach (float z in new[] { -.72f, .72f })
                Box("Bell beam", center + new Vector3(0, 2.72f, z), new Vector3(1.62f, .14f, .14f), dark);
            Box("Bell cross beam", center + new Vector3(0, 2.62f, 0), new Vector3(1.62f, .12f, .12f), dark);
            Box("Bell roof", center + new Vector3(0, 2.92f, 0), new Vector3(2.3f, .12f, 2.3f), roof);
            Box("Bell roof ridge", center + new Vector3(0, 3.06f, 0), new Vector3(.3f, .16f, 2.3f), roof);

            // The bronze bell hangs from the cross beam and can sway.
            bellPivot = new GameObject("Bell pivot").transform;
            bellPivot.SetParent(transform);
            bellPivot.position = center + new Vector3(0, 2.56f, 0);
            Part(bellPivot, PrimitiveType.Cylinder, new Vector3(0, -.78f, 0), new Vector3(.82f, .5f, .82f), bronze);
            Part(bellPivot, PrimitiveType.Cylinder, new Vector3(0, -.24f, 0), new Vector3(.3f, .06f, .3f), bronze);
            Part(bellPivot, PrimitiveType.Cylinder, new Vector3(0, -1.05f, 0), new Vector3(.86f, .03f, .86f), bronze);
            Part(bellPivot, PrimitiveType.Cylinder, new Vector3(0, -.62f, 0), new Vector3(.85f, .02f, .85f), bronze);
            var bellCollider = Box("Bell collider", center + new Vector3(0, 1.8f, 0), new Vector3(.8f, 1, .8f), bronze);
            bellCollider.GetComponent<Renderer>().enabled = false;

            // The striker log (shumoku) hangs from two ropes on the front; its rope is what you pull.
            var rope = MakeMaterial(new Color(.86f, .78f, .58f));
            strikerPivot = new GameObject("Striker pivot").transform;
            strikerPivot.SetParent(transform);
            strikerPivot.position = center + new Vector3(0, 2.62f, .95f);
            var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.transform.SetParent(strikerPivot, false);
            log.transform.localPosition = new Vector3(0, -1.0f, 0);
            log.transform.localRotation = Quaternion.Euler(90, 0, 0);
            log.transform.localScale = new Vector3(.17f, .5f, .17f);
            log.GetComponent<Renderer>().sharedMaterial = wood;
            Destroy(log.GetComponent<Collider>());
            foreach (float z in new[] { -.3f, .3f })
                Part(strikerPivot, PrimitiveType.Cube, new Vector3(0, -.5f, z), new Vector3(.02f, 1, .02f), rope);
            Part(strikerPivot, PrimitiveType.Cube, new Vector3(0, -1.4f, .45f), new Vector3(.03f, .8f, .03f), rope);
            Part(strikerPivot, PrimitiveType.Sphere, new Vector3(0, -1.82f, .45f), new Vector3(.07f, .1f, .07f), MakeMaterial(new Color(.75f, .15f, .1f)));

            // A wooden sign that explains the exams, and the low exam desk nearby.
            Box("Bell sign post", center + new Vector3(1.25f, .6f, 1.2f), new Vector3(.06f, 1.2f, .06f), dark);
            var sign = Box("Bell sign", center + new Vector3(1.25f, 1.25f, 1.2f), new Vector3(.86f, .42f, .04f), fence);
            Destroy(sign.GetComponent<Collider>());
            var signText = Label("CAMPANA DEL EXAMEN\nJala la cuerda (E)", center + new Vector3(1.25f, 1.25f, 1.225f), .075f, new Color(.98f, .94f, .82f));
            signText.rotation = Quaternion.Euler(0, 180, 0);

            var desk = new Vector3(-7.2f, 0, -.7f);
            Box("Exam desk", desk + new Vector3(0, .72f, 0), new Vector3(1.0f, .06f, .8f), dark);
            foreach (float x in new[] { -.42f, .42f })
                foreach (float z in new[] { -.32f, .32f })
                    Box("Exam desk leg", desk + new Vector3(x, .35f, z), new Vector3(.06f, .7f, .06f), dark);
            examStation = AddSheet("Patio del templo", "el pupitre del examen", desk + new Vector3(0, .755f, -.05f), Vector3.up, Vector3.forward, false, KanjiLibrary.Ichi);
            examStation.brushRest = new Vector3(.42f, .2f, -.1f);

            AddInteractable("E: jalar la cuerda de la campana", strikerPivot.position + new Vector3(0, -1.5f, .45f), RingBell, null, 2.6f);
        }

        // Low bronze strike: a long inharmonic tone with slow beating.
        static float[] Gong(float seconds)
        {
            int length = (int)(SampleRate * seconds);
            var data = new float[length];
            float[] ratios = { 1, 2.13f, 2.96f, 4.11f, 5.42f, 6.8f };
            float[] amplitudes = { 1, .6f, .45f, .3f, .2f, .12f };
            float[] decays = { 6.5f, 4.2f, 3.2f, 2.2f, 1.4f, .9f };
            const float fundamental = 132;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float attack = Mathf.Clamp01(t / .012f);
                float sample = 0;
                for (int p = 0; p < ratios.Length; p++)
                {
                    float beat = 1 + .25f * Mathf.Sin(t * Mathf.PI * 2 * (.6f + p * .23f));
                    sample += Mathf.Sin(t * fundamental * ratios[p] * Mathf.PI * 2) * amplitudes[p] * Mathf.Exp(-t / decays[p] * 1.6f) * beat;
                }
                data[i] = sample * attack;
            }
            return data;
        }

        void PlayGong()
        {
            if (gongSource == null)
            {
                gongSource = gameObject.AddComponent<AudioSource>();
                gongSource.spatialBlend = 0;
                gongSource.volume = .85f;
                gongClip = MakeClip("Gong", Gong(7));
            }
            gongSource.PlayOneShot(gongClip);
        }

        void RingBell()
        {
            // The log swings back and strikes; the bell sways after the hit.
            Tween(1.4f, k =>
            {
                float swing = k < .45f ? -32 * Mathf.Sin(k / .45f * Mathf.PI * .5f) : -32 * (1 - BounceOut((k - .45f) / .55f));
                strikerPivot.localRotation = Quaternion.Euler(swing, 0, 0);
            });
            Tween(5, k =>
            {
                float sway = Mathf.Sin(k * Mathf.PI * 6) * 4 * (1 - k);
                bellPivot.localRotation = Quaternion.Euler(-sway, 0, 0);
            }, true, .6f);
            Tween(.1f, k => { if (k >= 1) PlayGong(); }, true, .6f);

            int next = ExamsPassed + 1;
            int completed = CompletedCount();
            if (ExamsPassed >= ExamsRequired) { ShowBellMessage("Ya aprobaste los " + ExamsRequired + " examenes. La campana suena por tu esfuerzo."); return; }
            if (completed < ExamCompletedNeeded(next))
            {
                ShowBellMessage("El sensei dice: \"Para el examen " + next + " debes saber " + ExamCompletedNeeded(next) + " kanji. Te faltan " + (ExamCompletedNeeded(next) - completed) + ".\"");
                return;
            }
            var known = new List<KanjiData>();
            foreach (var kanji in KanjiLibrary.All) if (BestScore(kanji) >= StrokeReview.PassScore) known.Add(kanji);
            var chosen = new List<KanjiData>();
            while (chosen.Count < 3 && known.Count > 0)
            {
                int index = Random.Range(0, known.Count);
                chosen.Add(known[index]);
                known.RemoveAt(index);
            }
            Tween(1.3f, k => { if (k >= 1) StartExam(chosen); });
        }

        void ShowBellMessage(string text)
        {
            bellMessage = text;
            bellMessageUntil = Time.time + 6;
        }

        // Also used by the capture tool to show an exam.
        void StartExam(List<KanjiData> chosen)
        {
            examKanji.Clear();
            examKanji.AddRange(chosen);
            examScores.Clear();
            examIndex = 0;
            examActive = true;
            examFinished = false;
            examStation.kanji = examKanji.ToArray();
            examStation.index = 0;
            if (station == examStation) SetStation(examStation);
            EnterStation(examStation);
        }

        void ExamEvaluated()
        {
            if (!examActive || review == null) return;
            if (examScores.Count > examIndex) examScores[examIndex] = review.Score;
            else examScores.Add(review.Score);
        }

        void NextExamKanji()
        {
            if (examIndex < examKanji.Count - 1)
            {
                examIndex++;
                examStation.index = examIndex;
                DrawSheet(examStation);
                brushPreset = Current.Brush;
                radius = brushSizes[brushPreset];
                ClearPaper();
                inkLoad = 1;
                return;
            }
            examFinished = true;
            if (ExamPassed())
            {
                PlayerPrefs.SetInt("KanjiBrush.exams", ExamsPassed + 1);
                PlayerPrefs.Save();
                PlayGong();
            }
        }

        bool ExamPassed()
        {
            if (examScores.Count < examKanji.Count) return false;
            foreach (int score in examScores) if (score < StrokeReview.PassScore) return false;
            return true;
        }

        void EndExam()
        {
            examActive = false;
            examFinished = false;
        }

        // The exam part of the writing panel.
        void DrawExamPanel()
        {
            GUILayout.Label(Title("EXAMEN " + Mathf.Min(ExamsPassed + (examFinished && ExamPassed() ? 0 : 1), ExamsRequired) + " DEL SENSEI"));
            if (examFinished)
            {
                bool passed = ExamPassed();
                string lines = "";
                for (int i = 0; i < examKanji.Count; i++)
                    lines += examKanji[i].Reading + ": " + (i < examScores.Count ? examScores[i] + " puntos" : "-") + "\n";
                GUILayout.Label(lines.TrimEnd());
                GUILayout.Label(passed ? "<b><color=#2f7a3a>Aprobado!</color></b> Nuevo rango: <b>" + RankName(CompletedCount()) + "</b>"
                                       : "<b><color=" + RedHex + ">No aprobado.</color></b> Necesitas " + StrokeReview.PassScore + " en los tres. Practica y vuelve a tocar la campana.");
                if (GUILayout.Button("Terminar el examen (E)", GUILayout.Height(30))) SetPractice(false);
                return;
            }
            GUILayout.Label("Kanji " + (examIndex + 1) + " de " + examKanji.Count + ". De memoria, sin guia ni ejemplo:");
            GUILayout.Label("<size=18><b>" + Current.Reading + "</b></size>  (" + Current.Meaning + ")   Trazos: " + playerStrokes.Count + " / " + Current.Strokes.Length);
            if (review != null)
            {
                GUILayout.Label("<b>" + review.Score + " / 100</b>  " + (review.Passed ? "bien" : "<color=" + RedHex + ">no alcanza</color>"));
                if (GUILayout.Button(examIndex < examKanji.Count - 1 ? "Siguiente kanji del examen" : "Ver el resultado", GUILayout.Height(30))) NextExamKanji();
            }
            else
            {
                if (GUILayout.Button("Revisar mi kanji (Enter)", GUILayout.Height(30))) RequestReview();
                if (KoiBlessing && !demoPlaying && GUILayout.Button("Bendicion del koi: ver el ejemplo (V)", GUILayout.Height(26))) UseKoiBlessing();
            }
        }

        void DrawBellMessage()
        {
            if (string.IsNullOrEmpty(bellMessage) || Time.time > bellMessageUntil) return;
            float width = Mathf.Min(620, Screen.width - 40);
            GUILayout.BeginArea(new Rect((Screen.width - width) * .5f, Screen.height - 120, width, 90), GUI.skin.box);
            GUILayout.Label("<size=14>" + bellMessage + "</size>");
            GUILayout.EndArea();
        }
    }
}
