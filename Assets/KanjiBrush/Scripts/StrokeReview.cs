using System.Collections.Generic;
using UnityEngine;

namespace KanjiBrush
{
    public static class StrokeMath
    {
        public static float Length(IList<Vector2> line)
        {
            float total = 0;
            for (int i = 1; i < line.Count; i++) total += Vector2.Distance(line[i - 1], line[i]);
            return total;
        }

        // Point at fraction t (0..1) of the stroke's arc length.
        public static Vector2 Sample(IList<Vector2> line, float t)
        {
            if (line.Count == 1) return line[0];
            float remaining = Mathf.Clamp01(t) * Length(line);
            for (int i = 1; i < line.Count; i++)
            {
                float segment = Vector2.Distance(line[i - 1], line[i]);
                if (remaining <= segment && segment > 0) return Vector2.Lerp(line[i - 1], line[i], remaining / segment);
                remaining -= segment;
            }
            return line[line.Count - 1];
        }

        public static Vector2[] Resample(IList<Vector2> line, int count)
        {
            var points = new Vector2[count];
            for (int i = 0; i < count; i++) points[i] = Sample(line, i / (float)(count - 1));
            return points;
        }
    }

    public sealed class ReviewResult
    {
        public int Score;
        public int Stars;
        public bool Passed;
        public float[] StrokeScores;
        public readonly List<string> Notes = new List<string>();
    }

    // Compares the player's strokes with the model, stroke by stroke and in order.
    // Both drawings are normalized first, so writing a bit bigger, smaller or off
    // center is fine: what matters is the shape, direction and order.
    public static class StrokeReview
    {
        public const int PassScore = 60;
        const int Samples = 24;
        // Pressure under which a stroke counts as finished in a fine point.
        public const float EndThreshold = .45f;

        // ends / endPressure are optional: when given, each stroke's ending is checked too
        // (harai and hane must finish light, tome must finish firm).
        public static ReviewResult Evaluate(IList<Vector2[]> model, IList<Vector2[]> player,
            IList<StrokeEnd> ends = null, IList<float> endPressure = null)
        {
            var result = new ReviewResult { StrokeScores = new float[model.Count] };
            if (player.Count == 0)
            {
                result.Notes.Add("Todavia no hay trazos.");
                return result;
            }
            var target = Normalize(model);
            var drawn = Normalize(player);
            int pairs = Mathf.Min(target.Count, drawn.Count);
            float total = 0;
            for (int i = 0; i < pairs; i++)
            {
                float forward = Mean(drawn[i], target[i], false);
                float backward = Mean(drawn[i], target[i], true);
                bool reversed = backward < forward - .06f && StrokeMath.Length(model[i]) > .15f;
                float shape = 1 - Mathf.Clamp01((Mathf.Min(forward, backward) - .04f) / .25f);
                if (reversed)
                {
                    shape *= .35f;
                    result.Notes.Add("Trazo " + (i + 1) + ": va en sentido contrario.");
                }
                else if (shape < .5f) result.Notes.Add("Trazo " + (i + 1) + ": la forma se aleja del modelo.");

                if (!reversed && ends != null && endPressure != null && i < ends.Count && i < endPressure.Count)
                {
                    bool wantLight = ends[i] != StrokeEnd.Tome;
                    bool light = endPressure[i] < EndThreshold;
                    if (wantLight != light)
                    {
                        shape *= .8f;
                        result.Notes.Add("Trazo " + (i + 1) + (wantLight
                            ? ": debia terminar en punta (" + StrokeStyle.Name(ends[i]) + "). Afina con Shift antes de soltar."
                            : ": debia terminar firme (tome). Detente con presion y luego suelta."));
                    }
                }

                int closest = i;
                float closestDistance = forward;
                for (int j = 0; j < target.Count; j++)
                {
                    float d = Mean(drawn[i], target[j], false);
                    if (d < closestDistance - .1f) { closest = j; closestDistance = d; }
                }
                if (closest != i) result.Notes.Add("Trazo " + (i + 1) + ": se parece al trazo " + (closest + 1) + " del modelo; revisa el orden.");

                result.StrokeScores[i] = shape;
                total += shape;
            }
            int missing = target.Count - pairs;
            int extra = drawn.Count - pairs;
            if (missing > 0) result.Notes.Add(missing == 1 ? "Falta 1 trazo." : "Faltan " + missing + " trazos.");
            if (extra > 0) result.Notes.Add(extra == 1 ? "Sobra 1 trazo." : "Sobran " + extra + " trazos.");

            result.Score = Mathf.Clamp(Mathf.RoundToInt(total / target.Count * 100 - extra * 12), 0, 100);
            // An incomplete kanji can't pass, however good the strokes so far.
            if (missing > 0) result.Score = Mathf.Min(result.Score, PassScore - 1);
            result.Stars = result.Score >= 90 ? 3 : result.Score >= 75 ? 2 : result.Score >= PassScore ? 1 : 0;
            result.Passed = result.Score >= PassScore;
            if (result.Notes.Count == 0)
                result.Notes.Add(result.Score >= 90 ? "Excelente: muy parecido al modelo." : "Bien hecho. Sigue practicando la forma.");
            return result;
        }

        static float Mean(Vector2[] a, Vector2[] b, bool reverse)
        {
            float sum = 0;
            for (int i = 0; i < Samples; i++) sum += Vector2.Distance(a[i], b[reverse ? Samples - 1 - i : i]);
            return sum / Samples;
        }

        // Fit all strokes together into a unit box, keeping proportions.
        static List<Vector2[]> Normalize(IList<Vector2[]> strokes)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var stroke in strokes)
                foreach (var p in stroke) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            Vector2 center = (min + max) * .5f;
            float size = Mathf.Max(.05f, Mathf.Max(max.x - min.x, max.y - min.y));
            var result = new List<Vector2[]>();
            foreach (var stroke in strokes)
            {
                var points = StrokeMath.Resample(stroke, Samples);
                for (int i = 0; i < points.Length; i++) points[i] = (points[i] - center) / size + new Vector2(.5f, .5f);
                result.Add(points);
            }
            return result;
        }
    }
}
