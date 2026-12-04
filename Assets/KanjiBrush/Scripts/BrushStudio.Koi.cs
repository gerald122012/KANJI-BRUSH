using System.Collections.Generic;
using UnityEngine;

namespace KanjiBrush
{
    // Feeding the koi: at the pond behind the door (門) or at the river (川), E throws food on the
    // water and the koi gather to eat it. Fed koi give their blessing: in the next exam the player
    // may watch the example once (V).
    public sealed partial class BrushStudio
    {
        const string KoiKey = "KanjiBrush.koi";
        const float FeedDuration = 9;
        static readonly Vector3 PondCenter = new Vector3(.2f, 0, -3.1f);

        Interactable riverFeeding;
        List<Koi> feedList;
        Vector3 feedPoint;
        float feedTime = -1;
        bool koiDemo;
        readonly List<GameObject> pellets = new List<GameObject>();
        Material pelletMaterial;

        static bool KoiBlessing => PlayerPrefs.GetInt(KoiKey, 0) == 1;

        void BuildKoiFeeding()
        {
            AddInteractable("E: dar de comer a los koi", PondCenter + new Vector3(0, .1f, 0), () => FeedKoi(pondKoi, PondPoint()),
                () => feedTime < 0 && BestScore(KanjiLibrary.Mon) >= StrokeReview.PassScore, 3.2f);
            riverFeeding = AddInteractable("E: dar de comer a los koi del rio", new Vector3(10, .1f, .5f), () => FeedKoi(riverKoi, RiverPoint()),
                () => feedTime < 0 && BestScore(KanjiLibrary.Kawa) >= StrokeReview.PassScore, 3.2f);
        }

        Vector3 Eye => desktopCamera != null ? desktopCamera.transform.position : PondCenter;

        // The food lands on the water on the player's side of the pond.
        Vector3 PondPoint()
        {
            Vector3 toward = Eye - PondCenter;
            toward.y = 0;
            if (toward.sqrMagnitude < 1e-4f) toward = Vector3.forward;
            toward.Normalize();
            return PondCenter + new Vector3(toward.x * .62f, .02f, toward.z * .38f);
        }

        Vector3 RiverPoint() => new Vector3(10, .02f, Mathf.Clamp(Eye.z, -4, 5));

        void FeedKoi(List<Koi> list, Vector3 point)
        {
            if (pelletMaterial == null) pelletMaterial = MakeMaterial(new Color(.55f, .36f, .18f));
            feedList = list;
            feedPoint = point;
            feedTime = 0;
            var random = new System.Random((int)(Time.time * 100));
            for (int i = 0; i < 12; i++)
            {
                float a = (float)random.NextDouble() * Mathf.PI * 2, r = .05f + .2f * (float)random.NextDouble();
                var pellet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(pellet, "Comida de koi", point + new Vector3(Mathf.Cos(a) * r, .3f, Mathf.Sin(a) * r), Vector3.one * .028f, pelletMaterial);
                Destroy(pellet.GetComponent<Collider>());
                pellet.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pellets.Add(pellet);
                // The pellets fall onto the water and float there.
                var piece = pellet.transform;
                Vector3 from = piece.position, to = new Vector3(from.x, point.y, from.z);
                Tween(.35f + .02f * i, k => piece.position = Vector3.Lerp(from, to, k * k));
            }
            ShowBellMessage("Lanzas comida al agua... los koi se acercan.");
        }

        void UpdateFeeding(Vector3 eye)
        {
            if (riverFeeding != null) riverFeeding.position = new Vector3(10, .1f, Mathf.Clamp(eye.z, -4, 5));
            if (feedTime < 0) return;
            feedTime += Time.deltaTime;
            // The koi eat the pellets one by one.
            for (int i = 0; i < pellets.Count; i++)
                if (pellets[i] != null && pellets[i].activeSelf && feedTime > 2.2f + i * .5f) pellets[i].SetActive(false);
            if (feedTime < FeedDuration) return;
            feedTime = -1;
            foreach (var pellet in pellets) if (pellet != null) Destroy(pellet);
            pellets.Clear();
            if (!KoiBlessing)
            {
                PlayerPrefs.SetInt(KoiKey, 1);
                PlayerPrefs.Save();
                ShowBellMessage("Bendicion del koi: en tu proximo examen podras ver el ejemplo una vez (V).");
            }
            else ShowBellMessage("Los koi estan contentos. Ya tienes su bendicion para el proximo examen.");
        }

        // While they eat, the koi leave their path and circle the food.
        Vector3 KoiAt(Koi koi, List<Koi> list, float t)
        {
            Vector3 path = KoiPosition(koi, t);
            if (list != feedList || feedTime < 0) return path;
            float w = Mathf.SmoothStep(0, 1, Mathf.Min(feedTime / 1.6f, (FeedDuration - feedTime) / 1.6f));
            float a = koi.phase * 2.1f + t * 1.4f;
            float r = .14f + .06f * Mathf.Sin(koi.phase * 3);
            var food = new Vector3(feedPoint.x + Mathf.Cos(a) * r, koi.center.y, feedPoint.z + Mathf.Sin(a) * r);
            return Vector3.Lerp(path, food, w);
        }

        // In an exam, the koi blessing shows the example once.
        void UseKoiBlessing()
        {
            if (!examActive || !KoiBlessing || examFinished) return;
            PlayerPrefs.SetInt(KoiKey, 0);
            PlayerPrefs.Save();
            koiDemo = true;
            StartDemo();
            koiDemo = false;
        }
    }
}
