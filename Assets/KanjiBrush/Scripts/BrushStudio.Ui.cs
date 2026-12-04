using UnityEngine;

namespace KanjiBrush
{
    // Japanese style interface: panels like a hanging scroll, ink, red and paper colors,
    // and the approval moment (an ink splash and a seal that drops with a small bounce).
    public sealed partial class BrushStudio
    {
        static readonly Color InkColor = new Color(.13f, .10f, .08f);
        const string RedHex = "#9e1f16";
        GUISkin skin;
        Texture2D scrollTexture, buttonTexture, buttonHoverTexture, buttonActiveTexture, splashTexture, sealTexture;
        float celebrationStart = -100;
        bool bellRung;

        void EnsureSkin()
        {
            if (skin != null) return;
            scrollTexture = ScrollTexture();
            buttonTexture = FlatTexture(new Color32(38, 30, 26, 255), new Color32(92, 74, 58, 255));
            buttonHoverTexture = FlatTexture(new Color32(158, 31, 22, 255), new Color32(205, 90, 60, 255));
            buttonActiveTexture = FlatTexture(new Color32(110, 20, 14, 255), new Color32(160, 50, 35, 255));
            splashTexture = SplashTexture();

            skin = Instantiate(GUI.skin);
            skin.box.normal.background = scrollTexture;
            skin.box.border = new RectOffset(10, 10, 16, 16);
            skin.box.padding = new RectOffset(16, 16, 22, 18);
            skin.box.normal.textColor = InkColor;

            skin.label.normal.textColor = InkColor;
            skin.label.fontSize = 13;
            skin.label.wordWrap = true;
            skin.label.richText = true;

            foreach (var style in new[] { skin.button })
            {
                style.normal.background = buttonTexture;
                style.hover.background = buttonHoverTexture;
                style.active.background = buttonActiveTexture;
                style.focused.background = buttonTexture;
                style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = new Color(.97f, .93f, .84f);
                style.border = new RectOffset(3, 3, 3, 3);
                style.padding = new RectOffset(10, 10, 5, 5);
                style.fontSize = 13;
                style.fontStyle = FontStyle.Bold;
                style.richText = true;
            }
            skin.toggle.normal.textColor = skin.toggle.hover.textColor = skin.toggle.onNormal.textColor = skin.toggle.onHover.textColor = InkColor;
            skin.toggle.fontSize = 13;
            skin.scrollView.normal.background = null;

            // Text fields look like a strip of fresh paper with a dark ink frame.
            var field = FlatTexture(new Color32(252, 247, 234, 255), new Color32(92, 74, 58, 255));
            var fieldFocus = FlatTexture(new Color32(255, 252, 242, 255), new Color32(158, 31, 22, 255));
            skin.textField.normal.background = skin.textField.hover.background = field;
            skin.textField.focused.background = skin.textField.onFocused.background = fieldFocus;
            skin.textField.normal.textColor = skin.textField.hover.textColor = skin.textField.focused.textColor = InkColor;
            skin.textField.border = new RectOffset(3, 3, 3, 3);
            skin.textField.padding = new RectOffset(8, 8, 5, 5);
            skin.textField.fontSize = 16;
        }

        static string Title(string text) => "<size=15><b><color=" + RedHex + ">" + text + "</color></b></size>";

        Texture2D FlatTexture(Color32 fill, Color32 edge)
        {
            var data = new Color32[16 * 16];
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                    data[y * 16 + x] = x == 0 || y == 0 || x == 15 || y == 15 ? edge : fill;
            return MakeTexture("Boton", 16, 16, data, false);
        }

        // A hanging scroll: washi in the middle, darker edges, wooden rods top and bottom
        // and a thin red line under the top rod.
        Texture2D ScrollTexture()
        {
            const int w = 64, h = 96;
            var data = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int fromTop = h - 1 - y;
                    Color32 c;
                    if (fromTop < 11 || y < 11)
                    {
                        int k = fromTop < 11 ? fromTop : y;
                        float shade = .55f + .45f * Mathf.Sin(k / 10f * Mathf.PI);
                        c = new Color32((byte)(70 * shade + 20), (byte)(44 * shade + 12), (byte)(28 * shade + 8), 255);
                    }
                    else if (fromTop < 14 || y < 14) c = new Color32(158, 31, 22, 255);
                    else
                    {
                        float d = WashiAt(x * 2.7f, y * 2.7f);
                        int side = Mathf.Min(x, w - 1 - x);
                        float edge = side < 6 ? (6 - side) * 5 : 0;
                        c = new Color32((byte)Mathf.Clamp(240 + d - edge, 0, 255), (byte)Mathf.Clamp(229 + d - edge, 0, 255), (byte)Mathf.Clamp(203 + d - edge * 1.2f, 0, 255), 250);
                    }
                    data[y * w + x] = c;
                }
            return MakeTexture("Pergamino", w, h, data, false);
        }

        // An ink blot with droplets around it.
        Texture2D SplashTexture()
        {
            const int size = 256;
            var data = new Color32[size * size];
            var random = new System.Random(5);
            var drops = new Vector3[18];
            for (int i = 0; i < drops.Length; i++)
            {
                float a = (float)(random.NextDouble() * Mathf.PI * 2);
                float r = .34f + .13f * (float)random.NextDouble();
                drops[i] = new Vector3(.5f + Mathf.Cos(a) * r, .5f + Mathf.Sin(a) * r, .008f + .03f * (float)random.NextDouble());
            }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float dx = u - .5f, dy = v - .5f;
                    float angle = Mathf.Atan2(dy, dx);
                    float edge = .24f + .05f * Mathf.PerlinNoise(Mathf.Cos(angle) * 3 + 3, Mathf.Sin(angle) * 3 + 3) + .04f * Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 7)), 8);
                    float inside = Mathf.Clamp01((edge - Mathf.Sqrt(dx * dx + dy * dy)) * size / 1.5f);
                    foreach (var drop in drops)
                    {
                        float d = Vector2.Distance(new Vector2(u, v), new Vector2(drop.x, drop.y));
                        inside = Mathf.Max(inside, Mathf.Clamp01((drop.z - d) * size / 1.2f));
                    }
                    byte tone = (byte)(18 + 10 * Mathf.PerlinNoise(u * 20, v * 20));
                    data[y * size + x] = new Color32(tone, (byte)(tone - 3), (byte)(tone - 5), (byte)(inside * 235));
                }
            return MakeTexture("Salpicadura", size, size, data, false);
        }

        // A hanko seal with the approved kanji in paper color over red.
        Texture2D SealTexture(KanjiData kanji)
        {
            const int size = 128;
            var data = new Color32[size * size];
            var random = new System.Random(kanji.Id.GetHashCode());
            var red = new Color32(176, 30, 24, 255);
            var light = new Color32(246, 232, 214, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float corner = Mathf.Max(0, Mathf.Max(Mathf.Abs(x - 63.5f), Mathf.Abs(y - 63.5f)) - 52);
                    bool inSeal = Mathf.Abs(x - 63.5f) < 60 && Mathf.Abs(y - 63.5f) < 60 && corner < 8;
                    int ring = Mathf.Max(Mathf.Abs(x - 64), Mathf.Abs(y - 64));
                    bool frame = ring >= 49 && ring <= 52;
                    data[y * size + x] = !inSeal ? new Color32(0, 0, 0, 0) : frame ? light : red;
                }
            var mapping = new Mapping(24, 24, 80, 80);
            for (int i = 0; i < kanji.Strokes.Length; i++)
                DrawBrushStroke(data, size, kanji.Strokes[i], kanji.Ends[i], mapping, Mathf.Max(18, brushSizes[kanji.Brush]), light, 0, 1);
            // Worn stamp: a few pale specks.
            for (int i = 0; i < 260; i++)
            {
                int index = random.Next(data.Length);
                if (data[index].a > 0) data[index] = new Color32(data[index].r, data[index].g, data[index].b, 120);
            }
            if (sealTexture != null) { generatedTextures.Remove(sealTexture); Destroy(sealTexture); }
            return MakeTexture("Sello", size, size, data, false);
        }

        void Celebrate()
        {
            if (virtualReality || desktopCamera == null) { PlayBell(); return; }
            EnsureSkin();
            sealTexture = SealTexture(Current);
            celebrationStart = Time.time;
            bellRung = false;
        }

        static float BounceOut(float t)
        {
            if (t < 1 / 2.75f) return 7.5625f * t * t;
            if (t < 2 / 2.75f) { t -= 1.5f / 2.75f; return 7.5625f * t * t + .75f; }
            if (t < 2.5f / 2.75f) { t -= 2.25f / 2.75f; return 7.5625f * t * t + .9375f; }
            t -= 2.625f / 2.75f;
            return 7.5625f * t * t + .984375f;
        }

        void DrawCelebration()
        {
            float t = Time.time - celebrationStart;
            if (t > 3.2f || sealTexture == null || !practicing) return;
            if (Event.current.type != EventType.Repaint) return;
            Vector3 anchor = paperCenter + PaperRight * (paperSize.x * .3f) - PaperUp * (paperSize.y * .25f);
            Vector3 screen = desktopCamera.WorldToScreenPoint(anchor);
            var center = new Vector2(screen.x, Screen.height - screen.y);
            float unit = desktopCamera.pixelHeight * .17f;
            float fade = t < 2.2f ? 1 : 1 - (t - 2.2f) / 1f;

            float grow = Mathf.Clamp01(t / .16f);
            float splash = unit * 2.3f * (.35f + .65f * (1 - (1 - grow) * (1 - grow)));
            GUI.color = new Color(1, 1, 1, .9f * fade);
            GUI.DrawTexture(new Rect(center.x - splash * .5f, center.y - splash * .5f, splash, splash), splashTexture);

            if (t > .22f)
            {
                float k = Mathf.Clamp01((t - .22f) / .5f);
                float scale = Mathf.Lerp(2.6f, 1, BounceOut(k));
                if (!bellRung && k >= 1 / 2.75f) { bellRung = true; PlayBell(); }
                float size = unit * scale;
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(-8, center);
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(k * 4) * fade);
                GUI.DrawTexture(new Rect(center.x - size * .5f, center.y - size * .5f, size, size), sealTexture);
                GUI.matrix = matrix;
            }
            GUI.color = Color.white;
        }

        void DestroyUi()
        {
            if (skin != null) Destroy(skin);
        }
    }
}
