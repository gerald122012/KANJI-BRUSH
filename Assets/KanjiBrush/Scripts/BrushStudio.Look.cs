using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KanjiBrush
{
    // Look and feel: sunset light, fog, gradient sky, light post-processing, textures generated
    // by code (washi, wood, stone...), lanterns that light up nearby, bamboo and sakura petals.
    // Everything is small and cheap on purpose: it has to run on an Intel UHD 620.
    public sealed partial class BrushStudio
    {
        static readonly Vector3 SunPosition = new Vector3(-9, 7.5f, 22);
        static readonly Color SunLightColor = new Color(1f, .74f, .52f);
        static readonly Color FogColor = new Color(.90f, .64f, .54f);
        static readonly Color32 PaperTone = new Color32(246, 240, 222, 255);
        const int WashiTile = 256;

        sealed class Lantern
        {
            public Material material;
            public Color off, on;
            public Transform halo;
            public Material haloMaterial;
            public Light light;
            public float intensity;
            public float glow;
            public Vector3 position;
            public float seed;
            // Lit for good (the 火 lantern once its kanji is written).
            public bool forced;
        }

        float[] washiTile;          // lightness offset per pixel of a 256 px washi tile
        Color32[] paperBase;        // washi background of the paintable paper, with torn edges
        Color32[] sheetBase;        // the same for the 256 px sheets on the objects
        Texture2D woodTexture, stoneTexture, noiseTexture, rippleTexture, plasterTexture, glowTexture, petalTexture;
        Material waterMaterial, petalMaterial;
        Vector2 waterOffset;
        Transform skyDome;
        Light sunLight;
        Volume volume;
        VolumeProfile volumeProfile;
        Vignette vignette;
        readonly List<Lantern> lanterns = new List<Lantern>();
        readonly List<Transform> halos = new List<Transform>();
        readonly List<Texture2D> generatedTextures = new List<Texture2D>();

        // ---------- Generated textures ----------

        Texture2D MakeTexture(string label, int width, int height, Color32[] data, bool repeat = true)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = label,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 2,
            };
            texture.SetPixels32(data);
            texture.Apply(true);
            generatedTextures.Add(texture);
            return texture;
        }

        // Perlin noise that repeats every unit, so tiled textures have no seams.
        static float TileNoise(float u, float v, float frequency, float offset)
        {
            float a = Mathf.PerlinNoise(u * frequency + offset, v * frequency + offset);
            float b = Mathf.PerlinNoise((u - 1) * frequency + offset, v * frequency + offset);
            float c = Mathf.PerlinNoise(u * frequency + offset, (v - 1) * frequency + offset);
            float d = Mathf.PerlinNoise((u - 1) * frequency + offset, (v - 1) * frequency + offset);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        static float TileFbm(float u, float v, float frequency, int octaves)
        {
            float sum = 0, amplitude = .5f, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * TileNoise(u, v, frequency, 17.3f * i);
                total += amplitude;
                amplitude *= .5f;
                frequency *= 2;
            }
            return sum / total;
        }

        static Color32 Gray(float value, float alpha = 1)
        {
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255), 0, 255);
            return new Color32(g, g, g, (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255), 0, 255));
        }

        void BuildTextures()
        {
            BuildWashi();
            const int w = 128;
            var data = new Color32[w * 256];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w, v = y / 256f;
                    // Grain runs along V: wavy rings plus fine fibers.
                    float warp = TileFbm(u, v, 3, 3) * 5;
                    float ring = Mathf.Repeat(u * 9 + warp, 1);
                    float line = Mathf.Pow(Mathf.Abs(ring - .5f) * 2, 6);
                    float fiber = TileNoise(u * 1, v, 40, 3.1f);
                    data[y * w + x] = Gray(.78f + .14f * (1 - line) + .08f * fiber);
                }
            woodTexture = MakeTexture("Madera", w, 256, data);

            data = new Color32[128 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float u = x / 128f, v = y / 128f;
                    float blotch = TileFbm(u, v, 4, 4);
                    float speck = TileNoise(u, v, 48, 9.2f);
                    float value = .70f + .25f * blotch + (speck > .72f ? -.12f : speck < .25f ? .06f : 0);
                    data[y * 128 + x] = Gray(value);
                }
            stoneTexture = MakeTexture("Piedra", 128, 128, data);

            data = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float u = x / 64f, v = y / 64f;
                    data[y * 64 + x] = Gray(.80f + .2f * TileFbm(u, v, 6, 3) - (TileNoise(u, v, 24, 5) > .7f ? .08f : 0));
                }
            noiseTexture = MakeTexture("Ruido", 64, 64, data);

            data = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                    data[y * 64 + x] = Gray(.94f + .06f * TileFbm(x / 64f, y / 64f, 5, 3));
            plasterTexture = MakeTexture("Yeso", 64, 64, data);

            data = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float u = x / 64f, v = y / 64f;
                    float wave = Mathf.Sin((v + .08f * Mathf.Sin(u * Mathf.PI * 2 * 2)) * Mathf.PI * 2 * 6);
                    data[y * 64 + x] = Gray(.84f + .12f * Mathf.Pow(Mathf.Max(0, wave), 4) + .04f * TileNoise(u, v, 8, 2));
                }
            rippleTexture = MakeTexture("Agua", 64, 64, data);

            data = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                    float a = Mathf.Clamp01(1 - d);
                    data[y * 64 + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
                }
            glowTexture = MakeTexture("Brillo", 64, 64, data, false);

            // A sakura petal: a rounded drop with a small notch at the tip.
            data = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float px = (x - 15.5f) / 10f, py = (y - 15.5f) / 15f;
                    float width = Mathf.Sqrt(Mathf.Max(0, 1 - py * py)) * (.75f + .25f * py);
                    bool inside = Mathf.Abs(px) < width && !(py > .72f && Mathf.Abs(px) < .18f);
                    float shade = .88f + .12f * (1 - Mathf.Abs(px));
                    data[y * 32 + x] = inside ? Gray(shade) : new Color32(255, 255, 255, 0);
                }
            petalTexture = MakeTexture("Petalo", 32, 32, data, false);
        }

        // Washi: soft cloudy texture with long visible fibers, plus torn (deckled) edges.
        void BuildWashi()
        {
            var random = new System.Random(7);
            washiTile = new float[WashiTile * WashiTile];
            for (int y = 0; y < WashiTile; y++)
                for (int x = 0; x < WashiTile; x++)
                    washiTile[y * WashiTile + x] = (TileFbm(x / (float)WashiTile, y / (float)WashiTile, 6, 4) - .5f) * 12;
            for (int f = 0; f < 170; f++)
            {
                float px = (float)random.NextDouble() * WashiTile, py = (float)random.NextDouble() * WashiTile;
                float angle = (float)(random.NextDouble() * Mathf.PI * 2);
                float bend = (float)(random.NextDouble() - .5) * .08f;
                int length = 12 + random.Next(40);
                float delta = random.NextDouble() < .65 ? 8 : -11;
                for (int s = 0; s < length; s++)
                {
                    angle += bend;
                    px += Mathf.Cos(angle);
                    py += Mathf.Sin(angle);
                    int ix = ((int)px % WashiTile + WashiTile) % WashiTile, iy = ((int)py % WashiTile + WashiTile) % WashiTile;
                    float fade = 1 - Mathf.Abs(s / (float)length - .5f) * 1.2f;
                    washiTile[iy * WashiTile + ix] += delta * fade;
                }
            }

            paperBase = new Color32[Resolution * Resolution];
            for (int y = 0; y < Resolution; y++)
                for (int x = 0; x < Resolution; x++)
                    paperBase[y * Resolution + x] = WashiPixel(x * WashiTile / (float)Resolution, y * WashiTile / (float)Resolution,
                        x / (float)(Resolution - 1), y / (float)(Resolution - 1), true);
            sheetBase = new Color32[SheetResolution * SheetResolution];
            for (int y = 0; y < SheetResolution; y++)
                for (int x = 0; x < SheetResolution; x++)
                    sheetBase[y * SheetResolution + x] = WashiPixel(x, y, x / (float)(SheetResolution - 1), y / (float)(SheetResolution - 1), true);
        }

        float WashiAt(float x, float y)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            float Sample(int sx, int sy) => washiTile[((sy % WashiTile + WashiTile) % WashiTile) * WashiTile + (sx % WashiTile + WashiTile) % WashiTile];
            return Mathf.Lerp(Mathf.Lerp(Sample(x0, y0), Sample(x0 + 1, y0), fx), Mathf.Lerp(Sample(x0, y0 + 1), Sample(x0 + 1, y0 + 1), fx), fy);
        }

        // tx, ty: position in the washi tile; u, v: position on the sheet (0..1) for the torn edge.
        Color32 WashiPixel(float tx, float ty, float u, float v, bool tornEdges)
        {
            float d = WashiAt(tx, ty);
            float alpha = 1;
            if (tornEdges)
            {
                // Distance to the nearest edge, in 256 px units, against a ragged border.
                float left = u, right = 1 - u, bottom = v, top = 1 - v;
                float edge = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top)) * 256;
                float along = left < right && left < bottom && left < top ? v + 1 : right < bottom && right < top ? v + 3 : bottom < top ? u + 5 : u + 7;
                float ragged = 2 + 5 * Mathf.PerlinNoise(along * 16, 1.7f) + 2 * Mathf.PerlinNoise(along * 60, 4.2f);
                alpha = Mathf.Clamp01((edge - ragged) / 1.3f);
                if (edge < ragged + 5) d -= 4 * (1 - (edge - ragged) / 5); // thinner, slightly darker fibers at the border
            }
            return new Color32((byte)Mathf.Clamp(PaperTone.r + d, 0, 255), (byte)Mathf.Clamp(PaperTone.g + d, 0, 255),
                (byte)Mathf.Clamp(PaperTone.b + d * .9f, 0, 255), (byte)(alpha * 255));
        }

        Material SpriteMaterial(Texture texture, Color color)
        {
            var material = new Material(Shader.Find("Sprites/Default")) { mainTexture = texture, color = color };
            materials.Add(material);
            return material;
        }

        Material Textured(Color color, Texture2D texture, Vector2 scale, float smoothness)
        {
            var material = MakeMaterial(color);
            material.mainTexture = texture;
            material.mainTextureScale = scale;
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        // ---------- Sky, sun, fog and post-processing ----------

        static Color SkyAt(Vector3 direction)
        {
            float elevation = Mathf.Asin(Mathf.Clamp(direction.y, -1, 1)) * Mathf.Rad2Deg;
            var horizon = new Color(1f, .74f, .52f);
            var orange = new Color(.98f, .56f, .38f);
            var pink = new Color(.80f, .44f, .56f);
            var violet = new Color(.47f, .32f, .60f);
            var deep = new Color(.22f, .17f, .40f);
            Color c;
            if (elevation < 0) c = Color.Lerp(horizon * .85f, new Color(.36f, .26f, .30f), -elevation / 20);
            else if (elevation < 6) c = Color.Lerp(horizon, orange, elevation / 6);
            else if (elevation < 22) c = Color.Lerp(orange, pink, (elevation - 6) / 16);
            else if (elevation < 50) c = Color.Lerp(pink, violet, (elevation - 22) / 28);
            else c = Color.Lerp(violet, deep, (elevation - 50) / 40);
            Vector3 flat = new Vector3(direction.x, 0, direction.z).normalized;
            Vector3 sun = new Vector3(SunPosition.x, 0, SunPosition.z).normalized;
            float toward = Mathf.Pow(Mathf.Max(0, Vector3.Dot(flat, sun)), 6) * (1 - Mathf.Clamp01(elevation / 50));
            c = Color.Lerp(c, new Color(1f, .64f, .36f), toward * .7f);
            c.a = 1;
            return c;
        }

        void BuildAtmosphere()
        {
            // Gradient sky: an inside-out sphere with vertex colors that follows the camera.
            const int rings = 14, segments = 32;
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            for (int i = 0; i <= rings; i++)
            {
                float elevation = Mathf.Lerp(-25, 90, i / (float)rings) * Mathf.Deg2Rad;
                for (int j = 0; j <= segments; j++)
                {
                    float azimuth = j * Mathf.PI * 2 / segments;
                    var direction = new Vector3(Mathf.Cos(elevation) * Mathf.Cos(azimuth), Mathf.Sin(elevation), Mathf.Cos(elevation) * Mathf.Sin(azimuth));
                    vertices.Add(direction);
                    colors.Add(SkyAt(direction));
                    if (i == 0 || j == segments) continue;
                    int a = (i - 1) * (segments + 1) + j, b = i * (segments + 1) + j;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                }
            }
            skyDirections = vertices.ToArray();
            var skyMesh = new Mesh { name = "Cielo" };
            skyMesh.SetVertices(vertices);
            skyMesh.SetColors(colors);
            skyMesh.SetTriangles(triangles, 0);
            skyMesh.RecalculateBounds();
            meshes.Add(skyMesh);
            this.skyMesh = skyMesh;
            var sky = new GameObject("Cielo de atardecer", typeof(MeshFilter), typeof(MeshRenderer));
            skyDome = sky.transform;
            skyDome.SetParent(transform);
            skyDome.localScale = Vector3.one * 400;
            sky.GetComponent<MeshFilter>().sharedMesh = skyMesh;
            var skyRenderer = sky.GetComponent<MeshRenderer>();
            var skyMaterial = SpriteMaterial(null, Color.white);
            // Drawn with the opaque objects and without depth: anything in front simply covers it.
            skyMaterial.renderQueue = 1000;
            skyRenderer.sharedMaterial = skyMaterial;
            skyRenderer.shadowCastingMode = ShadowCastingMode.Off;
            skyRenderer.receiveShadows = false;

            // A low warm sun with soft shadows.
            var sunObject = new GameObject("Sol de atardecer", typeof(Light));
            sunObject.transform.SetParent(transform);
            sunObject.transform.rotation = Quaternion.LookRotation(-SunPosition.normalized);
            sunLight = sunObject.GetComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.color = SunLightColor;
            sunLight.intensity = 1.45f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = .75f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.52f, .44f, .62f);
            RenderSettings.ambientEquatorColor = new Color(.64f, .52f, .48f);
            RenderSettings.ambientGroundColor = new Color(.26f, .20f, .18f);
            RenderSettings.ambientIntensity = 1;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogStartDistance = 14;
            RenderSettings.fogEndDistance = 75;

            // Sun halo (blooms) behind the disc.
            sunHalo = AddHalo(SunPosition + new Vector3(0, 0, .5f), 9, new Color(1f, .62f, .32f, .55f)).GetComponent<Renderer>().sharedMaterial;
        }

        void BuildPostProcessing(Camera target)
        {
            if (target == null) return;
            volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = volumeProfile.Add<Bloom>(true);
            bloom.threshold.Override(.82f);
            bloom.intensity.Override(.75f);
            bloom.scatter.Override(.62f);
            bloom.tint.Override(new Color(1f, .86f, .72f));
            bloom.highQualityFiltering.Override(false);
            bloom.maxIterations.Override(4);
            vignette = volumeProfile.Add<Vignette>(true);
            vignette.intensity.Override(.3f);
            vignette.smoothness.Override(.45f);
            vignette.color.Override(new Color(.14f, .05f, .08f));
            var color = volumeProfile.Add<ColorAdjustments>(true);
            color.contrast.Override(8);
            color.saturation.Override(6);
            color.colorFilter.Override(new Color(1f, .97f, .92f));
            var balance = volumeProfile.Add<WhiteBalance>(true);
            whiteBalance = balance;
            balance.temperature.Override(6);
            var holder = new GameObject("Postproceso");
            holder.transform.SetParent(transform);
            volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10;
            volume.sharedProfile = volumeProfile;
            target.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }

        // ---------- Lanterns, halos, bamboo, sakura ----------

        Transform AddHalo(Vector3 position, float size, Color color)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Halo";
            quad.transform.SetParent(transform);
            quad.transform.position = position;
            quad.transform.localScale = Vector3.one * size;
            Destroy(quad.GetComponent<Collider>());
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = SpriteMaterial(glowTexture, color);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            halos.Add(quad.transform);
            return quad.transform;
        }

        // body: the part that glows. It lights up (color, halo and a small point light) when the player comes near.
        Lantern AddLantern(GameObject body, Color off, Color on, Vector3 lightPosition, float range, float intensity)
        {
            var material = MakeMaterial(off, true);
            body.GetComponent<Renderer>().sharedMaterial = material;
            var lantern = new Lantern
            {
                material = material,
                off = off,
                on = on,
                position = lightPosition,
                intensity = intensity,
                seed = lanterns.Count * 1.37f,
            };
            lantern.halo = AddHalo(lightPosition, 1.1f, new Color(on.r, on.g * .85f, on.b * .7f, 0));
            lantern.haloMaterial = lantern.halo.GetComponent<Renderer>().sharedMaterial;
            var lightObject = new GameObject("Luz de farol", typeof(Light));
            lightObject.transform.SetParent(transform);
            lightObject.transform.position = lightPosition;
            lantern.light = lightObject.GetComponent<Light>();
            lantern.light.type = LightType.Point;
            lantern.light.color = new Color(1, .68f, .4f);
            lantern.light.range = range;
            lantern.light.intensity = 0;
            lantern.light.shadows = LightShadows.None;
            lantern.light.enabled = false;
            lanterns.Add(lantern);
            return lantern;
        }

        GameObject PaperLantern(string label, Vector3 center, Color paper)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(body, label, center, new Vector3(.26f, .19f, .26f), wood);
            Destroy(body.GetComponent<Collider>());
            foreach (float dy in new[] { -.2f, .2f })
            {
                var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(cap, "Lantern cap", center + new Vector3(0, dy, 0), new Vector3(.18f, .02f, .18f), wood);
                Destroy(cap.GetComponent<Collider>());
            }
            AddLantern(body, paper * .55f, new Color(1f, .62f, .42f), center, 3.2f, 1.4f);
            return body;
        }

        void StoneLantern(Vector3 basePosition, float scale)
        {
            Box("Stone lantern base", basePosition + new Vector3(0, .08f, 0) * scale, new Vector3(.45f, .16f, .45f) * scale, stone);
            Box("Stone lantern pillar", basePosition + new Vector3(0, .45f, 0) * scale, new Vector3(.18f, .6f, .18f) * scale, stone);
            Box("Stone lantern platform", basePosition + new Vector3(0, .8f, 0) * scale, new Vector3(.4f, .08f, .4f) * scale, stone);
            var fire = Box("Stone lantern fire", basePosition + new Vector3(0, .98f, 0) * scale, new Vector3(.26f, .26f, .26f) * scale, stone);
            Box("Stone lantern roof", basePosition + new Vector3(0, 1.17f, 0) * scale, new Vector3(.52f, .1f, .52f) * scale, stone);
            Box("Stone lantern top", basePosition + new Vector3(0, 1.27f, 0) * scale, new Vector3(.14f, .1f, .14f) * scale, stone);
            AddLantern(fire, new Color(.42f, .34f, .24f), new Color(1f, .86f, .56f), basePosition + new Vector3(0, .98f, 0) * scale, 3, 1.2f);
        }

        void UpdateLanterns(Vector3 viewer)
        {
            float time = Time.time;
            foreach (var lantern in lanterns)
            {
                Vector3 offset = lantern.position - viewer;
                offset.y = 0;
                float target = lantern.forced || offset.sqrMagnitude < 5.5f * 5.5f ? 1 : 0;
                lantern.glow = Mathf.MoveTowards(lantern.glow, target, Time.deltaTime * (target > lantern.glow ? 1.2f : .5f));
                float flicker = 1 + .06f * Mathf.Sin(time * 13 + lantern.seed) + .05f * (Mathf.PerlinNoise(time * 3, lantern.seed) - .5f);
                // At night every lantern glows from afar; only the near ones (and forced) cast real light.
                float g = Mathf.Max(lantern.glow, night * .85f) * flicker;
                lantern.material.color = Color.Lerp(lantern.off, lantern.on, Mathf.Clamp01(g));
                var haloColor = lantern.haloMaterial.color;
                haloColor.a = .5f * Mathf.Clamp01(g);
                lantern.haloMaterial.color = haloColor;
                lantern.light.enabled = lantern.glow > .01f;
                lantern.light.intensity = lantern.intensity * lantern.glow * flicker * (lantern.forced ? 1.5f : 1);
            }
        }

        static Mesh builtinCylinder, builtinCube;

        // Bamboo grove: hundreds of pieces merged into three meshes (stems, nodes, leaves).
        void BambooGrove(Vector3 min, Vector3 max, int count, int seed)
        {
            if (builtinCylinder == null) builtinCylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            if (builtinCube == null) builtinCube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var random = new System.Random(seed);
            float R() => (float)random.NextDouble();
            var stems = new List<CombineInstance>();
            var nodes = new List<CombineInstance>();
            var leaves = new List<CombineInstance>();
            for (int i = 0; i < count; i++)
            {
                var root = new Vector3(Mathf.Lerp(min.x, max.x, R()), 0, Mathf.Lerp(min.z, max.z, R()));
                float height = 3.6f + 1.8f * R();
                float radius = .035f + .02f * R();
                var lean = Quaternion.Euler((R() - .5f) * 7, R() * 360, (R() - .5f) * 7);
                Vector3 up = lean * Vector3.up;
                stems.Add(new CombineInstance { mesh = builtinCylinder, transform = Matrix4x4.TRS(root + up * height * .5f, lean, new Vector3(radius * 2, height * .5f, radius * 2)) });
                for (float y = .35f; y < height; y += .38f + .06f * R())
                    nodes.Add(new CombineInstance { mesh = builtinCylinder, transform = Matrix4x4.TRS(root + up * y, lean, new Vector3(radius * 2.3f, .012f, radius * 2.3f)) });
                for (int k = 0; k < 16; k++)
                {
                    float y = height * (.55f + .45f * R());
                    float yaw = R() * 360;
                    var direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    var center = root + up * y + direction * .13f;
                    var rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(18 + 22 * R(), 0, (R() - .5f) * 30);
                    leaves.Add(new CombineInstance { mesh = builtinCube, transform = Matrix4x4.TRS(center, rotation, new Vector3(.04f, .004f, .24f)) });
                }
            }
            var stemMaterial = MakeMaterial(new Color(.46f, .60f, .27f));
            stemMaterial.SetFloat("_Smoothness", .45f);
            CombinedObject("Bambu - tallos", stems, stemMaterial);
            CombinedObject("Bambu - nudos", nodes, MakeMaterial(new Color(.32f, .42f, .19f)));
            CombinedObject("Bambu - hojas", leaves, MakeMaterial(new Color(.30f, .50f, .21f)));
            var blocker = new GameObject("Bambu - colision", typeof(BoxCollider));
            blocker.transform.SetParent(transform);
            blocker.transform.position = (min + max) * .5f + Vector3.up;
            blocker.GetComponent<BoxCollider>().size = new Vector3(max.x - min.x, 2, max.z - min.z);
        }

        void CombinedObject(string label, List<CombineInstance> parts, Material material)
        {
            var mesh = new Mesh { name = label, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            meshes.Add(mesh);
            var item = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(transform);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            item.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        void SakuraTree(Vector3 basePosition)
        {
            var bark = MakeMaterial(new Color(.24f, .15f, .12f));
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(trunk, "Sakura trunk", basePosition + new Vector3(0, 1.1f, 0), new Vector3(.28f, 1.1f, .28f), bark);
            trunk.transform.rotation = Quaternion.Euler(0, 0, 6);
            foreach (var branch in new[] { new Vector3(.5f, 2.1f, .2f), new Vector3(-.45f, 2.2f, -.25f), new Vector3(.1f, 2.3f, -.5f) })
            {
                var limb = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(limb, "Sakura branch", basePosition + branch * .5f + new Vector3(0, 1.2f, 0), new Vector3(.1f, .55f, .1f), bark);
                limb.transform.rotation = Quaternion.FromToRotation(Vector3.up, new Vector3(branch.x, 1, branch.z));
                Destroy(limb.GetComponent<Collider>());
            }
            var blossom = MakeMaterial(new Color(.98f, .72f, .80f));
            var blossomLight = MakeMaterial(new Color(1f, .84f, .89f));
            var random = new System.Random((int)(basePosition.x * 100));
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.4f;
                var offset = new Vector3(Mathf.Cos(a) * (.4f + .5f * (float)random.NextDouble()), 2.5f + .7f * (float)random.NextDouble(), Mathf.Sin(a) * (.4f + .5f * (float)random.NextDouble()));
                var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(crown, "Sakura blossom", basePosition + offset, Vector3.one * (1 + .5f * (float)random.NextDouble()), i % 3 == 0 ? blossomLight : blossom);
                Destroy(crown.GetComponent<Collider>());
            }
            SakuraPetals(basePosition + new Vector3(1, 3.6f, 0), new Vector3(6, .6f, 6), 14);
        }

        void SakuraPetals(Vector3 center, Vector3 size, float rate)
        {
            if (petalMaterial == null) petalMaterial = SpriteMaterial(petalTexture, Color.white);
            var holder = new GameObject("Petalos de sakura");
            holder.transform.SetParent(transform);
            holder.transform.position = center;
            var system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.duration = 10;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8, 12);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.045f, .075f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .76f, .84f), new Color(1f, .9f, .94f));
            main.gravityModifier = .01f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;
            var emission = system.emission;
            emission.rateOverTime = rate;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = size;
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(.12f, .35f);
            velocity.y = new ParticleSystem.MinMaxCurve(-.38f, -.22f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.12f, .12f);
            var spin = system.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = petalMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
        }

        // A crescent moon mesh facing +X, between an outer half circle and an inner half ellipse.
        Mesh CrescentMesh(float radius)
        {
            const int steps = 24;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(-90, 90, i / (float)steps) * Mathf.Deg2Rad;
                vertices.Add(new Vector3(0, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius));
                vertices.Add(new Vector3(0, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius * .42f));
                if (i == 0) continue;
                int o = (i - 1) * 2;
                triangles.AddRange(new[] { o, o + 1, o + 2, o + 1, o + 3, o + 2 });
                triangles.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 });
            }
            var mesh = new Mesh { name = "Luna creciente" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            return mesh;
        }

        // ---------- Per frame ----------

        void LateUpdate()
        {
            if (ink == null) return;
            var view = desktopCamera != null ? desktopCamera : Camera.main;
            if (view == null) return;
            Vector3 eye = view.transform.position;
            if (skyDome != null) skyDome.position = eye;
            var facing = view.transform.rotation;
            foreach (var halo in halos) halo.rotation = facing;
            UpdateLanterns(practicing ? paperCenter : eye);
            if (waterMaterial != null)
            {
                waterOffset += new Vector2(.012f, .045f) * Time.deltaTime;
                waterMaterial.mainTextureOffset = waterOffset;
            }
            UpdateLife(eye);
            UpdateSound();
        }

        void DestroyLook()
        {
            foreach (var texture in generatedTextures) if (texture != null) Destroy(texture);
            if (volumeProfile != null) Destroy(volumeProfile);
        }
    }
}
