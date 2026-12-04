using System.Collections.Generic;
using UnityEngine;

namespace KanjiBrush
{
    // The explorable world: the practice room, a garden and a temple yard.
    // Sheets of paper (hojas) are stuck on objects: a door, a tree, a rock, a lantern...
    // Each sheet shows the object's kanji, and the player writes it right on that sheet.
    public sealed partial class BrushStudio
    {
        sealed class Station
        {
            public string zone;
            public string objectName;
            public KanjiData[] kanji;
            public int index;
            public Vector3 paper;
            // Rotation of the sheet quad: local X = right, local Y = up, back = out of the paper.
            public Quaternion rotation;
            public Vector3 brushRest;
            public Texture2D sheetTexture;
            public Renderer sheetRenderer;
            public TextMesh sheetLabel;
            // Sheet, pins, plaque and label: they move together when the object moves (the door).
            public readonly List<Transform> parts = new List<Transform>();
            public Transform pivot;
            public Vector3 localPaper;
            public Quaternion localRotation;
            public bool hidden; // secret sheets, revealed by the ema wishes
            public KanjiData Current => kanji[index];
            public Vector3 Normal => rotation * Vector3.back;
        }

        const int SheetResolution = 256;
        // Labels are paper colored on a small dark wooden plaque, so they read on any object.
        static readonly Color LabelColor = new Color(.96f, .91f, .80f);
        static readonly Color TargetColor = new Color(1f, .55f, .35f);
        Material wood, wall, floorWood, grass, gravel, fence, stone, water, lacquer, leaf, straw, pin, doorWood, black;
        readonly Dictionary<string, Color32[]> artByKanji = new Dictionary<string, Color32[]>();
        readonly Dictionary<string, Texture2D> modelTextures = new Dictionary<string, Texture2D>();

        void BuildWorld()
        {
            // Dark woods, plaster, stone and water with generated textures (see BrushStudio.Look.cs).
            wood = Textured(new Color(.36f, .21f, .13f), woodTexture, Vector2.one, .35f);
            doorWood = Textured(new Color(.27f, .15f, .09f), woodTexture, Vector2.one, .3f);
            wall = Textured(new Color(.84f, .80f, .73f), plasterTexture, Vector2.one, .1f);
            floorWood = Textured(new Color(.62f, .44f, .29f), woodTexture, new Vector2(6, 1), .4f);
            grass = Textured(new Color(.42f, .56f, .30f), noiseTexture, new Vector2(9, 10), .1f);
            gravel = Textured(new Color(.80f, .76f, .70f), noiseTexture, new Vector2(14, 15), .05f);
            fence = Textured(new Color(.48f, .32f, .20f), woodTexture, Vector2.one, .25f);
            stone = Textured(new Color(.56f, .58f, .62f), stoneTexture, Vector2.one, .08f);
            water = Textured(new Color(.24f, .45f, .58f), rippleTexture, new Vector2(2, 8), .95f);
            waterMaterial = water;
            lacquer = MakeMaterial(new Color(.84f, .20f, .10f));
            lacquer.SetFloat("_Smoothness", .55f);
            black = MakeMaterial(new Color(.08f, .06f, .06f));
            black.SetFloat("_Smoothness", .4f);
            leaf = MakeMaterial(new Color(.22f, .40f, .18f));
            straw = MakeMaterial(new Color(.84f, .74f, .48f));
            pin = MakeMaterial(new Color(.75f, .1f, .07f));

            compounds = BuildCompounds();
            Box("Outer ground", new Vector3(0, -.08f, 2), new Vector3(70, .1f, 70), Textured(new Color(.38f, .45f, .26f), noiseTexture, new Vector2(40, 40), .05f));
            BuildDojo();
            BuildGarden();
            BuildTemple();
            BuildSensei();
            BuildBellTower();
            BuildEma();
            BuildKoiFeeding();
            DrawSheet(examStation);
        }

        void BuildDojo()
        {
            Box("Floor", new Vector3(0, -.06f, 1), new Vector3(5, .1f, 5), floorWood);
            Box("Back wall", new Vector3(0, 1.5f, 2.4f), new Vector3(5, 3, .1f), wall);
            // The front wall has an opening behind the door (it leads to the koi pond patio).
            Box("Front wall", new Vector3(-2.1f, 1.5f, -1.5f), new Vector3(.8f, 3, .1f), wall);
            Box("Front wall", new Vector3(.9f, 1.5f, -1.5f), new Vector3(3.2f, 3, .1f), wall);
            Box("Front wall lintel", new Vector3(-1.2f, 2.565f, -1.5f), new Vector3(1, .87f, .1f), wall);
            Box("Ceiling", new Vector3(0, 3, .5f), new Vector3(5, .1f, 4), wall);
            // Openings: right to the garden, left to the temple yard.
            WallAlongZ("Left wall", -2.5f, -1.5f, 2.5f, 3, wall, -.4f);
            WallAlongZ("Right wall", 2.5f, -1.5f, 2.5f, 3, wall, -.4f);
            Label("JARDIN >", new Vector3(2.44f, 2.45f, -.4f), .05f, Color.black).rotation = Quaternion.Euler(0, 90, 0);
            Label("< TEMPLO", new Vector3(-2.44f, 2.45f, -.4f), .05f, Color.black).rotation = Quaternion.Euler(0, -90, 0);

            // Dark wooden pillars and ceiling beams, and a paper floor lamp (andon) that lights up.
            foreach (float x in new[] { -2.4f, 2.4f })
                foreach (float z in new[] { -1.4f, 2.3f })
                    Box("Pillar", new Vector3(x, 1.5f, z), new Vector3(.16f, 3, .16f), wood);
            foreach (float z in new[] { -.2f, 1.2f })
                Box("Ceiling beam", new Vector3(0, 2.88f, z), new Vector3(4.8f, .14f, .16f), wood);
            Box("Andon base", new Vector3(1.9f, .1f, 1.85f), new Vector3(.36f, .2f, .36f), wood);
            foreach (float x in new[] { -.16f, .16f })
                foreach (float z in new[] { -.16f, .16f })
                    Box("Andon frame", new Vector3(1.9f + x, .5f, 1.85f + z), new Vector3(.03f, .8f, .03f), wood);
            var andon = Box("Andon paper", new Vector3(1.9f, .55f, 1.85f), new Vector3(.3f, .5f, .3f), wood);
            AddLantern(andon, new Color(.62f, .55f, .42f), new Color(1f, .9f, .66f), new Vector3(1.9f, .62f, 1.85f), 4.2f, 1.6f);

            // The practice table: one, two and three (stations[0], also the VR table).
            Box("Table", new Vector3(0, .75f, .7f), new Vector3(1.7f, .1f, 1), wood);
            foreach (float x in new[] { -.7f, .7f })
                foreach (float z in new[] { .35f, 1.05f })
                    Box("Table leg", new Vector3(x, .35f, z), new Vector3(.08f, .7f, .08f), wood);
            var table = AddSheet("Sala de practica", "la mesa", new Vector3(0, .815f, .65f), Vector3.up, Vector3.forward, false,
                KanjiLibrary.Ichi, KanjiLibrary.Ni, KanjiLibrary.San);
            table.brushRest = new Vector3(.48f, .205f, -.1f);

            // Three candles at the back of the table: one lights up for each of 一 二 三.
            for (int i = 0; i < 3; i++)
            {
                var candle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(candle, "Candle", new Vector3(-.74f + i * .12f, .855f, 1.08f), new Vector3(.04f, .055f, .04f), MakeMaterial(new Color(.95f, .92f, .84f)));
                Destroy(candle.GetComponent<Collider>());
                var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(flame, "Candle flame", new Vector3(-.74f + i * .12f, .935f, 1.08f), new Vector3(.018f, .035f, .018f), MakeMaterial(new Color(1f, .78f, .35f), true));
                Destroy(flame.GetComponent<Collider>());
                flame.SetActive(false);
                candleFlames[i] = flame.transform;
                candleHalos[i] = AddHalo(flame.transform.position, .22f, new Color(1f, .7f, .35f, 0));
            }
            // Suzuri (ink stone) with a little pool of ink, where the brush is dipped.
            Box("Suzuri", new Vector3(.62f, .815f, 1.08f), new Vector3(.16f, .03f, .22f), black);
            var inkPool = Box("Suzuri ink", new Vector3(.62f, .832f, 1.12f), new Vector3(.12f, .006f, .1f), MakeMaterial(new Color(.02f, .02f, .03f)));
            inkPool.GetComponent<Renderer>().sharedMaterial.SetFloat("_Smoothness", .95f);
            Destroy(inkPool.GetComponent<Collider>());

            // 門: a wooden door in the front wall, with a sheet stuck on it. It hangs on a hinge
            // (right side) so it can swing open into the room once its kanji is written.
            doorPivot = new GameObject("Door hinge").transform;
            doorPivot.SetParent(transform);
            doorPivot.position = new Vector3(-.7f, 0, -1.42f);
            var door = Box("Door", new Vector3(-1.2f, 1.05f, -1.42f), new Vector3(1, 2.1f, .06f), doorWood);
            door.transform.SetParent(doorPivot, true);
            Box("Door frame", new Vector3(-1.74f, 1.1f, -1.42f), new Vector3(.08f, 2.2f, .1f), wood);
            Box("Door frame", new Vector3(-.66f, 1.1f, -1.42f), new Vector3(.08f, 2.2f, .1f), wood);
            Box("Door frame", new Vector3(-1.2f, 2.17f, -1.42f), new Vector3(1.16f, .08f, .1f), wood);
            var handle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Place(handle, "Door handle", new Vector3(-1.6f, 1, -1.37f), Vector3.one * .06f, MakeMaterial(new Color(.75f, .6f, .25f)));
            handle.transform.SetParent(doorPivot, true);
            doorStation = AddSheet("Sala de practica", "la puerta", new Vector3(-1.2f, 1.35f, -1.388f), Vector3.forward, Vector3.up, true, KanjiLibrary.Mon);
            AttachStation(doorStation, doorPivot);
            BuildPondPatio();
        }

        // Behind the door: a small gravel patio with a koi pond, closed by a low fence.
        void BuildPondPatio()
        {
            Box("Patio floor", new Vector3(0, -.06f, -3), new Vector3(5, .1f, 3), gravel);
            WallAlongX("Patio fence", -4.5f, -2.5f, 2.5f, .9f, fence);
            var pond = new Vector3(.2f, 0, -3.1f);
            // An oval of water (a flattened cylinder) inside the ring of stones.
            var pondWater = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(pondWater, "Pond water", pond + new Vector3(0, .004f, 0), new Vector3(2.55f, .006f, 1.62f), water);
            Destroy(pondWater.GetComponent<Collider>());
            var random = new System.Random(4);
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2;
                var rim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(rim, "Pond stone", pond + new Vector3(Mathf.Cos(a) * 1.3f, .04f, Mathf.Sin(a) * .84f),
                    new Vector3(.34f + .12f * (float)random.NextDouble(), .16f, .3f + .1f * (float)random.NextDouble()), stone);
            }
            StoneLantern(new Vector3(-1.9f, 0, -3.9f), .9f);
            for (int i = 0; i < 5; i++) AddKoi(pondKoi, i, 5);
        }

        void BuildGarden()
        {
            Box("Garden floor", new Vector3(7, -.06f, .5f), new Vector3(9, .1f, 10), grass);
            WallAlongZ("Garden fence", 11.5f, -4.5f, 5.5f, .9f, fence);
            WallAlongX("Garden fence", -4.5f, 2.55f, 11.5f, .9f, fence);
            WallAlongX("Garden fence", 5.5f, 2.55f, 11.5f, .9f, fence);
            WallAlongZ("Garden fence", 2.5f, -4.5f, -1.5f, .9f, fence);
            WallAlongZ("Garden fence", 2.5f, 2.5f, 5.5f, .9f, fence);

            // 木: a big sacred tree with a straw rope; the sheet hangs on a plaque nailed to the trunk.
            var treeBase = new Vector3(4.8f, 0, -1.2f);
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(trunk, "Tree trunk", treeBase + new Vector3(0, 1.4f, 0), new Vector3(.9f, 1.4f, .9f), wood);
            var rope = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(rope, "Shimenawa rope", treeBase + new Vector3(0, 2.05f, 0), new Vector3(.98f, .05f, .98f), straw);
            Destroy(rope.GetComponent<Collider>());
            foreach (var offset in new[] { new Vector3(0, 3.4f, 0), new Vector3(.7f, 3.0f, .1f), new Vector3(-.65f, 3.1f, -.2f), new Vector3(0, 3.0f, .6f), new Vector3(.1f, 3.05f, -.65f) })
            {
                var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(crown, "Tree crown", treeBase + offset, Vector3.one * 1.5f, leaf);
                Destroy(crown.GetComponent<Collider>());
            }
            Box("Tree plaque", treeBase + new Vector3(-.47f, 1.3f, 0), new Vector3(.04f, .62f, .72f), fence);
            AddSheet("Jardin", "el arbol", treeBase + new Vector3(-.492f, 1.3f, 0), Vector3.left, Vector3.up, true, KanjiLibrary.Ki);
            for (int i = 0; i < 3; i++) AddKoi(riverKoi, i + 7, 3);

            // 川: a stream crossing the garden, a small bridge and a wooden sign on the bank.
            var river = Box("River", new Vector3(10, -.003f, .5f), new Vector3(.9f, .012f, 10), water);
            Destroy(river.GetComponent<Collider>());
            for (int i = 0; i < 7; i++)
            {
                var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                float z = -4 + i * 1.45f;
                Place(rock, "River rock", new Vector3(i % 2 == 0 ? 9.45f : 10.55f, .02f, z), new Vector3(.35f, .16f, .3f), stone);
            }
            Box("Bridge", new Vector3(10, .08f, -2.6f), new Vector3(1.6f, .06f, .8f), fence);
            foreach (float z in new[] { -2.98f, -2.22f })
                Box("Bridge rail", new Vector3(10, .45f, z), new Vector3(1.6f, .05f, .05f), lacquer);
            foreach (float z in new[] { .02f, .98f })
                Box("Sign post", new Vector3(9.25f, .8f, z), new Vector3(.06f, 1.6f, .06f), wood);
            Box("River sign", new Vector3(9.25f, 1.3f, .5f), new Vector3(.05f, .68f, .84f), fence);
            AddSheet("Jardin", "el letrero del rio", new Vector3(9.223f, 1.3f, .5f), Vector3.left, Vector3.up, true, KanjiLibrary.Kawa);

            // 山: mountains beyond the fence (violet in the evening haze) and a stone stele looking at them.
            var mountain = MakeMaterial(new Color(.46f, .40f, .50f));
            Cone("Mountain", new Vector3(7, 0, 15), 5, 7, mountain);
            Cone("Mountain snow", new Vector3(7, 5.2f, 15), 1.33f, 1.85f, MakeMaterial(new Color(1f, .86f, .80f)));
            Cone("Mountain", new Vector3(2.5f, 0, 14), 3.5f, 4.5f, mountain);
            Cone("Mountain", new Vector3(11.5f, 0, 14.5f), 3.8f, 5, mountain);
            Box("Mountain stele", new Vector3(6.6f, .85f, 4.9f), new Vector3(.85f, 1.7f, .3f), stone);
            AddSheet("Jardin", "la piedra de la montana", new Vector3(6.6f, 1.25f, 4.748f), Vector3.back, Vector3.up, true, KanjiLibrary.Yama);

            // 石: a big rock in the corner of the garden.
            Box("Big rock", new Vector3(7.6f, .62f, -3.4f), new Vector3(1.2f, 1.25f, 1), Textured(new Color(.46f, .47f, .50f), stoneTexture, Vector2.one, .08f));
            foreach (var offset in new[] { new Vector3(-.85f, .2f, .1f), new Vector3(.8f, .15f, .3f) })
            {
                var pebble = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Place(pebble, "Rock", new Vector3(7.6f, 0, -3.4f) + offset, new Vector3(.6f, .45f, .55f), stone);
            }
            AddSheet("Jardin", "la roca", new Vector3(7.6f, .82f, -2.898f), Vector3.forward, Vector3.up, true, KanjiLibrary.Ishi);

            // Bamboo along the fences, small stone lanterns and a cherry tree.
            BambooGrove(new Vector3(2.9f, 0, 4.4f), new Vector3(5.6f, 0, 5.3f), 22, 3);
            BambooGrove(new Vector3(3.0f, 0, -4.35f), new Vector3(6.3f, 0, -3.7f), 20, 9);
            StoneLantern(new Vector3(9.0f, 0, -3.7f), 1);
            StoneLantern(new Vector3(3.4f, 0, 2.2f), 1);
            SakuraTree(new Vector3(10.4f, 0, 4.3f));
        }

        void BuildTemple()
        {
            Box("Temple floor", new Vector3(-7, -.06f, .5f), new Vector3(9, .1f, 10), gravel);
            WallAlongZ("Temple wall", -11.5f, -4.5f, 5.5f, .9f, stone);
            WallAlongX("Temple wall", -4.5f, -11.5f, -2.55f, .9f, stone);
            WallAlongX("Temple wall", 5.5f, -11.5f, -2.55f, .9f, stone);
            WallAlongZ("Temple wall", -2.5f, -4.5f, -1.5f, .9f, stone);
            WallAlongZ("Temple wall", -2.5f, 2.5f, 5.5f, .9f, stone);

            // Red torii at the entrance: vermilion posts on black bases, nuki, central strut with
            // a black plaque, and a black kasagi whose ends curve upwards.
            const float tx = -3.6f, tz = -.4f;
            foreach (float z in new[] { -1.35f, .55f })
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(post, "Torii post", new Vector3(tx, 1.38f, z), new Vector3(.2f, 1.38f, .2f), lacquer);
                var foot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(foot, "Torii base", new Vector3(tx, .13f, z), new Vector3(.27f, .13f, .27f), black);
            }
            Box("Torii nuki", new Vector3(tx, 2.22f, tz), new Vector3(.14f, .15f, 2.6f), lacquer);
            Box("Torii gakuzuka", new Vector3(tx, 2.46f, tz), new Vector3(.12f, .34f, .12f), lacquer);
            Box("Torii plaque", new Vector3(tx + .07f, 2.45f, tz), new Vector3(.04f, .4f, .28f), black);
            Box("Torii shimaki", new Vector3(tx, 2.69f, tz), new Vector3(.2f, .14f, 2.95f), lacquer);
            Box("Torii kasagi", new Vector3(tx, 2.83f, tz), new Vector3(.26f, .16f, 3.0f), black);
            foreach (float side in new[] { -1f, 1f })
            {
                var tip = Box("Torii kasagi end", new Vector3(tx, 2.88f, tz + side * 1.68f), new Vector3(.26f, .15f, .55f), black);
                tip.transform.rotation = Quaternion.Euler(-side * 11, 0, 0);
            }
            // Two paper lanterns hang from the nuki and light up when you get close.
            foreach (float z in new[] { -1.0f, .2f })
            {
                Box("Lantern cord", new Vector3(tx, 2.08f, z), new Vector3(.01f, .12f, .01f), black);
                PaperLantern("Chochin", new Vector3(tx, 1.84f, z), new Color(.85f, .24f, .14f));
            }

            // 火: a big stone lantern with a real flame light; the sheet is on its pillar.
            var lantern = new Vector3(-4.9f, 0, -2.6f);
            Box("Lantern base", lantern + new Vector3(0, .1f, 0), new Vector3(.9f, .2f, .9f), stone);
            Box("Lantern pillar", lantern + new Vector3(0, .7f, 0), new Vector3(.6f, 1, .6f), stone);
            Box("Lantern platform", lantern + new Vector3(0, 1.25f, 0), new Vector3(.8f, .1f, .8f), stone);
            var fireBox = Box("Lantern fire box", lantern + new Vector3(0, 1.55f, 0), new Vector3(.5f, .5f, .5f), stone);
            Box("Lantern roof", lantern + new Vector3(0, 1.88f, 0), new Vector3(.95f, .14f, .95f), stone);
            Box("Lantern top", lantern + new Vector3(0, 2.03f, 0), new Vector3(.3f, .16f, .3f), stone);
            templeFire = AddLantern(fireBox, new Color(.45f, .36f, .26f), new Color(1f, .82f, .5f), lantern + new Vector3(.45f, 1.55f, 0), 3.8f, 1.8f);
            AddSheet("Patio del templo", "la linterna de piedra", lantern + new Vector3(.302f, .72f, 0), Vector3.right, Vector3.up, true, KanjiLibrary.Hi);

            // 水: a stone water basin with a bamboo spout.
            var basin = new Vector3(-6.8f, 0, 4.3f);
            Box("Water basin", basin + new Vector3(0, .475f, 0), new Vector3(1.3f, .95f, .75f), stone);
            var basinWater = Box("Basin water", basin + new Vector3(0, .955f, 0), new Vector3(1.1f, .02f, .55f), water);
            Destroy(basinWater.GetComponent<Collider>());
            Box("Spout post", basin + new Vector3(.45f, .9f, .5f), new Vector3(.08f, 1.8f, .08f), wood);
            var spout = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(spout, "Bamboo spout", basin + new Vector3(.25f, 1.35f, .5f), new Vector3(.06f, .25f, .06f), MakeMaterial(new Color(.5f, .62f, .25f)));
            spout.transform.rotation = Quaternion.Euler(0, 0, 90);
            AddSheet("Patio del templo", "la fuente de agua", basin + new Vector3(0, .5f, -.377f), Vector3.back, Vector3.up, true, KanjiLibrary.Mizu);

            // 日: the sun over the yard, and a stele facing it.
            var sun = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(sun, "Sun", SunPosition, new Vector3(3, .05f, 3), MakeMaterial(new Color(1f, .62f, .30f), true));
            sunDisc = sun.transform;
            Destroy(sun.GetComponent<Collider>());
            sun.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sun.transform.rotation = Quaternion.Euler(90, 0, 0);
            Box("Sun stele", new Vector3(-9, .85f, 4.9f), new Vector3(.85f, 1.7f, .3f), stone);
            AddSheet("Patio del templo", "la piedra del sol", new Vector3(-9, 1.25f, 4.748f), Vector3.back, Vector3.up, true, KanjiLibrary.Nichi);

            // 月: a crescent moon rising in the violet sky, and its stele.
            var moon = new GameObject("Moon", typeof(MeshFilter), typeof(MeshRenderer));
            moon.transform.SetParent(transform);
            moon.transform.SetPositionAndRotation(new Vector3(-26, 9, .3f), Quaternion.Euler(-20, 0, 0));
            moon.GetComponent<MeshFilter>().sharedMesh = CrescentMesh(1.1f);
            moon.GetComponent<MeshRenderer>().sharedMaterial = MakeMaterial(new Color(1f, .96f, .82f), true);
            moon.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            moonHalo = AddHalo(new Vector3(-26.3f, 9, .3f), 4.5f, new Color(1f, .92f, .82f, .35f)).GetComponent<Renderer>().sharedMaterial;
            Box("Moon stele", new Vector3(-11.1f, .85f, .3f), new Vector3(.3f, 1.7f, .85f), stone);
            AddSheet("Patio del templo", "la piedra de la luna", new Vector3(-10.948f, 1.25f, .3f), Vector3.right, Vector3.up, true, KanjiLibrary.Tsuki);

            StoneLantern(new Vector3(-10.6f, 0, 3.0f), 1);
            SakuraTree(new Vector3(-9.6f, 0, -3.3f));
        }

        // A sheet of paper stuck on an object; the paintable paper moves onto it while writing.
        Station AddSheet(string zone, string objectName, Vector3 center, Vector3 normal, Vector3 up, bool pins, params KanjiData[] kanji)
        {
            var rotation = Quaternion.LookRotation(-normal, up);
            var station = new Station
            {
                zone = zone,
                objectName = objectName,
                kanji = kanji,
                paper = center,
                rotation = rotation,
                brushRest = normal * .1f,
            };
            station.sheetTexture = new Texture2D(SheetResolution, SheetResolution, TextureFormat.RGBA32, false);
            station.sheetTexture.wrapMode = TextureWrapMode.Clamp;
            var sheetMaterial = SpriteMaterial(station.sheetTexture, Color.white);
            var sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Place(sheet, "Kanji sheet - " + objectName, center + normal * .0005f, new Vector3(paperSize.x, paperSize.y, 1), sheetMaterial);
            sheet.transform.rotation = rotation;
            Destroy(sheet.GetComponent<Collider>());
            station.sheetRenderer = sheet.GetComponent<Renderer>();
            station.parts.Add(sheet.transform);
            Vector3 right = rotation * Vector3.right;
            if (pins)
                foreach (float side in new[] { -1f, 1f })
                {
                    var p = Box("Sheet pin", center + up * (paperSize.y * .5f - .03f) + right * side * (paperSize.x * .5f - .03f) + normal * .006f,
                        Vector3.one * .02f, pin);
                    p.transform.rotation = rotation;
                    Destroy(p.GetComponent<Collider>());
                    station.parts.Add(p.transform);
                }
            Vector3 labelPosition = center + up * (paperSize.y * .5f + .08f);
            var plaque = Box("Label plaque", labelPosition + normal * .006f, new Vector3(.66f, .13f, .012f), doorWood);
            plaque.transform.rotation = rotation;
            Destroy(plaque.GetComponent<Collider>());
            station.parts.Add(plaque.transform);
            station.sheetLabel = Label("", labelPosition + normal * .014f, .03f, LabelColor).GetComponent<TextMesh>();
            station.sheetLabel.transform.rotation = rotation;
            station.parts.Add(station.sheetLabel.transform);
            stations.Add(station);
            DrawSheet(station);
            return station;
        }

        GameObject Place(GameObject item, string label, Vector3 position, Vector3 scale, Material material)
        {
            item.name = label;
            item.transform.SetParent(transform);
            item.transform.position = position;
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item;
        }

        void WallAlongZ(string label, float x, float zMin, float zMax, float height, Material material, float doorCenter = float.NaN)
        {
            if (float.IsNaN(doorCenter))
            {
                Box(label, new Vector3(x, height * .5f, (zMin + zMax) * .5f), new Vector3(.1f, height, zMax - zMin), material);
                return;
            }
            const float doorWidth = 1.2f, doorHeight = 2.2f;
            float d0 = doorCenter - doorWidth * .5f, d1 = doorCenter + doorWidth * .5f;
            Box(label, new Vector3(x, height * .5f, (zMin + d0) * .5f), new Vector3(.1f, height, d0 - zMin), material);
            Box(label, new Vector3(x, height * .5f, (d1 + zMax) * .5f), new Vector3(.1f, height, zMax - d1), material);
            Box(label + " lintel", new Vector3(x, (height + doorHeight) * .5f, doorCenter), new Vector3(.1f, height - doorHeight, doorWidth), material);
        }

        void WallAlongX(string label, float z, float xMin, float xMax, float height, Material material)
        {
            Box(label, new Vector3((xMin + xMax) * .5f, height * .5f, z), new Vector3(xMax - xMin, height, .1f), material);
        }

        void Cone(string label, Vector3 basePosition, float radius, float height, Material material)
        {
            var item = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(transform);
            item.transform.position = basePosition;
            const int segments = 20;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2 / segments, a1 = (i + 1) * Mathf.PI * 2 / segments;
                int k = vertices.Count;
                vertices.Add(new Vector3(0, height, 0));
                vertices.Add(new Vector3(Mathf.Cos(a1) * radius, 0, Mathf.Sin(a1) * radius));
                vertices.Add(new Vector3(Mathf.Cos(a0) * radius, 0, Mathf.Sin(a0) * radius));
                triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
            }
            var mesh = new Mesh { name = label };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            item.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        string ZoneAt(Vector3 position)
        {
            if (position.x > 2.5f) return "Jardin";
            if (position.x < -2.5f) return "Patio del templo";
            return "Sala de practica";
        }

        // The sheet the player is looking at, close enough to read and write on.
        Station FindTarget()
        {
            if (desktopCamera == null) return null;
            Vector3 eye = desktopCamera.transform.position;
            Vector3 forward = desktopCamera.transform.forward;
            Station best = null;
            float bestScore = float.MinValue;
            foreach (var candidate in stations)
            {
                if (candidate == examStation || candidate.hidden) continue; // the exam sheet is reached by ringing the bell
                Vector3 toPaper = candidate.paper - eye;
                float distance = toPaper.magnitude;
                if (distance > 2.4f || distance < .05f) continue;
                if (Vector3.Dot(candidate.Normal, toPaper) >= 0) continue; // seen from behind
                float look = Vector3.Dot(forward, toPaper / distance);
                if (look < .6f) continue;
                float score = look - distance * .1f;
                if (score > bestScore) { bestScore = score; best = candidate; }
            }
            return best;
        }

        void SetTarget(Station target)
        {
            if (target == targeted) return;
            if (targeted != null) targeted.sheetLabel.color = LabelColor;
            targeted = target;
            if (targeted != null) targeted.sheetLabel.color = TargetColor;
        }

        static int BestScore(KanjiData kanji) => PlayerPrefs.GetInt("KanjiBrush.best." + kanji.Id, -1);

        static int CompletedCount()
        {
            int count = 0;
            foreach (var kanji in KanjiLibrary.All) if (BestScore(kanji) >= StrokeReview.PassScore) count++;
            return count;
        }

        // Maps kanji box coordinates (0..1) to pixels of a texture that covers the whole paper.
        Mapping PaperMapping(int size)
        {
            float sx = KanjiBox / paperSize.x, sy = KanjiBox / paperSize.y;
            float n = size - 1;
            return new Mapping((.5f - .5f * sx) * n, (.5f - .5f * sy) * n, sx * n, sy * n);
        }

        // The sheet shows the model kanji; once the player passes it, it shows the
        // player's own brushwork with a red seal.
        void DrawSheet(Station target)
        {
            if (target == examStation)
            {
                // A blank sheet: the exam is written from memory.
                target.sheetTexture.SetPixels32(sheetBase);
                target.sheetTexture.Apply(false);
                target.sheetLabel.text = "Examen del sensei";
                return;
            }
            if (DrawEmaSheet(target)) return;
            var kanji = target.Current;
            int best = BestScore(kanji);
            target.sheetTexture.SetPixels32(SheetPixels(kanji, false));
            target.sheetTexture.Apply(false);
            string text = kanji.Reading + " - " + kanji.Meaning;
            if (best >= 0) text += "\nMejor: " + best + (best >= StrokeReview.PassScore ? " (completado)" : "");
            target.sheetLabel.text = text;
            albumDirty = true;
        }

        // What a sheet shows: the player's approved brushwork with a red seal, or the model.
        // faded: a pale model, for kanji still missing in the album.
        Color32[] SheetPixels(KanjiData kanji, bool faded)
        {
            int best = BestScore(kanji);
            Color32[] buffer;
            if (artByKanji.TryGetValue(kanji.Id, out var art)) buffer = (Color32[])art.Clone();
            else
            {
                buffer = (Color32[])sheetBase.Clone();
                var mapping = PaperMapping(SheetResolution);
                for (int i = 0; i < kanji.Strokes.Length; i++)
                    DrawBrushStroke(buffer, SheetResolution, kanji.Strokes[i], kanji.Ends[i], mapping, brushSizes[kanji.Brush],
                        faded ? new Color32(214, 206, 190, 255) : new Color32(25, 22, 20, 255), 0, 1);
            }
            if (best >= StrokeReview.PassScore)
            {
                var seal = new Vector2(SheetResolution * .9f, SheetResolution * .12f);
                StampDisc(buffer, SheetResolution, seal, 15, 18, new Color32(190, 35, 25, 255));
                StampDisc(buffer, SheetResolution, seal, 10, 12, PaperTone);
                StampDisc(buffer, SheetResolution, seal, 5, 6, new Color32(190, 35, 25, 255));
            }
            return buffer;
        }

        // A small picture of the model kanji for the on-screen panels.
        Texture2D ModelTexture(KanjiData kanji)
        {
            if (modelTextures.TryGetValue(kanji.Id, out var texture)) return texture;
            const int size = 128;
            var buffer = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    buffer[y * size + x] = WashiPixel(x * 2, y * 2, 0, 0, false);
            var mapping = new Mapping(size * .1f, size * .1f, size * .8f, size * .8f);
            for (int i = 0; i < kanji.Strokes.Length; i++)
                DrawBrushStroke(buffer, size, kanji.Strokes[i], kanji.Ends[i], mapping, brushSizes[kanji.Brush], new Color32(25, 22, 20, 255), 0, 1);
            texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(buffer);
            texture.Apply(false);
            modelTextures[kanji.Id] = texture;
            return texture;
        }

        // Shrinks the painted paper down to sheet size.
        Color32[] CaptureArt()
        {
            int n = SheetResolution, f = Resolution / SheetResolution;
            var art = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int r = 0, g = 0, b = 0;
                    for (int dy = 0; dy < f; dy++)
                        for (int dx = 0; dx < f; dx++)
                        {
                            var c = pixels[(y * f + dy) * Resolution + x * f + dx];
                            r += c.r; g += c.g; b += c.b;
                        }
                    int count = f * f;
                    art[y * n + x] = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), sheetBase[y * n + x].a);
                }
            return art;
        }

        // Maps kanji box coordinates (0..1) to texture pixels.
        readonly struct Mapping
        {
            public readonly float ox, oy, sx, sy;
            public Mapping(float ox, float oy, float sx, float sy) { this.ox = ox; this.oy = oy; this.sx = sx; this.sy = sy; }
            public Vector2 ToPixel(Vector2 p) => new Vector2(ox + p.x * sx, oy + p.y * sy);
        }

        static void StampDisc(Color32[] buffer, int size, Vector2 center, float rx, float ry, Color32 color)
        {
            rx = Mathf.Max(.5f, rx);
            ry = Mathf.Max(.5f, ry);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(center.x - rx)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(center.x + rx));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(center.y - ry)), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(center.y + ry));
            for (int y = y0; y <= y1; y++)
            {
                float dy = (y - center.y) / ry;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x - center.x) / rx;
                    if (dx * dx + dy * dy > 1) continue;
                    int index = y * size + x;
                    if (color.a >= buffer[index].a) buffer[index] = color;
                }
            }
        }

        // Draws the part of a stroke between fractions from..to with the thickness the real
        // brush would have: firm entry, steady body and the stroke's ending (tome/harai/hane).
        void DrawBrushStroke(Color32[] buffer, int size, Vector2[] line, StrokeEnd end, Mapping mapping, int brushSize, Color32 color, float from, float to)
        {
            float length = StrokeMath.Length(line);
            float span = length * (to - from) * Mathf.Max(mapping.sx, mapping.sy);
            int steps = Mathf.Max(1, Mathf.CeilToInt(span / 1.2f));
            // Ink texture pixels to kanji box units, so every texture shows the same width.
            float unitsPerInkPixel = paperSize.x / Resolution / KanjiBox;
            for (int i = 0; i <= steps; i++)
            {
                float t = Mathf.Lerp(from, to, i / (float)steps);
                float r = ShodoDynamics.Radius(brushSize, StrokeStyle.Pressure(end, t)) * unitsPerInkPixel;
                StampDisc(buffer, size, mapping.ToPixel(StrokeMath.Sample(line, t)), r * mapping.sx, r * mapping.sx, color);
            }
        }
    }
}
