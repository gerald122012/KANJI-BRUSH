using System.Collections.Generic;
using UnityEngine;

namespace KanjiBrush
{
    // Album of seals: every kanji of the game, with the player's own brushwork and seal once it is
    // approved, or a pale silhouette and a hint of where to find it. Below, compound kanji that
    // unlock when their parts are completed (日 + 月 = 明...), drawn from the parts' strokes.
    public sealed partial class BrushStudio
    {
        sealed class Compound
        {
            public string id, reading, meaning, recipe;
            public KanjiData[] parts;
            public KanjiData kanji; // the whole compound as one kanji, written on the ema
            public Rect[] boxes; // where each part goes, in a unit box (x right, y up)
            public Texture2D texture, locked;
        }

        bool albumOpen, albumDirty = true, confirmReset;
        Vector2 albumScroll;
        readonly Dictionary<string, Texture2D> albumTextures = new Dictionary<string, Texture2D>();
        List<Compound> compounds;

        bool NightUnlocked => BestScore(KanjiLibrary.Tsuki) >= StrokeReview.PassScore;

        void OpenAlbum()
        {
            albumOpen = true;
            confirmReset = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        static List<Compound> BuildCompounds()
        {
            var ki = KanjiLibrary.Ki;
            var list = new List<Compound>
            {
                new Compound { reading = "Mei / Akarui", meaning = "brillante", recipe = "sol + luna", parts = new[] { KanjiLibrary.Nichi, KanjiLibrary.Tsuki },
                    boxes = new[] { Rect.MinMaxRect(.04f, .22f, .40f, .80f), Rect.MinMaxRect(.44f, .04f, .96f, .96f) } },
                new Compound { reading = "Hayashi", meaning = "bosque", recipe = "arbol + arbol", parts = new[] { ki, ki },
                    boxes = new[] { Rect.MinMaxRect(.02f, .04f, .50f, .96f), Rect.MinMaxRect(.50f, .04f, .98f, .96f) } },
                new Compound { reading = "Mori", meaning = "bosque denso", recipe = "arbol x3", parts = new[] { ki, ki, ki },
                    boxes = new[] { Rect.MinMaxRect(.25f, .50f, .75f, .98f), Rect.MinMaxRect(.02f, .02f, .50f, .50f), Rect.MinMaxRect(.50f, .02f, .98f, .50f) } },
                new Compound { reading = "Hono", meaning = "llama", recipe = "fuego + fuego", parts = new[] { KanjiLibrary.Hi, KanjiLibrary.Hi },
                    boxes = new[] { Rect.MinMaxRect(.22f, .52f, .78f, .98f), Rect.MinMaxRect(.12f, .02f, .88f, .52f) } },
                new Compound { reading = "Iwa", meaning = "roca, penasco", recipe = "montana + piedra", parts = new[] { KanjiLibrary.Yama, KanjiLibrary.Ishi },
                    boxes = new[] { Rect.MinMaxRect(.20f, .58f, .80f, .98f), Rect.MinMaxRect(.08f, .02f, .92f, .58f) } },
                new Compound { reading = "Ma / Aida", meaning = "espacio, entre", recipe = "puerta + sol", parts = new[] { KanjiLibrary.Mon, KanjiLibrary.Nichi },
                    boxes = new[] { Rect.MinMaxRect(.02f, .02f, .98f, .98f), Rect.MinMaxRect(.34f, .12f, .64f, .52f) } },
            };
            // Each compound is also a kanji of its own, written on the ema of the temple.
            string[] ids = { "ema_mei", "ema_hayashi", "ema_mori", "ema_hono", "ema_iwa", "ema_ma" };
            for (int i = 0; i < list.Count; i++)
            {
                list[i].id = ids[i];
                list[i].kanji = ComposeKanji(list[i]);
            }
            return list;
        }

        bool Unlocked(Compound compound)
        {
            foreach (var part in compound.parts) if (BestScore(part) < StrokeReview.PassScore) return false;
            return true;
        }

        Texture2D CompoundTexture(Compound compound, bool locked)
        {
            const int size = 128;
            var buffer = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    buffer[y * size + x] = WashiPixel(x * 2, y * 2, 0, 0, false);
            var ink = locked ? new Color32(214, 206, 190, 255) : new Color32(25, 22, 20, 255);
            for (int p = 0; p < compound.parts.Length; p++)
            {
                var part = compound.parts[p];
                var box = compound.boxes[p];
                var mapping = new Mapping(size * (.08f + box.xMin * .84f), size * (.08f + box.yMin * .84f), size * box.width * .84f, size * box.height * .84f);
                for (int i = 0; i < part.Strokes.Length; i++)
                    DrawBrushStroke(buffer, size, part.Strokes[i], part.Ends[i], mapping, brushSizes[part.Brush], ink, 0, 1);
            }
            var texture = MakeTexture(locked ? "Compuesto bloqueado" : "Compuesto", size, size, buffer, false);
            return texture;
        }

        Texture2D AlbumTexture(KanjiData kanji)
        {
            if (albumDirty)
            {
                foreach (var old in albumTextures.Values) { generatedTextures.Remove(old); Destroy(old); }
                albumTextures.Clear();
                albumDirty = false;
            }
            if (albumTextures.TryGetValue(kanji.Id, out var texture)) return texture;
            bool done = BestScore(kanji) >= StrokeReview.PassScore;
            texture = MakeTexture("Album " + kanji.Id, SheetResolution, SheetResolution, SheetPixels(kanji, !done), false);
            albumTextures[kanji.Id] = texture;
            return texture;
        }

        string WhereIs(KanjiData kanji)
        {
            foreach (var target in stations)
                foreach (var k in target.kanji)
                    if (k == kanji) return target.zone + ", en " + target.objectName;
            return "";
        }

        void DrawAlbum()
        {
            float width = Mathf.Min(Screen.width - 40, 1100), height = Screen.height - 40;
            GUILayout.BeginArea(new Rect((Screen.width - width) * .5f, 20, width, height), GUI.skin.box);
            int completed = CompletedCount();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Title("ALBUM DE SELLOS") + "   " + completed + " de " + KanjiLibrary.All.Length + " kanji   Rango: <b>" + RankName(completed) + "</b>");
            if (GUILayout.Button("Cerrar (B)", GUILayout.Width(110), GUILayout.Height(26))) albumOpen = false;
            GUILayout.EndHorizontal();
            if (progressReset) GUILayout.Label("<b><color=" + RedHex + ">Progreso borrado. Vuelve a darle a Play para empezar de cero.</color></b>");
            albumScroll = GUILayout.BeginScrollView(albumScroll);

            const int columns = 6;
            float card = (width - 60) / columns - 6;
            var all = KanjiLibrary.All;
            for (int row = 0; row * columns < all.Length; row++)
            {
                GUILayout.BeginHorizontal();
                for (int column = 0; column < columns; column++)
                {
                    int index = row * columns + column;
                    if (index >= all.Length) break;
                    var kanji = all[index];
                    int best = BestScore(kanji);
                    bool done = best >= StrokeReview.PassScore;
                    GUILayout.BeginVertical(GUILayout.Width(card));
                    GUILayout.Label(AlbumTexture(kanji), GUILayout.Width(card - 4), GUILayout.Height((card - 4) * .85f));
                    string stars = best >= 90 ? "***" : best >= 75 ? "**" : done ? "*" : "";
                    GUILayout.Label("<b>" + kanji.Reading + "</b> - " + kanji.Meaning + "\n" +
                        (done ? "<color=" + RedHex + ">" + stars + "</color> " + best + " puntos"
                              : "<size=11>Buscalo: " + WhereIs(kanji) + (best >= 0 ? " (mejor: " + best + ")" : "") + "</size>"));
                    GUILayout.EndVertical();
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(6);
            }

            GUILayout.Space(8);
            GUILayout.Label(Title("KANJI COMPUESTOS") + "   Se forman con kanji que ya sabes escribir.");
            if (compounds == null) compounds = BuildCompounds();
            GUILayout.BeginHorizontal();
            foreach (var compound in compounds)
            {
                bool open = Unlocked(compound);
                if (open && compound.texture == null) compound.texture = CompoundTexture(compound, false);
                if (!open && compound.locked == null) compound.locked = CompoundTexture(compound, true);
                GUILayout.BeginVertical(GUILayout.Width(card));
                GUILayout.Label(open ? compound.texture : compound.locked, GUILayout.Width(card * .7f), GUILayout.Height(card * .7f));
                bool hung = BestScore(compound.kanji) >= StrokeReview.PassScore;
                GUILayout.Label(open ? "<b>" + compound.reading + "</b> - " + compound.meaning + "\n<size=11>" + compound.recipe + (hung ? " | <color=" + RedHex + ">ema colgada</color>" : " | al ema") + "</size>"
                                     : "<b>?</b>\n<size=11>Completa: " + compound.recipe + "</size>");
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(14);
            GUILayout.Label("<size=11>Tus kanji aprobados se guardan y aparecen en las hojas del mundo la proxima vez que juegues.</size>");
            if (!confirmReset)
            {
                if (GUILayout.Button("Borrar mi progreso...", GUILayout.Width(200), GUILayout.Height(24))) confirmReset = true;
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Se borran todas las puntuaciones y los kanji guardados. No se puede deshacer.");
                if (GUILayout.Button("Si, borrar", GUILayout.Width(110), GUILayout.Height(24))) { ResetProgress(); confirmReset = false; }
                if (GUILayout.Button("Cancelar", GUILayout.Width(100), GUILayout.Height(24))) confirmReset = false;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
