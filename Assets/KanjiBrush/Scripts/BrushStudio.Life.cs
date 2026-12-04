using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KanjiBrush
{
    // Kanji that come alive: once a kanji is approved, the object it was stuck on reacts
    // (the door opens, the tree blooms, the fountain runs, night falls with 月...).
    // Also the koi, the birds, night with stars and fireflies, the rank and saving the
    // player's brushwork between sessions.
    public sealed partial class BrushStudio
    {
        sealed class Koi
        {
            public Transform root, tail;
            public Vector3 center;
            public float phase, speed, size;
            public bool river;
        }

        sealed class Bird
        {
            public Transform root, left, right;
            public float phase, radius, height, speed;
        }

        // Small animations: each returns false when it is done.
        readonly List<System.Func<float, bool>> tweens = new List<System.Func<float, bool>>();
        readonly List<string> pendingReactions = new List<string>();
        readonly List<Koi> pondKoi = new List<Koi>();
        readonly List<Koi> riverKoi = new List<Koi>();
        readonly List<Bird> birds = new List<Bird>();
        readonly Transform[] candleFlames = new Transform[3];
        readonly Transform[] candleHalos = new Transform[3];
        readonly bool[] candlesLit = new bool[3];
        Light candleLight;
        Transform doorPivot;
        Station doorStation;
        Lantern templeFire;
        Transform sunDisc;
        Material sunHalo, moonHalo, starMaterial, koiOrange, koiWhite, koiRed;
        Vector3[] skyDirections;
        Color[] skyDay;
        Mesh skyMesh;
        WhiteBalance whiteBalance;
        Transform stars;
        readonly List<ParticleSystem> fireflies = new List<ParticleSystem>();
        AudioSource cricketSource;
        float night, nightTarget;
        bool treeBloomed, fountainOn, cairnBuilt, progressReset;

        const string NightKey = "KanjiBrush.night";
        static readonly Color NightFog = new Color(.10f, .11f, .21f);

        // ---------- Reactions ----------

        // What the player will see when leaving the sheet, shown in the panel.
        string ReactionText(string id)
        {
            if (id.StartsWith("ema_")) return "tu deseo queda colgado en el ema. " + EmaRewardText(EmaCount);
            switch (id)
            {
                case "uno": case "dos": case "tres": return "se enciende una vela en la mesa";
                case "puerta": return "la puerta se abre: detras hay un estanque con peces koi";
                case "arbol": return "el arbol sagrado florece";
                case "rio": return "llegan peces koi al rio";
                case "montana": return "las aves vuelan sobre la montana";
                case "piedra": return "aparece una torre de piedras junto a la roca";
                case "fuego": return "la linterna de piedra arde para siempre";
                case "agua": return "la fuente empieza a correr";
                case "sol": return "el sol vuelve a brillar (atardecer)";
                case "luna": return "cae la noche y salen las luciernagas (T: dia / noche)";
            }
            return "";
        }

        // Called when a kanji is approved for the first time. On desktop the reaction waits until
        // the player leaves the sheet, so it is seen in 3D and not behind the writing view.
        void QueueReaction(string id)
        {
            if (ReactionText(id) == "") return; // the secret kanji have no reaction
            if (virtualReality || !practicing) React(id, true);
            else if (!pendingReactions.Contains(id)) pendingReactions.Add(id);
        }

        void PlayPendingReactions()
        {
            foreach (var id in pendingReactions) React(id, true);
            pendingReactions.Clear();
        }

        // Reactions of the kanji already completed in earlier sessions, without animation.
        void ApplyCompletedReactions()
        {
            foreach (var kanji in KanjiLibrary.All)
                if (BestScore(kanji) >= StrokeReview.PassScore) React(kanji.Id, false);
            foreach (var compound in compounds)
                if (BestScore(compound.kanji) >= StrokeReview.PassScore) HangEma(compound, false);
            if (PlayerPrefs.GetInt(NightKey, 0) == 1 && BestScore(KanjiLibrary.Tsuki) >= StrokeReview.PassScore)
            {
                night = nightTarget = 1;
                ApplyNight(1);
            }
        }

        void React(string id, bool animated)
        {
            switch (id)
            {
                case "uno": LightCandle(0, animated); break;
                case "dos": LightCandle(1, animated); break;
                case "tres": LightCandle(2, animated); break;
                case "puerta": OpenDoor(animated); break;
                case "arbol": BloomTree(animated); break;
                case "rio":
                    foreach (var koi in riverKoi) koi.root.gameObject.SetActive(true);
                    break;
                case "montana": ReleaseBirds(); break;
                case "piedra": BuildCairn(animated); break;
                case "fuego": IgniteLantern(); break;
                case "agua": StartFountain(); break;
                case "sol":
                    if (animated) { SetNight(false); PulseSun(); }
                    break;
                case "luna":
                    if (animated) SetNight(true);
                    break;
                default:
                    foreach (var compound in compounds)
                        if (compound.id == id) HangEma(compound, animated);
                    break;
            }
        }

        void Tween(float duration, System.Action<float> step, bool animated = true, float delay = 0)
        {
            if (!animated) { step(1); return; }
            float time = -delay;
            tweens.Add(dt =>
            {
                time += dt;
                if (time < 0) return true;
                float k = Mathf.Clamp01(time / duration);
                step(k);
                return k < 1;
            });
        }

        static float EaseInOut(float k) => k * k * (3 - 2 * k);

        void LightCandle(int index, bool animated)
        {
            if (candlesLit[index]) return;
            candlesLit[index] = true;
            var flame = candleFlames[index];
            var size = flame.localScale;
            flame.gameObject.SetActive(true);
            var haloMaterial = candleHalos[index].GetComponent<Renderer>().sharedMaterial;
            Tween(.8f, k =>
            {
                flame.localScale = size * Mathf.Max(.01f, k);
                var c = haloMaterial.color;
                c.a = .6f * k;
                haloMaterial.color = c;
            }, animated);
            if (candleLight == null)
            {
                var lightObject = new GameObject("Luz de velas", typeof(Light));
                lightObject.transform.SetParent(transform);
                lightObject.transform.position = new Vector3(-.62f, 1.0f, 1.05f);
                candleLight = lightObject.GetComponent<Light>();
                candleLight.type = LightType.Point;
                candleLight.color = new Color(1, .72f, .42f);
                candleLight.range = 1.6f;
                candleLight.shadows = LightShadows.None;
            }
        }

        void OpenDoor(bool animated)
        {
            if (doorPivot == null) return;
            if (animated) PlayBell();
            Tween(2.2f, k =>
            {
                doorPivot.rotation = Quaternion.Euler(0, 88 * EaseInOut(k), 0);
                SyncStation(doorStation);
            }, animated);
        }

        void BloomTree(bool animated)
        {
            if (treeBloomed) return;
            treeBloomed = true;
            var crown = new Vector3(4.8f, 3.15f, -1.2f);
            var white = MakeMaterial(new Color(1f, .93f, .95f));
            var pink = MakeMaterial(new Color(.99f, .74f, .84f));
            var random = new System.Random(21);
            for (int i = 0; i < 22; i++)
            {
                var direction = new Vector3((float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * 1.2f - .25f, (float)random.NextDouble() * 2 - 1).normalized;
                var flower = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                float size = .28f + .2f * (float)random.NextDouble();
                Place(flower, "Tree blossom", crown + new Vector3(direction.x * 1.25f, direction.y * .75f, direction.z * 1.25f), Vector3.zero, i % 3 == 0 ? white : pink);
                Destroy(flower.GetComponent<Collider>());
                flower.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var t = flower.transform;
                Tween(.6f, k => t.localScale = Vector3.one * size * BounceOut(k), animated, i * .08f);
            }
            SakuraPetals(crown + new Vector3(0, .5f, 0), new Vector3(3.2f, .5f, 3.2f), 8);
        }

        void BuildCairn(bool animated)
        {
            if (cairnBuilt) return;
            cairnBuilt = true;
            var basePosition = new Vector3(8.75f, 0, -2.45f);
            var sizes = new[] { new Vector3(.5f, .17f, .42f), new Vector3(.4f, .15f, .34f), new Vector3(.3f, .13f, .26f), new Vector3(.2f, .11f, .18f) };
            float height = 0;
            for (int i = 0; i < sizes.Length; i++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                float rest = height + sizes[i].y * .5f;
                height += sizes[i].y * .82f;
                Place(piece, "Cairn stone", basePosition + Vector3.up * (rest + 1.2f), sizes[i], stone);
                piece.transform.rotation = Quaternion.Euler(0, i * 37, 0);
                Destroy(piece.GetComponent<Collider>());
                var t = piece.transform;
                Tween(.7f, k => t.position = basePosition + Vector3.up * (rest + 1.2f * (1 - BounceOut(k))), animated, i * .45f);
            }
        }

        void IgniteLantern()
        {
            if (templeFire == null || templeFire.forced) return;
            templeFire.forced = true;
            var holder = new GameObject("Fuego de la linterna");
            holder.transform.SetParent(transform);
            holder.transform.position = new Vector3(-4.9f, 1.36f, -2.6f);
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.15f, .35f);
            main.startSize = new ParticleSystem.MinMaxCurve(.08f, .16f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .75f, .3f, .9f), new Color(1f, .45f, .15f, .8f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;
            var emission = system.emission;
            emission.rateOverTime = 40;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(.62f, .62f, .05f);
            shape.rotation = new Vector3(-90, 0, 0);
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, .85f, .4f), 0), new GradientColorKey(new Color(.9f, .25f, .08f), 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            ParticleLook(holder, SpriteMaterial(glowTexture, Color.white));
            system.Play();
        }

        void StartFountain()
        {
            if (fountainOn) return;
            fountainOn = true;
            var holder = new GameObject("Chorro de la fuente");
            holder.transform.SetParent(transform);
            holder.transform.position = new Vector3(-6.8f, 1.33f, 4.8f);
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.startLifetime = .32f;
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.03f, .05f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.75f, .88f, 1f, .85f), new Color(.9f, .97f, 1f, .7f));
            main.gravityModifier = 1;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 50;
            var emission = system.emission;
            emission.rateOverTime = 120;
            var shape = system.shape;
            shape.enabled = false;
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.04f, .04f);
            velocity.y = new ParticleSystem.MinMaxCurve(0, 0);
            velocity.z = new ParticleSystem.MinMaxCurve(-.95f, -.85f);
            ParticleLook(holder, SpriteMaterial(glowTexture, Color.white));
            system.Play();
        }

        void PulseSun()
        {
            if (sunHalo == null) return;
            Tween(3, k =>
            {
                var c = sunHalo.color;
                c.a = (.55f + .4f * Mathf.Sin(k * Mathf.PI)) * (1 - night);
                sunHalo.color = c;
            });
        }

        // ---------- Koi and birds ----------

        void AddKoi(List<Koi> list, int seed, int count)
        {
            if (koiOrange == null)
            {
                koiOrange = MakeMaterial(new Color(1f, .45f, .12f));
                koiWhite = MakeMaterial(new Color(.97f, .95f, .90f));
                koiRed = MakeMaterial(new Color(.85f, .14f, .08f));
            }
            bool river = list == riverKoi;
            var random = new System.Random(seed * 13 + 5);
            var root = new GameObject("Koi").transform;
            root.SetParent(transform);
            float size = .8f + .4f * (float)random.NextDouble();
            var body = seed % 3 == 1 ? koiWhite : koiOrange;
            var spots = seed % 3 == 1 ? koiRed : seed % 3 == 2 ? koiWhite : koiOrange;
            Part(root, PrimitiveType.Sphere, new Vector3(0, 0, 0), new Vector3(.075f, .035f, .21f) * size, body);
            Part(root, PrimitiveType.Sphere, new Vector3(0, .008f, .03f) * size, new Vector3(.05f, .022f, .07f) * size, spots);
            var tail = new GameObject("Koi tail").transform;
            tail.SetParent(root, false);
            tail.localPosition = new Vector3(0, 0, -.1f * size);
            Part(tail, PrimitiveType.Sphere, new Vector3(0, 0, -.04f) * size, new Vector3(.07f, .01f, .08f) * size, spots == koiOrange ? koiWhite : spots);
            var koi = new Koi
            {
                root = root,
                tail = tail,
                river = river,
                size = size,
                phase = (float)random.NextDouble() * 10,
                speed = .25f + .2f * (float)random.NextDouble(),
                center = river ? new Vector3(10, .009f, .5f) : new Vector3(.2f, .012f, -3.1f),
            };
            list.Add(koi);
            if (river) root.gameObject.SetActive(false);
        }

        void Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
        {
            var item = GameObject.CreatePrimitive(type);
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = material;
            item.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Destroy(item.GetComponent<Collider>());
        }

        static Vector3 KoiPosition(Koi koi, float t)
        {
            if (koi.river)
            {
                float z = Mathf.Sin(koi.phase + t * koi.speed * .22f) * 4.3f;
                float x = Mathf.Sin(t * .7f + koi.phase) * .22f;
                return koi.center + new Vector3(x, 0, z);
            }
            float a = koi.phase + t * koi.speed;
            float wobble = 1 + .15f * Mathf.Sin(t * .5f + koi.phase * 2);
            return koi.center + new Vector3(Mathf.Cos(a) * .82f * wobble, 0, Mathf.Sin(a) * .46f * wobble);
        }

        void UpdateKoi(List<Koi> list, float time)
        {
            foreach (var koi in list)
            {
                if (!koi.root.gameObject.activeSelf) continue;
                Vector3 here = KoiAt(koi, list, time), ahead = KoiAt(koi, list, time + .1f);
                Vector3 heading = ahead - here;
                koi.root.position = here;
                if (heading.sqrMagnitude > 1e-6f)
                    koi.root.rotation = Quaternion.LookRotation(heading.normalized) * Quaternion.Euler(0, Mathf.Sin(time * 5 + koi.phase) * 8, 0);
                koi.tail.localRotation = Quaternion.Euler(0, Mathf.Sin(time * 9 + koi.phase) * 28, 0);
            }
        }

        void ReleaseBirds()
        {
            if (birds.Count > 0) return;
            var dark = MakeMaterial(new Color(.08f, .07f, .09f));
            for (int i = 0; i < 7; i++)
            {
                var root = new GameObject("Ave").transform;
                root.SetParent(transform);
                Part(root, PrimitiveType.Sphere, Vector3.zero, new Vector3(.09f, .07f, .26f), dark);
                var left = new GameObject("Ala").transform;
                left.SetParent(root, false);
                Part(left, PrimitiveType.Cube, new Vector3(-.24f, 0, 0), new Vector3(.48f, .015f, .14f), dark);
                var right = new GameObject("Ala").transform;
                right.SetParent(root, false);
                Part(right, PrimitiveType.Cube, new Vector3(.24f, 0, 0), new Vector3(.48f, .015f, .14f), dark);
                birds.Add(new Bird { root = root, left = left, right = right, phase = i * .9f, radius = 3 + (i % 3) * .9f, height = 6.4f + (i % 4) * .5f, speed = .32f + (i % 2) * .08f });
            }
        }

        void UpdateBirds(float time)
        {
            var center = new Vector3(7, 0, 14.5f);
            foreach (var bird in birds)
            {
                float a = bird.phase + time * bird.speed;
                var position = center + new Vector3(Mathf.Cos(a) * bird.radius, bird.height + Mathf.Sin(time * .8f + bird.phase) * .4f, Mathf.Sin(a) * bird.radius);
                var tangent = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                bird.root.SetPositionAndRotation(position, Quaternion.LookRotation(tangent) * Quaternion.Euler(0, 0, -18));
                float flap = Mathf.Sin(time * 7 + bird.phase * 3) * 32;
                bird.left.localRotation = Quaternion.Euler(0, 0, -flap);
                bird.right.localRotation = Quaternion.Euler(0, 0, flap);
            }
        }

        // ---------- Night (月) ----------

        void SetNight(bool on)
        {
            nightTarget = on ? 1 : 0;
            PlayerPrefs.SetInt(NightKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        static Color NightSkyAt(Vector3 direction)
        {
            float elevation = Mathf.Clamp01(direction.y);
            var c = Color.Lerp(new Color(.20f, .18f, .34f), new Color(.03f, .04f, .12f), Mathf.Pow(elevation, .6f));
            if (direction.y < 0) c = Color.Lerp(new Color(.20f, .18f, .34f), new Color(.08f, .08f, .14f), Mathf.Clamp01(-direction.y * 4));
            // A pale glow around the moon (west, towards -X).
            float toMoon = Mathf.Pow(Mathf.Max(0, Vector3.Dot(direction, new Vector3(-26, 9, .3f).normalized)), 10);
            c = Color.Lerp(c, new Color(.42f, .44f, .62f), toMoon * .6f);
            c.a = 1;
            return c;
        }

        void ApplyNight(float n)
        {
            if (skyMesh != null && skyDirections != null)
            {
                if (skyDay == null)
                {
                    skyDay = new Color[skyDirections.Length];
                    for (int i = 0; i < skyDay.Length; i++) skyDay[i] = SkyAt(skyDirections[i]);
                }
                var colors = new Color[skyDirections.Length];
                for (int i = 0; i < colors.Length; i++) colors[i] = Color.Lerp(skyDay[i], NightSkyAt(skyDirections[i]), n);
                skyMesh.colors = colors;
            }
            if (sunLight != null)
            {
                sunLight.color = Color.Lerp(SunLightColor, new Color(.55f, .64f, .95f), n);
                sunLight.intensity = Mathf.Lerp(1.45f, .38f, n);
                sunLight.shadowStrength = Mathf.Lerp(.75f, .45f, n);
                sunLight.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(-SunPosition.normalized),
                    Quaternion.LookRotation(-new Vector3(-26, 14, 6).normalized), n);
            }
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(.52f, .44f, .62f), new Color(.17f, .19f, .34f), n);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.64f, .52f, .48f), new Color(.15f, .15f, .26f), n);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(.26f, .20f, .18f), new Color(.06f, .05f, .08f), n);
            RenderSettings.fogColor = Color.Lerp(FogColor, NightFog, n);
            // The sun sinks below the horizon.
            if (sunDisc != null) sunDisc.position = SunPosition - new Vector3(0, 14 * n, 0);
            if (sunHalo != null) { var c = sunHalo.color; c.a = .55f * (1 - n); sunHalo.color = c; }
            if (moonHalo != null) { var c = moonHalo.color; c.a = .35f + .4f * n; moonHalo.color = c; }
            if (whiteBalance != null) whiteBalance.temperature.Override(Mathf.Lerp(6, -14, n));
            if (stars == null && n > 0) BuildNightLife();
            if (starMaterial != null) starMaterial.color = new Color(1, 1, 1, n);
            foreach (var system in fireflies)
            {
                var emission = system.emission;
                emission.rateOverTime = 9 * n;
            }
            if (cricketSource != null) cricketSource.volume = .32f * n;
        }

        void BuildNightLife()
        {
            // Stars: fixed particles on a far half sphere that follows the camera.
            var holder = new GameObject("Estrellas");
            holder.transform.SetParent(transform);
            stars = holder.transform;
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false;
            main.startSpeed = 0;
            main.maxParticles = 320;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.enabled = false;
            starMaterial = SpriteMaterial(glowTexture, new Color(1, 1, 1, 0));
            ParticleLook(holder, starMaterial);
            system.Play();
            var random = new System.Random(8);
            for (int i = 0; i < 300; i++)
            {
                var direction = new Vector3((float)random.NextDouble() * 2 - 1, (float)random.NextDouble() * .95f + .05f, (float)random.NextDouble() * 2 - 1).normalized;
                var star = new ParticleSystem.EmitParams
                {
                    position = direction * 300,
                    startSize = 1.1f + 2.4f * (float)(random.NextDouble() * random.NextDouble()),
                    startLifetime = 1e6f,
                    startColor = Color.Lerp(new Color(1, .95f, .85f), new Color(.8f, .88f, 1f), (float)random.NextDouble()),
                    velocity = Vector3.zero,
                };
                system.Emit(star, 1);
            }

            // Fireflies over the garden, the temple yard and the koi pond.
            var fly = SpriteMaterial(glowTexture, Color.white);
            Fireflies(new Vector3(7, .9f, .5f), new Vector3(8, 1.2f, 9), fly);
            Fireflies(new Vector3(-7, .9f, .5f), new Vector3(8, 1.2f, 9), fly);
            Fireflies(new Vector3(0, .7f, -3), new Vector3(4.4f, .8f, 2.4f), fly);

            var random2 = new System.Random(19);
            cricketSource = gameObject.AddComponent<AudioSource>();
            cricketSource.clip = MakeClip("Grillos", Crickets(random2, 6));
            cricketSource.loop = true;
            cricketSource.volume = 0;
            cricketSource.spatialBlend = 0;
            cricketSource.Play();
        }

        void Fireflies(Vector3 center, Vector3 size, Material material)
        {
            var holder = new GameObject("Luciernagas");
            holder.transform.SetParent(transform);
            holder.transform.position = center;
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4, 7);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.05f, .09f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.85f, 1f, .45f), new Color(1f, .95f, .5f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 50;
            var emission = system.emission;
            emission.rateOverTime = 0;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = size;
            var noise = system.noise;
            noise.enabled = true;
            noise.strength = .35f;
            noise.frequency = .4f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f), new GradientAlphaKey(.2f, .35f), new GradientAlphaKey(1, .55f), new GradientAlphaKey(.3f, .75f), new GradientAlphaKey(1, .88f), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            ParticleLook(holder, material);
            system.Play();
            fireflies.Add(system);
        }

        static void ParticleLook(GameObject holder, Material material)
        {
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Crickets: short trains of high pulses from three insects at different rhythms.
        static float[] Crickets(System.Random random, float seconds)
        {
            int length = (int)(SampleRate * seconds);
            var data = new float[length + SampleRate / 2];
            for (int c = 0; c < 3; c++)
            {
                float frequency = 4200 + 500 * c;
                float period = .55f + .25f * c + .1f * (float)random.NextDouble();
                float gain = c == 0 ? 1 : .55f;
                for (float start = (float)random.NextDouble() * period; start < seconds + .5f; start += period * (.85f + .3f * (float)random.NextDouble()))
                    for (int pulse = 0; pulse < 4; pulse++)
                    {
                        int from = (int)((start + pulse * .034f) * SampleRate);
                        int count = (int)(.018f * SampleRate);
                        for (int i = 0; i < count && from + i < data.Length; i++)
                        {
                            float envelope = Mathf.Sin(i / (float)count * Mathf.PI);
                            data[from + i] += Mathf.Sin((from + i) / (float)SampleRate * frequency * Mathf.PI * 2) * envelope * gain;
                        }
                    }
            }
            return Loop(data, length);
        }

        // ---------- Per frame ----------

        void UpdateLife(Vector3 eye)
        {
            float dt = Time.deltaTime;
            for (int i = tweens.Count - 1; i >= 0; i--)
                if (!tweens[i](dt)) tweens.RemoveAt(i);
            if (!Mathf.Approximately(night, nightTarget))
            {
                night = Mathf.MoveTowards(night, nightTarget, dt / 4);
                ApplyNight(night);
            }
            if (stars != null) stars.position = eye;
            float time = Time.time;
            UpdateSensei();
            UpdateEma(eye, time);
            UpdateFeeding(eye);
            UpdateKoi(pondKoi, time);
            UpdateKoi(riverKoi, time);
            if (birds.Count > 0) UpdateBirds(time);
            int lit = 0;
            for (int i = 0; i < 3; i++)
            {
                if (!candlesLit[i]) continue;
                lit++;
                float flicker = 1 + .12f * Mathf.Sin(time * 17 + i * 2) + .08f * Mathf.Sin(time * 29 + i);
                candleFlames[i].localScale = new Vector3(.018f, .035f * flicker, .018f) * Mathf.Min(1, candleFlames[i].localScale.x / .018f + .001f);
            }
            if (candleLight != null) candleLight.intensity = .35f * lit * (1 + .08f * Mathf.Sin(time * 15));
        }

        // ---------- Doors and moving sheets ----------

        void AttachStation(Station target, Transform pivot)
        {
            foreach (var part in target.parts) part.SetParent(pivot, true);
            target.pivot = pivot;
            target.localPaper = pivot.InverseTransformPoint(target.paper);
            target.localRotation = Quaternion.Inverse(pivot.rotation) * target.rotation;
        }

        void SyncStation(Station target)
        {
            if (target == null || target.pivot == null) return;
            target.paper = target.pivot.TransformPoint(target.localPaper);
            target.rotation = target.pivot.rotation * target.localRotation;
            target.brushRest = target.Normal * .1f;
            if (target == station) PlacePaper();
        }

        // ---------- Saving the brushwork ----------

        static string ArtPath(string id) => Path.Combine(Application.persistentDataPath, "kanji-" + id + ".png");

        void SaveArt(string id, Color32[] art)
        {
            try
            {
                var texture = new Texture2D(SheetResolution, SheetResolution, TextureFormat.RGBA32, false);
                texture.SetPixels32(art);
                File.WriteAllBytes(ArtPath(id), texture.EncodeToPNG());
                Destroy(texture);
            }
            catch (System.Exception error) { Debug.LogWarning("Kanji Brush: no se pudo guardar el kanji: " + error.Message); }
        }

        void LoadArt()
        {
            foreach (var kanji in WritableKanji())
            {
                string path = ArtPath(kanji.Id);
                if (BestScore(kanji) < StrokeReview.PassScore || !File.Exists(path)) continue;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (texture.LoadImage(File.ReadAllBytes(path)) && texture.width == SheetResolution && texture.height == SheetResolution)
                    artByKanji[kanji.Id] = texture.GetPixels32();
                Destroy(texture);
            }
            foreach (var target in stations) DrawSheet(target);
        }

        void ResetProgress()
        {
            foreach (var kanji in WritableKanji())
            {
                PlayerPrefs.DeleteKey("KanjiBrush.best." + kanji.Id);
                if (File.Exists(ArtPath(kanji.Id))) File.Delete(ArtPath(kanji.Id));
            }
            PlayerPrefs.DeleteKey(NightKey);
            PlayerPrefs.DeleteKey(RainKey);
            PlayerPrefs.DeleteKey(KoiKey);
            PlayerPrefs.DeleteKey("KanjiBrush.exams");
            PlayerPrefs.DeleteKey("KanjiBrush.diploma");
            PlayerPrefs.Save();
            // The scene is not in the build list, so it is not reloaded: the album asks to restart.
            progressReset = true;
            albumDirty = true;
        }
    }
}
