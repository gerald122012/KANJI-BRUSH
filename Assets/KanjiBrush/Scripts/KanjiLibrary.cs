using UnityEngine;

namespace KanjiBrush
{
    // How a stroke finishes, the three classic shodo endings.
    public enum StrokeEnd { Tome, Harai, Hane }

    // A kanji described by its strokes, in stroke order. Coordinates live in a
    // unit box (x to the right, y upwards), so no Japanese font is needed to
    // draw the model, animate the example or compare the player's strokes.
    public sealed class KanjiData
    {
        public readonly string Id;
        public readonly string Reading;
        public readonly string Meaning;
        // Recommended brush: 0 Fino, 1 Mediano, 2 Grueso.
        public readonly int Brush;
        public readonly StrokeEnd[] Ends;
        public readonly Vector2[][] Strokes;

        // ends: one letter per stroke, T = tome, H = harai, K = hane.
        public KanjiData(string id, string reading, string meaning, int brush, string ends, params Vector2[][] strokes)
        {
            Id = id;
            Reading = reading;
            Meaning = meaning;
            Brush = brush;
            Strokes = strokes;
            Ends = new StrokeEnd[strokes.Length];
            for (int i = 0; i < strokes.Length; i++)
            {
                char c = i < ends.Length ? ends[i] : 'T';
                Ends[i] = c == 'H' ? StrokeEnd.Harai : c == 'K' ? StrokeEnd.Hane : StrokeEnd.Tome;
            }
        }
    }

    // Brush pressure along a model stroke: a firm entry, a steady body and the ending.
    // The example animation and the faint guide use it to show the right thickness.
    public static class StrokeStyle
    {
        public static float Pressure(StrokeEnd end, float t)
        {
            float p = t < .1f ? 1f : t < .22f ? Mathf.Lerp(1, .85f, (t - .1f) / .12f) : .85f;
            switch (end)
            {
                case StrokeEnd.Tome:
                    if (t > .86f) p = Mathf.Lerp(.85f, 1, (t - .86f) / .14f);
                    break;
                case StrokeEnd.Harai:
                    if (t > .55f) p = Mathf.Lerp(.85f, .03f, Mathf.SmoothStep(0, 1, (t - .55f) / .45f));
                    break;
                case StrokeEnd.Hane:
                    if (t > .8f) p = Mathf.Lerp(.85f, .08f, (t - .8f) / .2f);
                    break;
            }
            return p;
        }

        public static string Name(StrokeEnd end) =>
            end == StrokeEnd.Tome ? "tome" : end == StrokeEnd.Harai ? "harai" : "hane";

        public static string Hint(StrokeEnd end)
        {
            switch (end)
            {
                case StrokeEnd.Harai: return "HARAI (barrido): al final manten Shift para afinar hasta una punta.";
                case StrokeEnd.Hane: return "HANE (gancho): haz el gancho final y afina rapido con Shift.";
                default: return "TOME (detener): al final frena, presiona un instante y suelta el clic.";
            }
        }
    }

    public static class KanjiLibrary
    {
        static Vector2[] S(params float[] xy)
        {
            var points = new Vector2[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            return points;
        }

        // 一 二 三: mesa de la sala de practica
        public static readonly KanjiData Ichi = new KanjiData("uno", "Ichi", "uno", 2, "T",
            S(.1f, .5f, .9f, .5f));
        public static readonly KanjiData Ni = new KanjiData("dos", "Ni", "dos", 1, "TT",
            S(.22f, .68f, .78f, .68f),
            S(.1f, .3f, .9f, .3f));
        public static readonly KanjiData San = new KanjiData("tres", "San", "tres", 1, "TTT",
            S(.2f, .8f, .8f, .8f),
            S(.28f, .5f, .72f, .5f),
            S(.1f, .18f, .9f, .18f));

        // 門: la puerta de la sala
        public static readonly KanjiData Mon = new KanjiData("puerta", "Mon", "puerta, porton", 0, "TTTTTKTT",
            S(.16f, .92f, .16f, .06f),
            S(.16f, .92f, .42f, .92f, .42f, .6f),
            S(.16f, .76f, .42f, .76f),
            S(.16f, .6f, .42f, .6f),
            S(.58f, .92f, .58f, .6f),
            S(.58f, .92f, .86f, .92f, .86f, .08f, .79f, .13f),
            S(.58f, .76f, .86f, .76f),
            S(.58f, .6f, .86f, .6f));

        // 木 川 山 石: jardin
        public static readonly KanjiData Ki = new KanjiData("arbol", "Ki", "arbol", 1, "TTHH",
            S(.12f, .68f, .88f, .68f),
            S(.5f, .92f, .5f, .06f),
            S(.48f, .66f, .32f, .42f, .1f, .22f),
            S(.52f, .66f, .68f, .42f, .9f, .22f));
        public static readonly KanjiData Kawa = new KanjiData("rio", "Kawa", "rio", 1, "HTT",
            S(.22f, .88f, .22f, .45f, .12f, .12f),
            S(.5f, .8f, .5f, .22f),
            S(.8f, .9f, .8f, .08f));
        public static readonly KanjiData Yama = new KanjiData("montana", "Yama", "montana", 1, "TTT",
            S(.5f, .9f, .5f, .15f),
            S(.15f, .62f, .15f, .15f, .85f, .15f),
            S(.85f, .62f, .85f, .15f));
        public static readonly KanjiData Ishi = new KanjiData("piedra", "Ishi", "piedra", 1, "THTTT",
            S(.1f, .86f, .9f, .86f),
            S(.46f, .86f, .36f, .6f, .1f, .28f),
            S(.36f, .5f, .36f, .08f),
            S(.36f, .5f, .82f, .5f, .82f, .08f),
            S(.36f, .1f, .82f, .1f));

        // 火 水 日 月: patio del templo
        public static readonly KanjiData Hi = new KanjiData("fuego", "Hi", "fuego", 1, "THHH",
            S(.22f, .7f, .32f, .52f),
            S(.78f, .72f, .66f, .52f),
            S(.5f, .92f, .48f, .55f, .32f, .28f, .1f, .1f),
            S(.52f, .48f, .7f, .28f, .92f, .1f));
        public static readonly KanjiData Mizu = new KanjiData("agua", "Mizu", "agua", 1, "KHHH",
            S(.5f, .93f, .5f, .1f, .42f, .16f),
            S(.14f, .64f, .38f, .64f, .12f, .24f),
            S(.84f, .76f, .58f, .56f),
            S(.56f, .56f, .72f, .36f, .92f, .14f));
        public static readonly KanjiData Nichi = new KanjiData("sol", "Nichi / Hi", "sol, dia", 1, "TTTT",
            S(.25f, .88f, .25f, .1f),
            S(.25f, .88f, .75f, .88f, .75f, .1f),
            S(.25f, .5f, .75f, .5f),
            S(.25f, .12f, .75f, .12f));
        public static readonly KanjiData Tsuki = new KanjiData("luna", "Tsuki", "luna, mes", 1, "HKTT",
            S(.28f, .88f, .28f, .4f, .24f, .22f, .12f, .08f),
            S(.28f, .88f, .75f, .88f, .75f, .12f, .66f, .08f),
            S(.28f, .62f, .75f, .62f),
            S(.28f, .38f, .75f, .38f));

        public static readonly KanjiData[] All = { Ichi, Ni, San, Mon, Ki, Kawa, Yama, Ishi, Hi, Mizu, Nichi, Tsuki };

        // Secret kanji, revealed by the ema wishes (not part of the 12 of the dojo).
        public static readonly KanjiData Ame = new KanjiData("lluvia", "Ame", "lluvia", 1, "TTKTTTTT",
            S(.12f, .9f, .88f, .9f),
            S(.2f, .72f, .2f, .08f),
            S(.2f, .72f, .8f, .72f, .8f, .12f, .72f, .06f),
            S(.5f, .9f, .5f, .3f),
            S(.31f, .6f, .38f, .53f),
            S(.31f, .4f, .38f, .33f),
            S(.62f, .6f, .69f, .53f),
            S(.62f, .4f, .69f, .33f));
        public static readonly KanjiData Hana = new KanjiData("flor", "Hana", "flor", 1, "TTTHTHK",
            S(.1f, .8f, .9f, .8f),
            S(.34f, .93f, .36f, .67f),
            S(.66f, .93f, .64f, .67f),
            S(.38f, .62f, .26f, .44f, .12f, .32f),
            S(.27f, .48f, .27f, .06f),
            S(.76f, .58f, .62f, .46f, .5f, .4f),
            S(.56f, .64f, .56f, .14f, .62f, .08f, .88f, .08f, .9f, .2f));
    }
}
