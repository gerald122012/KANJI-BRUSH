using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace KanjiBrush
{
    // Ema: wooden wish tablets at the temple. The compound kanji unlocked in the album
    // (日 + 月 = 明...) are written on the big tablet of the ema rack, and every approved wish stays
    // hung on the rack. Each new wish brings a reward: 1 the master brush, 2 the rain (and the
    // secret kanji 雨), 3 the night cherry with its lanterns (and the secret kanji 花).
    public sealed partial class BrushStudio
    {
        Station emaStation, rainStation, hanaStation;
        readonly Dictionary<string, Transform> hungEma = new Dictionary<string, Transform>();
        readonly List<Lantern> yozakura = new List<Lantern>();
        readonly List<GameObject> yozakuraParts = new List<GameObject>();
        Material brushShaft, brushBand;
        ParticleSystem rain;
        AudioSource rainSource;
        bool masterBrush, rainUnlocked, raining, yozakuraLit;
        float rainLevel;

        const string RainKey = "KanjiBrush.rain";
        static readonly Vector3 EmaRack = new Vector3(-6.0f, 0, 2.5f);

        // Every kanji that can be written somewhere: the 12 of the dojo, the ema compounds and the
        // two secret kanji.
        IEnumerable<KanjiData> WritableKanji()
        {
            foreach (var kanji in KanjiLibrary.All) yield return kanji;
            foreach (var compound in compounds) yield return compound.kanji;
            yield return KanjiLibrary.Ame;
            yield return KanjiLibrary.Hana;
        }

        int EmaCount
        {
            get
            {
                int count = 0;
                foreach (var compound in compounds) if (BestScore(compound.kanji) >= StrokeReview.PassScore) count++;
                return count;
            }
        }

        Compound CompoundOf(KanjiData kanji)
        {
            foreach (var compound in compounds) if (compound.kanji == kanji) return compound;
            return null;
        }

        // A compound written as a single kanji: the parts' strokes squeezed into their boxes.
        static KanjiData ComposeKanji(Compound compound)
        {
            var strokes = new List<Vector2[]>();
            string ends = "";
            for (int p = 0; p < compound.parts.Length; p++)
            {
                var part = compound.parts[p];
                var box = compound.boxes[p];
                for (int i = 0; i < part.Strokes.Length; i++)
                {
                    var points = new Vector2[part.Strokes[i].Length];
                    for (int k = 0; k < points.Length; k++)
                        points[k] = new Vector2(box.xMin + part.Strokes[i][k].x * box.width, box.yMin + part.Strokes[i][k].y * box.height);
                    strokes.Add(points);
                    ends += part.Ends[i] == StrokeEnd.Harai ? 'H' : part.Ends[i] == StrokeEnd.Hane ? 'K' : 'T';
                }
            }
            return new KanjiData(compound.id, compound.reading, compound.meaning, 0, ends, strokes.ToArray());
        }

        // ---------- The rack, the secret sheets and the night cherry ----------

        void BuildEma()
        {
            var post = MakeMaterial(new Color(.22f, .13f, .08f));
            var roof = MakeMaterial(new Color(.12f, .11f, .12f));
            foreach (float z in new[] { -1.15f, 1.15f })
                Box("Ema post", EmaRack + new Vector3(0, 1.2f, z), new Vector3(.1f, 2.4f, .1f), post);
            Box("Ema beam", EmaRack + new Vector3(0, 2.3f, 0), new Vector3(.1f, .08f, 2.4f), post);
            Box("Ema roof", EmaRack + new Vector3(-.05f, 2.45f, 0), new Vector3(.62f, .06f, 2.7f), roof);
            Box("Ema low bar", EmaRack + new Vector3(0, .9f, 0), new Vector3(.08f, .06f, 2.3f), post);
            // The big tablet: a wooden board with the paper on its face.
            Box("Ema board", EmaRack + new Vector3(0, 1.33f, 0), new Vector3(.04f, .66f, .8f), fence);
            var signText = Label("EMA - TABLILLAS DE DESEOS\nEscribe aqui tus kanji compuestos", EmaRack + new Vector3(.06f, 2.36f, 0), .04f, new Color(.98f, .94f, .82f));
            signText.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            emaStation = AddSheet("Patio del templo", "la tablilla ema", EmaRack + new Vector3(.022f, 1.33f, 0), Vector3.right, Vector3.up, false,
                compounds.ConvertAll(c => c.kanji).ToArray());
            emaStation.brushRest = Vector3.right * .12f;

            // 雨: a small roofed stele by the temple wall, hidden until the second wish.
            var rainStone = new Vector3(-4.9f, 0, 4.9f);
            var rainProps = new List<GameObject>
            {
                Box("Rain stele", rainStone + new Vector3(0, .85f, 0), new Vector3(.85f, 1.7f, .3f), stone),
                Box("Rain stele roof", rainStone + new Vector3(0, 1.76f, -.05f), new Vector3(1.05f, .08f, .5f), roof),
            };
            rainStation = AddSheet("Patio del templo", "la piedra de la lluvia", rainStone + new Vector3(0, 1.25f, -.152f), Vector3.back, Vector3.up, true, KanjiLibrary.Ame);
            HideStation(rainStation, rainProps);

            // 花: a wooden board in front of the temple sakura, hidden until the third wish.
            var hanaBoard = new Vector3(-9.6f, 0, -2.3f);
            var hanaProps = new List<GameObject>();
            foreach (float x in new[] { -.38f, .38f })
                hanaProps.Add(Box("Hana post", hanaBoard + new Vector3(x, .8f, .03f), new Vector3(.07f, 1.6f, .07f), post));
            hanaProps.Add(Box("Hana board", hanaBoard + new Vector3(0, 1.3f, 0), new Vector3(.8f, .7f, .04f), fence));
            hanaStation = AddSheet("Patio del templo", "el letrero del cerezo", hanaBoard + new Vector3(0, 1.25f, .022f), Vector3.forward, Vector3.up, true, KanjiLibrary.Hana);
            HideStation(hanaStation, hanaProps);

            // Paper lanterns hanging from the sakura branches: lit for good after the third wish.
            var tree = new Vector3(-9.6f, 0, -3.3f);
            foreach (var spot in new[] { new Vector3(.9f, 1.95f, .35f), new Vector3(-.8f, 2.05f, -.3f), new Vector3(.2f, 2.15f, -.85f), new Vector3(-.4f, 1.9f, .7f) })
            {
                var cord = Box("Yozakura cord", tree + spot + new Vector3(0, .32f, 0), new Vector3(.01f, .3f, .01f), black);
                Destroy(cord.GetComponent<Collider>());
                yozakuraParts.Add(cord);
                // Everything the lantern adds (body, caps, halo) is hidden until the third wish.
                int before = transform.childCount;
                PaperLantern("Yozakura chochin", tree + spot, new Color(.95f, .55f, .62f));
                for (int c = before; c < transform.childCount; c++) yozakuraParts.Add(transform.GetChild(c).gameObject);
                yozakura.Add(lanterns[lanterns.Count - 1]);
            }
            foreach (var part in yozakuraParts) part.SetActive(false);
        }

        void HideStation(Station target, List<GameObject> props)
        {
            foreach (var prop in props) target.parts.Add(prop.transform);
            target.hidden = true;
            foreach (var part in target.parts) part.gameObject.SetActive(false);
        }

        void RevealStation(Station target, bool animated)
        {
            if (!target.hidden) return;
            target.hidden = false;
            foreach (var part in target.parts)
            {
                part.gameObject.SetActive(true);
                if (!animated) continue;
                var piece = part;
                Vector3 size = piece.localScale;
                Tween(1.2f, k => piece.localScale = size * Mathf.SmoothStep(.01f, 1, k));
            }
            DrawSheet(target);
        }

        // ---------- Wishes and rewards ----------

        // A wish approved: its tablet hangs on the rack, then the reward for that many wishes.
        void HangEma(Compound compound, bool animated)
        {
            if (hungEma.ContainsKey(compound.id)) return;
            int slot = compounds.IndexOf(compound);
            Vector3 spot = EmaRack + new Vector3(.03f, 2.06f, -.95f + slot * .38f);
            // The holder sits at the top of the cord, so the tablet swings from the beam.
            Vector3 top = spot + Vector3.up * .24f;
            var holder = new GameObject("Ema colgada - " + compound.reading).transform;
            holder.SetParent(transform);
            holder.position = top;
            var cord = Box("Ema cord", spot + new Vector3(0, .16f, 0), new Vector3(.008f, .16f, .008f), pin);
            Destroy(cord.GetComponent<Collider>());
            cord.transform.SetParent(holder, true);
            var board = Box("Ema tablet", spot, new Vector3(.02f, .2f, .26f), fence);
            Destroy(board.GetComponent<Collider>());
            board.transform.SetParent(holder, true);
            var texture = new Texture2D(SheetResolution, SheetResolution, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(SheetPixels(compound.kanji, false));
            texture.Apply(false);
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Place(face, "Ema wish", spot + Vector3.right * .011f, new Vector3(.22f, .17f, 1), SpriteMaterial(texture, Color.white));
            face.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            Destroy(face.GetComponent<Collider>());
            face.transform.SetParent(holder, true);
            hungEma[compound.id] = holder;
            // It drops onto the beam with a little bounce.
            Tween(.7f, k => holder.position = top + Vector3.up * (.2f * (1 - Mathf.SmoothStep(0, 1, k)) + .025f * Mathf.Sin(k * Mathf.PI * 3) * (1 - k)), animated);
            ApplyEmaRewards(animated);
        }

        static string EmaRewardText(int count)
        {
            switch (count)
            {
                case 1: return "Recibes el pincel del maestro: laca negra y oro, y la tinta dura el doble.";
                case 2: return "Empieza a llover sobre el dojo (L: lluvia). En el templo aparece una piedra con un kanji secreto: 雨 (Ame).";
                case 3: return "El cerezo del templo se ilumina con faroles (yozakura). Junto a el aparece el kanji secreto 花 (Hana).";
            }
            return "Tu deseo queda colgado en el templo.";
        }

        void ApplyEmaRewards(bool animated)
        {
            int count = EmaCount;
            if (count >= 1 && !masterBrush)
            {
                masterBrush = true;
                if (brushShaft != null)
                {
                    brushShaft.color = new Color(.07f, .05f, .05f);
                    brushShaft.SetFloat("_Smoothness", .75f);
                    brushBand.color = new Color(.86f, .66f, .22f);
                    brushBand.SetFloat("_Metallic", .8f);
                    brushBand.SetFloat("_Smoothness", .7f);
                }
            }
            if (count >= 2 && !rainUnlocked)
            {
                rainUnlocked = true;
                if (rain == null) BuildRain();
                // The first time it always rains; later it keeps the player's choice.
                SetRain(animated || PlayerPrefs.GetInt(RainKey, 1) == 1);
                RevealStation(rainStation, animated);
            }
            if (count >= 3 && !yozakuraLit)
            {
                yozakuraLit = true;
                foreach (var part in yozakuraParts) part.SetActive(true);
                foreach (var lantern in yozakura) lantern.forced = true;
                RevealStation(hanaStation, animated);
            }
        }

        // ---------- Rain ----------

        void BuildRain()
        {
            var drop = new Color32[4 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 4; x++)
                    drop[y * 4 + x] = new Color32(255, 255, 255, (byte)(x == 0 || x == 3 ? 0 : 255 * Mathf.Sin(y / 31f * Mathf.PI)));
            var holder = new GameObject("Lluvia");
            holder.transform.SetParent(transform);
            rain = holder.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.018f, .03f);
            main.startColor = new Color(.78f, .84f, .95f, .45f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;
            var emission = rain.emission;
            emission.rateOverTime = 700;
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14, .2f, 14);
            var velocity = rain.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(.4f, .6f);
            velocity.y = new ParticleSystem.MinMaxCurve(-9.5f, -8f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.1f, .1f);
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SpriteMaterial(MakeTexture("Gota", 4, 32, drop, false), Color.white);
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = .035f;
            renderer.lengthScale = 1;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            rainSource = gameObject.AddComponent<AudioSource>();
            rainSource.clip = MakeClip("Lluvia", RainNoise(new System.Random(23), 6));
            rainSource.loop = true;
            rainSource.volume = 0;
            rainSource.spatialBlend = 0;
        }

        void SetRain(bool on)
        {
            if (!rainUnlocked) return;
            raining = on;
            PlayerPrefs.SetInt(RainKey, on ? 1 : 0);
            PlayerPrefs.Save();
            if (on)
            {
                rain.Play();
                if (!rainSource.isPlaying) rainSource.Play();
            }
            else rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        // Soft hiss of rain with scattered drops.
        static float[] RainNoise(System.Random random, float seconds)
        {
            int length = (int)(SampleRate * seconds);
            var data = new float[length + SampleRate / 2];
            float low = 0, high = 0, drop = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float white = White(random);
                low += (white - low) * .25f;
                high = white - low;
                if (random.NextDouble() < .0016) drop = (float)(.4 + random.NextDouble() * .6);
                drop *= .985f;
                data[i] = low * .55f + high * .12f + drop * White(random) * .5f;
            }
            return Loop(data, length);
        }

        void UpdateEma(Vector3 eye, float time)
        {
            foreach (var pair in hungEma)
            {
                // A light swing in the wind, each tablet with its own rhythm.
                float phase = pair.Key.Length * 1.7f;
                pair.Value.rotation = Quaternion.Euler(Mathf.Sin(time * 1.3f + phase) * 3.5f, 0, 0);
            }
            if (rain == null) return;
            rain.transform.position = eye + new Vector3(0, 6, 0);
            rainLevel = Mathf.MoveTowards(rainLevel, raining ? 1 : 0, Time.deltaTime * .4f);
            rainSource.volume = rainLevel * .32f * (practicing ? .5f : 1);
            if (rainLevel <= 0 && rainSource.isPlaying) rainSource.Stop();
        }

        // ---------- Writing on the ema ----------

        // A locked compound cannot be written yet: the panel says what is missing.
        bool CanWrite(Station target)
        {
            if (target != emaStation) return true;
            var compound = CompoundOf(target.Current);
            if (compound != null && Unlocked(compound)) { DrawSheet(target); return true; }
            // Jump to the first compound already unlocked, if there is one.
            for (int i = 0; i < target.kanji.Length; i++)
            {
                var other = CompoundOf(target.kanji[i]);
                if (other != null && Unlocked(other))
                {
                    target.index = i;
                    DrawSheet(target);
                    return true;
                }
            }
            ShowBellMessage("Aun no tienes kanji compuestos. Completa sus partes (por ejemplo sol + luna = 明) y vuelve al ema.");
            return false;
        }

        // N on the ema moves to the next compound that is already unlocked.
        int NextWritableIndex(Station target)
        {
            for (int step = 1; step <= target.kanji.Length; step++)
            {
                int i = (target.index + step) % target.kanji.Length;
                if (target != emaStation) return i;
                var compound = CompoundOf(target.kanji[i]);
                if (compound != null && Unlocked(compound)) return i;
            }
            return target.index;
        }

        // The ema sheet: the compound to write, or its silhouette while it is still locked.
        bool DrawEmaSheet(Station target)
        {
            if (target != emaStation) return false;
            var compound = CompoundOf(target.Current);
            if (compound == null || Unlocked(compound)) return false;
            target.sheetTexture.SetPixels32(SheetPixels(target.Current, true));
            target.sheetTexture.Apply(false);
            target.sheetLabel.text = "Ema bloqueada\nCompleta: " + compound.recipe;
            return true;
        }
    }
}
