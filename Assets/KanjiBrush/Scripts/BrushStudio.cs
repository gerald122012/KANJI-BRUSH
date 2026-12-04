using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace KanjiBrush
{
    // Both desktop input and the XR brush write through the same paper coordinates.
    public sealed partial class BrushStudio : MonoBehaviour
    {
        public bool virtualReality;
        public GameObject xrRigPrefab;
        const int Resolution = 1024;
        const int OverlayResolution = 512;
        // Size in meters of the square where the model kanji is drawn on the paper.
        const float KanjiBox = .44f;
        static readonly Color32 GuideColor = new Color32(40, 40, 40, 60);
        static readonly Color32 StartColor = new Color32(190, 40, 30, 170);
        static readonly Color32 DemoColor = new Color32(185, 30, 20, 225);
        Vector3 paperCenter = new Vector3(0, .815f, .65f);
        // Orientation of the current paper: lying on a table or stuck upright on an object.
        Quaternion paperRotation = Quaternion.Euler(90, 0, 0);
        Vector3 PaperRight => paperRotation * Vector3.right;
        Vector3 PaperUp => paperRotation * Vector3.up;
        Vector3 PaperNormal => paperRotation * Vector3.back;
        // Brush frame: its local up is the paper normal (on a table, the identity).
        Quaternion BrushFrame => Quaternion.LookRotation(PaperUp, PaperNormal);
        readonly Vector2 paperSize = new Vector2(.65f, .55f);
        Texture2D ink;
        Color32[] pixels;
        Texture2D overlay;
        Color32[] overlayPixels;
        Transform paperQuad, overlayQuad;
        Transform brush;
        Camera desktopCamera;
        XRGrabInteractable grab;
        Vector2? previous;
        int radius = 24;
        int brushPreset = 1;
        readonly int[] brushSizes = { 12, 24, 40 };
        readonly string[] brushNames = { "Fino", "Mediano", "Grueso" };
        readonly List<Color32[]> undoHistory = new List<Color32[]>();
        const int UndoLimit = 12;
        bool showGuide = true;
        bool practicing;
        CharacterController walker;
        Transform player;
        float lookPitch = 12;
        float[] paperGrain;
        float contactPressure;
        float lastPressure;
        Vector3[] restingBristles;
        Vector3[] bentBristles;
        Vector2 tuftAxis = new Vector2(.77f, .64f);
        Vector2 previousAxis;
        float nibTilt = .25f;
        Transform bristles;
        Mesh bristleMesh;
        float lastRadius = 5;
        float zoom = 1;
        float panelWidth;
        Vector2 panelScroll;
        int strokeNumber;
        Vector2 strokeDirection = Vector2.right;
        float nextButtonTime;
        readonly List<Material> materials = new List<Material>();
        readonly List<Mesh> meshes = new List<Mesh>();

        readonly List<Station> stations = new List<Station>();
        Station station;
        readonly List<Vector2[]> playerStrokes = new List<Vector2[]>();
        readonly List<Vector2> currentStroke = new List<Vector2>();
        readonly List<float> playerEndPressure = new List<float>();
        float strokeEndPressure;
        float demoPressure;
        Station targeted;
        ReviewResult review;
        bool demoPlaying;
        int demoStroke;
        float demoT, demoPause, demoLinger;
        bool waitForRelease;
        TextMesh vrInfo;
        // Ink left in the brush (1 = just dipped in the suzuri). When it runs low the strokes
        // come out dry and streaked (kasure), like real calligraphy.
        float inkLoad = 1;
        const float InkUse = 2.1e-5f;
        float Dryness => virtualReality ? 0 : Mathf.Clamp01((.38f - inkLoad) / .38f);

        KanjiData Current => station.Current;

        void Start()
        {
            virtualReality = virtualReality && xrRigPrefab != null;
            BuildRoom();
            BuildSound();
            if (virtualReality)
            {
                // Post-processing stays off in VR to keep the frame rate up.
                Instantiate(xrRigPrefab, Vector3.zero, Quaternion.identity);
            }
            else
            {
                var cameraObject = new GameObject("Desktop Camera", typeof(Camera), typeof(AudioListener));
                desktopCamera = cameraObject.GetComponent<Camera>();
                desktopCamera.tag = "MainCamera";
                cameraObject.transform.position = paperCenter + new Vector3(0, 1.1f, -.16f);
                cameraObject.transform.LookAt(paperCenter);
                desktopCamera.nearClipPlane = .01f;
                desktopCamera.orthographic = true;
                desktopCamera.clearFlags = CameraClearFlags.SolidColor;
                var playerObject = new GameObject("Desktop Player");
                player = playerObject.transform;
                player.position = new Vector3(0, 0, -.85f);
                walker = playerObject.AddComponent<CharacterController>();
                walker.height = 1.7f;
                walker.radius = .18f;
                walker.center = new Vector3(0, .85f, 0);
                walker.stepOffset = .2f;
                walker.skinWidth = .02f;
                cameraObject.transform.SetParent(player);
                BuildPostProcessing(desktopCamera);
                SetPractice(false);
                UpdateCamera();
            }
            // After the player, camera and post-processing exist: settings and the title screen.
            LoadSettings();
        }

        Material MakeMaterial(Color color, bool unlit = false)
        {
            var shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            var material = new Material(shader);
            material.color = color;
            materials.Add(material);
            return material;
        }

        GameObject Box(string label, Vector3 position, Vector3 size, Material material)
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = label;
            item.transform.SetParent(transform);
            item.transform.position = position;
            item.transform.localScale = size;
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item;
        }

        void BuildRoom()
        {
            BuildTextures();
            BuildAtmosphere();
            BuildWorld();
            station = stations[0];
            // In VR everything is practiced at the room's table: SIGUIENTE goes through every kanji.
            if (virtualReality) station.kanji = KanjiLibrary.All;

            ink = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false);
            ink.wrapMode = TextureWrapMode.Clamp;
            pixels = new Color32[Resolution * Resolution];
            paperGrain = new float[pixels.Length];
            for (int y = 0; y < Resolution; y++)
                for (int x = 0; x < Resolution; x++)
                    paperGrain[y * Resolution + x] = Mathf.PerlinNoise(x * .42f, y * .42f);
            // Transparent so the washi's torn edges show.
            var paperMaterial = SpriteMaterial(ink, Color.white);
            // A quad's texture coordinates match local X/Y; rotate it to lie on the table.
            var paper = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paper.name = "Paintable paper";
            paperQuad = paper.transform;
            paperQuad.SetParent(transform);
            paperQuad.rotation = Quaternion.Euler(90, 0, 0);
            paperQuad.localScale = new Vector3(paperSize.x, paperSize.y, 1);
            paper.GetComponent<Renderer>().sharedMaterial = paperMaterial;
            Destroy(paper.GetComponent<Collider>());

            // Guide, example strokes and review colors live on a transparent layer over the ink,
            // so they never mix with what the player painted.
            overlay = new Texture2D(OverlayResolution, OverlayResolution, TextureFormat.RGBA32, false);
            overlay.wrapMode = TextureWrapMode.Clamp;
            overlayPixels = new Color32[OverlayResolution * OverlayResolution];
            var overlayMaterial = new Material(Shader.Find("Sprites/Default"));
            overlayMaterial.mainTexture = overlay;
            materials.Add(overlayMaterial);
            var guideLayer = GameObject.CreatePrimitive(PrimitiveType.Quad);
            guideLayer.name = "Guide layer";
            overlayQuad = guideLayer.transform;
            overlayQuad.SetParent(transform);
            overlayQuad.rotation = Quaternion.Euler(90, 0, 0);
            overlayQuad.localScale = new Vector3(paperSize.x, paperSize.y, 1);
            guideLayer.GetComponent<Renderer>().sharedMaterial = overlayMaterial;
            Destroy(guideLayer.GetComponent<Collider>());

            var brushObject = new GameObject("Grabbable brush");
            brush = brushObject.transform;
            brush.SetParent(transform);
            BuildShodoBrush();
            var body = brushObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            grab = brushObject.AddComponent<XRGrabInteractable>();
            grab.throwOnDetach = false;
            if (!virtualReality) { grab.enabled = false; }

            if (virtualReality)
            {
                Label("KANJI BRUSH", new Vector3(0, 1.8f, 1.3f), .07f, Color.white);
                vrInfo = Label("", new Vector3(.3f, 1.3f, 1.2f), .028f, Color.black).GetComponent<TextMesh>();
            }
            Box("Clear button", new Vector3(.48f, .84f, .85f), new Vector3(.19f, .035f, .13f), wall);
            Box("Next button", new Vector3(.7f, .84f, .85f), new Vector3(.19f, .035f, .13f), wall);
            var clearText = Label("BORRAR", new Vector3(.48f, .863f, .85f), .023f, Color.black);
            clearText.rotation = Quaternion.Euler(90, 0, 0);
            var nextText = Label("SIGUIENTE", new Vector3(.7f, .863f, .85f), .021f, Color.black);
            nextText.rotation = Quaternion.Euler(90, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                Vector3 position = new Vector3(-.55f + i * .25f, .84f, .28f);
                Box(brushNames[i] + " brush selector", position, new Vector3(.21f, .035f, .12f), wall);
                Label(brushNames[i], position + Vector3.up * .023f, .023f, Color.black).rotation = Quaternion.Euler(90, 0, 0);
            }
            Box("Undo button", new Vector3(.48f, .84f, .28f), new Vector3(.24f, .035f, .12f), wall);
            Label("DESHACER", new Vector3(.48f, .863f, .28f), .023f, Color.black).rotation = Quaternion.Euler(90, 0, 0);
            SetStation(station);
            LoadArt();
            ApplyCompletedReactions();
        }

        Transform Label(string value, Vector3 position, float size, Color color)
        {
            var label = new GameObject(string.IsNullOrEmpty(value) ? "Label" : value, typeof(TextMesh));
            label.transform.SetParent(transform);
            label.transform.position = position;
            var text = label.GetComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.text = value;
            text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 64;
            text.characterSize = size * .12f;
            text.color = color;
            return label.transform;
        }

        // Moves the shared paper and brush to a station's table and starts a fresh sheet.
        void SetStation(Station target)
        {
            EndStroke();
            StopDemo();
            if (station != null && station.sheetRenderer != null) station.sheetRenderer.enabled = true;
            station = target;
            PlacePaper();
            // The paintable paper covers the object's sheet while this station is active.
            if (target.sheetRenderer != null) target.sheetRenderer.enabled = false;
            brushPreset = Current.Brush;
            radius = brushSizes[brushPreset];
            ResetBrush();
            ClearPaper();
        }

        // Puts the paintable paper and its guide layer on the current station's sheet.
        void PlacePaper()
        {
            paperCenter = station.paper;
            paperRotation = station.rotation;
            paperQuad.SetPositionAndRotation(paperCenter + PaperNormal * .001f, paperRotation);
            overlayQuad.SetPositionAndRotation(paperCenter + PaperNormal * .002f, paperRotation);
        }

        void ResetBrush()
        {
            brush.position = paperCenter + station.brushRest;
            brush.rotation = virtualReality ? Quaternion.identity : BrushFrame;
        }

        void SelectBrush(int index)
        {
            EndStroke();
            brushPreset = Mathf.Clamp(index, 0, 2);
            radius = brushSizes[brushPreset];
            RebuildOverlay();
        }

        void RefreshInk()
        {
            if (ink == null || pixels == null) return;
            ink.SetPixels32(pixels);
            ink.Apply(false);
        }

        Mapping OverlayMapping() => PaperMapping(OverlayResolution);

        Vector2 ToKanji(Vector2 uv) =>
            new Vector2((uv.x - .5f) * paperSize.x / KanjiBox + .5f, (uv.y - .5f) * paperSize.y / KanjiBox + .5f);

        Vector3 KanjiToWorld(Vector2 p) =>
            paperCenter + PaperRight * ((p.x - .5f) * KanjiBox) + PaperUp * ((p.y - .5f) * KanjiBox);

        // Redraws the transparent layer: faint model with red start points, or review colors.
        void RebuildOverlay()
        {
            if (overlay == null || station == null) return;
            for (int i = 0; i < overlayPixels.Length; i++) overlayPixels[i] = default;
            var mapping = OverlayMapping();
            var strokes = Current.Strokes;
            for (int i = 0; i < strokes.Length; i++)
            {
                Color32 color;
                if (review != null)
                {
                    float s = review.StrokeScores[i];
                    color = s >= .75f ? new Color32(40, 150, 60, 150) : s >= .5f ? new Color32(225, 150, 30, 150) : new Color32(205, 40, 30, 150);
                }
                else if (showGuide && !examActive) color = GuideColor;
                else continue;
                DrawBrushStroke(overlayPixels, OverlayResolution, strokes[i], Current.Ends[i], mapping, radius, color, 0, 1);
            }
            if (showGuide && !examActive && review == null)
                foreach (var stroke in strokes)
                {
                    Vector2 start = mapping.ToPixel(stroke[0]);
                    StampDisc(overlayPixels, OverlayResolution, start, .016f * mapping.sx, .016f * mapping.sx, StartColor);
                }
            overlay.SetPixels32(overlayPixels);
            overlay.Apply(false);
        }

        // The example: strokes are drawn one by one, in order, with the brush following them.
        void StartDemo()
        {
            if (station == null || (examActive && !koiDemo)) return;
            EndStroke();
            demoPlaying = true;
            demoStroke = 0;
            demoT = 0;
            demoPause = .4f;
            demoLinger = 0;
            if (review != null) review = null;
            RebuildOverlay();
        }

        void StopDemo()
        {
            if (!demoPlaying && demoLinger <= 0) return;
            demoPlaying = false;
            demoLinger = 0;
            RebuildOverlay();
        }

        void UpdateDemo()
        {
            if (!demoPlaying)
            {
                if (demoLinger > 0)
                {
                    demoLinger -= Time.deltaTime;
                    if (demoLinger <= 0) RebuildOverlay();
                }
                return;
            }
            if (demoPause > 0) { demoPause -= Time.deltaTime; demoPressure = 0; return; }
            var line = Current.Strokes[demoStroke];
            var end = Current.Ends[demoStroke];
            float length = Mathf.Max(.05f, StrokeMath.Length(line));
            // Slower near the ending so the thinning (or the stop) can be seen.
            float speed = demoT > .7f ? .3f : .5f;
            float next = Mathf.Min(1, demoT + Time.deltaTime * speed / length);
            DrawBrushStroke(overlayPixels, OverlayResolution, line, end, OverlayMapping(), radius, DemoColor, demoT, next);
            demoPressure = StrokeStyle.Pressure(end, next);
            overlay.SetPixels32(overlayPixels);
            overlay.Apply(false);
            demoT = next;
            if (demoT >= 1)
            {
                demoStroke++;
                demoT = 0;
                demoPause = .35f;
                if (demoStroke >= Current.Strokes.Length)
                {
                    demoPlaying = false;
                    demoLinger = 1.5f;
                }
            }
        }

        Vector3 DemoBrushPoint()
        {
            var strokes = Current.Strokes;
            int index = Mathf.Min(demoStroke, strokes.Length - 1);
            return KanjiToWorld(StrokeMath.Sample(strokes[index], demoT));
        }

        void RequestReview()
        {
            EndStroke();
            if (playerStrokes.Count > 0) Evaluate();
        }

        void Evaluate()
        {
            demoPlaying = false;
            demoLinger = 0;
            int previousBest = BestScore(Current);
            bool firstTime = previousBest < StrokeReview.PassScore;
            // In VR the brush always leaves the paper lightly, so endings are only checked on desktop.
            review = virtualReality
                ? StrokeReview.Evaluate(Current.Strokes, playerStrokes)
                : StrokeReview.Evaluate(Current.Strokes, playerStrokes, Current.Ends, playerEndPressure);
            bool changed = false;
            if (review.Passed && review.Score >= previousBest)
            {
                // The object's sheet now shows the player's own kanji.
                artByKanji[Current.Id] = CaptureArt();
                SaveArt(Current.Id, artByKanji[Current.Id]);
                changed = true;
            }
            if (review.Score > previousBest)
            {
                PlayerPrefs.SetInt("KanjiBrush.best." + Current.Id, review.Score);
                PlayerPrefs.Save();
                changed = true;
            }
            if (changed)
                foreach (var target in stations)
                    if (target == station || target.Current == Current) DrawSheet(target);
            if (review.Passed) Celebrate();
            if (review.Passed && firstTime) QueueReaction(Current.Id);
            ExamEvaluated();
            RebuildOverlay();
            UpdateInfo();
        }

        void UpdateInfo()
        {
            if (vrInfo == null || station == null) return;
            string text = Current.Reading + " - " + Current.Meaning + "\nTrazos: " + playerStrokes.Count + "/" + Current.Strokes.Length;
            if (review != null) text += "\nPuntuacion: " + review.Score + " (" + review.Stars + " de 3)\n" + review.Notes[0];
            vrInfo.text = text;
        }

        public void UndoLastStroke()
        {
            EndStroke();
            if (undoHistory.Count == 0) return;
            int last = undoHistory.Count - 1;
            pixels = undoHistory[last];
            undoHistory.RemoveAt(last);
            if (playerStrokes.Count > 0) playerStrokes.RemoveAt(playerStrokes.Count - 1);
            if (playerEndPressure.Count > 0) playerEndPressure.RemoveAt(playerEndPressure.Count - 1);
            review = null;
            RefreshInk();
            RebuildOverlay();
            UpdateInfo();
        }

        public void ClearPaper()
        {
            if (pixels == null) return;
            System.Array.Copy(paperBase, pixels, pixels.Length);
            currentStroke.Clear();
            EndStroke();
            undoHistory.Clear();
            playerStrokes.Clear();
            playerEndPressure.Clear();
            review = null;
            RefreshInk();
            RebuildOverlay();
            UpdateInfo();
        }

        void SetPractice(bool active)
        {
            EndStroke();
            StopDemo();
            practicing = active;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            desktopCamera.orthographic = active;
            // While writing, a far near plane keeps posts or branches from covering the paper.
            desktopCamera.nearClipPlane = active ? .6f : .01f;
            brush.gameObject.SetActive(active);
            if (vignette != null) vignette.intensity.Override(active ? .16f : .3f);
            if (active)
            {
                SetTarget(null);
                desktopCamera.transform.position = paperCenter + PaperNormal * 1.1f - PaperUp * .16f;
                desktopCamera.transform.LookAt(paperCenter, PaperUp);
                if (playerStrokes.Count == 0 && !examActive) StartDemo();
                inkLoad = 1;
            }
            else
            {
                desktopCamera.transform.localPosition = new Vector3(0, 1.6f, 0);
                desktopCamera.transform.localRotation = Quaternion.Euler(lookPitch, 0, 0);
                ResetBrush();
                if (examActive)
                {
                    if (!examFinished) ShowBellMessage("Examen cancelado. Toca la campana cuando quieras intentarlo de nuevo.");
                    EndExam();
                }
                PlayPendingReactions();
            }
        }

        void EnterStation(Station target)
        {
            if (!CanWrite(target)) return;
            if (target != station) SetStation(target);
            SetPractice(true);
        }

        void Walk()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (mouse.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Cursor.lockState != CursorLockMode.Locked) return;
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            player.Rotate(0, look.x, 0);
            lookPitch = Mathf.Clamp(lookPitch - look.y, -80, 80);
            desktopCamera.transform.localRotation = Quaternion.Euler(lookPitch, 0, 0);
            Vector2 axes = new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
            axes = Vector2.ClampMagnitude(axes, 1);
            Vector3 direction = player.right * axes.x + player.forward * axes.y;
            float speed = keyboard.leftShiftKey.isPressed ? 2.4f : 1.5f;
            walker.Move((direction * speed + Vector3.down * 2) * Time.deltaTime);
        }

        void Update()
        {
            if (ink == null) return;
            UpdateDemo();
            var keyboard = Keyboard.current;
            if (!virtualReality)
            {
                if (titleOpen || pauseOpen)
                {
                    // Menus are modal: Esc goes back in the pause menu.
                    if (pauseOpen && keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                    {
                        if (optionsOpen) { optionsOpen = false; SaveSettings(); }
                        else ClosePause();
                    }
                    if (titleOpen) UpdateTitle();
                    UpdateCamera();
                    return;
                }
                if (keyboard != null)
                {
                    if (albumOpen || diplomaOpen || dialogOpen)
                    {
                        if (albumOpen && (keyboard.bKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)) albumOpen = false;
                        else if (diplomaOpen && keyboard.escapeKey.wasPressedThisFrame) diplomaOpen = false;
                        else if (dialogOpen && keyboard.escapeKey.wasPressedThisFrame) dialogOpen = false;
                        else if (dialogOpen && keyboard.eKey.wasPressedThisFrame) AdvanceDialog();
                        UpdateCamera();
                        return;
                    }
                    if (practicing && (keyboard.escapeKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)) SetPractice(false);
                    else if (!practicing && keyboard.eKey.wasPressedThisFrame && targeted != null) EnterStation(targeted);
                    else if (!practicing && keyboard.eKey.wasPressedThisFrame && targetedThing != null) targetedThing.use();
                    else if (!practicing && keyboard.bKey.wasPressedThisFrame) OpenAlbum();
                    else if (!practicing && keyboard.tKey.wasPressedThisFrame && NightUnlocked) SetNight(nightTarget < .5f);
                    else if (!practicing && keyboard.lKey.wasPressedThisFrame && rainUnlocked) SetRain(!raining);
                    else if (!practicing && keyboard.escapeKey.wasPressedThisFrame) OpenPause();
                    if (practicing && keyboard.fKey.wasPressedThisFrame) DipBrush();
                }
                if (!practicing)
                {
                    SetTarget(FindTarget());
                    targetedThing = targeted == null ? FindInteractable() : null;
                }
                UpdateCamera();
                if (!practicing) { Walk(); return; }
                DesktopPaint();
            }
            else XRPaint();
            if (keyboard != null)
            {
                if (keyboard.cKey.wasPressedThisFrame) ClearPaper();
                if (keyboard.nKey.wasPressedThisFrame) NextReference();
                if (keyboard.vKey.wasPressedThisFrame) { if (examActive) UseKoiBlessing(); else StartDemo(); }
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) RequestReview();
                if (keyboard.digit1Key.wasPressedThisFrame) SelectBrush(0);
                if (keyboard.digit2Key.wasPressedThisFrame) SelectBrush(1);
                if (keyboard.digit3Key.wasPressedThisFrame) SelectBrush(2);
                if (keyboard.zKey.wasPressedThisFrame && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)) UndoLastStroke();
            }
        }

        void NextReference()
        {
            if (station.kanji.Length < 2 || examActive) return;
            int next = NextWritableIndex(station);
            if (next == station.index) return;
            station.index = next;
            DrawSheet(station);
            brushPreset = Current.Brush;
            radius = brushSizes[brushPreset];
            ClearPaper();
            StartDemo();
        }

        void UpdateCamera()
        {
            panelWidth = Mathf.Clamp(Screen.width * .23f, 190, 290);
            if (!practicing)
            {
                desktopCamera.rect = new Rect(0, 0, 1, 1);
                desktopCamera.fieldOfView = 65;
                desktopCamera.backgroundColor = RenderSettings.fogColor;
                return;
            }
            desktopCamera.backgroundColor = new Color(.17f, .20f, .18f);
            float left = Mathf.Min(.36f, (panelWidth + 20) / Mathf.Max(1, Screen.width));
            desktopCamera.rect = new Rect(left, 0, 1 - left, 1);
            float aspect = Mathf.Max(.1f, Screen.width * (1 - left) / Mathf.Max(1, Screen.height));
            desktopCamera.orthographicSize = Mathf.Max(.34f, .40f / aspect) / zoom;
        }

        void DesktopPaint()
        {
            var mouse = Mouse.current;
            if (mouse == null || desktopCamera == null) return;
            Vector2 screen = mouse.position.ReadValue();
            if (demoPlaying)
            {
                // A click inside the paper skips the example.
                if (mouse.leftButton.wasPressedThisFrame && desktopCamera.pixelRect.Contains(screen)) { StopDemo(); waitForRelease = true; }
                else
                {
                    brush.rotation = BrushFrame * Quaternion.Euler(-8, 0, -16);
                    brush.position = DemoBrushPoint() - brush.TransformVector(Vector3.down * .18f) + PaperNormal * (demoPause > 0 ? .018f : 0);
                    DeformBristles(demoPause > 0 ? 0 : demoPressure);
                    return;
                }
            }
            if (waitForRelease)
            {
                if (mouse.leftButton.isPressed) return;
                waitForRelease = false;
            }
            if (!desktopCamera.pixelRect.Contains(screen)) { EndStroke(); return; }

            var ray = desktopCamera.ScreenPointToRay(screen);
            var plane = new Plane(PaperNormal, paperCenter);
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 point = ray.GetPoint(distance);
                bool inside = ToPaper(point, out Vector2 uv);
                bool down = mouse.leftButton.isPressed;
                bool tapering = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
                bool lifting = Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
                if (inside && down)
                {
                    if (!previous.HasValue) contactPressure = tapering || lifting ? .008f : 1f;
                    float target = lifting ? 0 : tapering ? .008f : 1f;
                    contactPressure = ShodoDynamics.Pressure(contactPressure, target, Time.deltaTime, lifting ? 4.5f : tapering ? 1.7f : 2.6f);
                }
                else contactPressure = 0;
                if (inside)
                {
                    if (Keyboard.current != null)
                    {
                        float turn = (Keyboard.current.rKey.isPressed ? 1 : 0) - (Keyboard.current.qKey.isPressed ? 1 : 0);
                        float angle = turn * Time.deltaTime * 90 * Mathf.Deg2Rad;
                        tuftAxis = new Vector2(tuftAxis.x * Mathf.Cos(angle) - tuftAxis.y * Mathf.Sin(angle), tuftAxis.x * Mathf.Sin(angle) + tuftAxis.y * Mathf.Cos(angle));
                    }
                    nibTilt = .3f;
                    brush.rotation = BrushFrame * Quaternion.Euler(-8, 0, -16);
                    brush.position = point - brush.TransformVector(Vector3.down * .18f) + PaperNormal * (down ? 0 : .018f);
                    DeformBristles(down ? contactPressure : 0);
                }
                if (inside && down) { Paint(uv, contactPressure); return; }
            }
            EndStroke();
        }

        void EndStroke()
        {
            // Never invent a tail beyond the player's final contact position.
            bool finished = previous.HasValue && currentStroke.Count > 0;
            if (previous.HasValue) strokeNumber++;
            if (finished)
            {
                if (currentStroke.Count == 1) currentStroke.Add(currentStroke[0]);
                playerStrokes.Add(currentStroke.ToArray());
                playerEndPressure.Add(strokeEndPressure);
            }
            currentStroke.Clear();
            previous = null;
            lastRadius = .45f;
            contactPressure = 0;
            lastPressure = 0;
            if (bristles != null) DeformBristles(0);
            if (!finished || station == null) return;
            // The review runs by itself once the kanji has all its strokes.
            if (playerStrokes.Count == Current.Strokes.Length) Evaluate();
            else UpdateInfo();
        }

        void DeformBristles(float pressure)
        {
            if (restingBristles == null) return;
            // Fan and bend the tuft while keeping its endpoint at the paper contact.
            float worldWidth = ShodoDynamics.Radius(radius, pressure) / Resolution * paperSize.x;
            float fan = Mathf.Lerp(.75f, Mathf.Clamp(worldWidth / .011f, .75f, 5.5f), pressure);
            Vector3 localSide = brush.InverseTransformDirection(PaperRight * tuftAxis.x + PaperUp * tuftAxis.y);
            for (int i = 0; i < restingBristles.Length; i++)
            {
                Vector3 v = restingBristles[i];
                float t = Mathf.Clamp01(-v.y / .08f);
                float spread = Mathf.Sin(t * Mathf.PI);
                v.x *= 1 + (fan - 1) * spread;
                v.z *= 1 + (fan - 1) * spread * .65f;
                v += localSide * (pressure * .012f * spread);
                bentBristles[i] = v;
            }
            bristleMesh.vertices = bentBristles;
            bristleMesh.RecalculateNormals();
            bristleMesh.RecalculateBounds();
        }

        void XRPaint()
        {
            Vector3 tip = brush.TransformPoint(new Vector3(0, -.18f, 0));
            float height = Vector3.Dot(tip - paperCenter, PaperNormal);
            if (grab.isSelected && Mathf.Abs(height) < .018f && ToPaper(tip, out Vector2 uv))
            {
                if (demoPlaying) StopDemo();
                float target = Mathf.InverseLerp(.018f, -.012f, height);
                contactPressure = ShodoDynamics.Pressure(contactPressure, target, Time.deltaTime, 8);
                Vector3 projected = Vector3.ProjectOnPlane(brush.up, PaperNormal);
                nibTilt = Mathf.Clamp01(projected.magnitude);
                if (projected.sqrMagnitude > .001f) tuftAxis = new Vector2(Vector3.Dot(projected, PaperRight), Vector3.Dot(projected, PaperUp)).normalized;
                DeformBristles(contactPressure);
                Paint(uv, contactPressure);
                return;
            }
            EndStroke();
            if (!grab.isSelected || Time.time < nextButtonTime) return;
            for (int i = 0; i < 3; i++)
            {
                if (Vector3.Distance(tip, new Vector3(-.55f + i * .25f, .86f, .28f)) < .08f)
                { SelectBrush(i); nextButtonTime = Time.time + 1; return; }
            }
            if (Vector3.Distance(tip, new Vector3(.48f, .86f, .28f)) < .08f)
            { UndoLastStroke(); nextButtonTime = Time.time + 1; return; }
            if (Vector3.Distance(tip, new Vector3(.48f, .86f, .85f)) < .075f)
            { ClearPaper(); nextButtonTime = Time.time + 1; }
            else if (Vector3.Distance(tip, new Vector3(.7f, .86f, .85f)) < .075f)
            { NextReference(); nextButtonTime = Time.time + 1; }
        }

        bool ToPaper(Vector3 world, out Vector2 uv)
        {
            Vector3 offset = world - paperCenter;
            uv = new Vector2(Vector3.Dot(offset, PaperRight) / paperSize.x + .5f, Vector3.Dot(offset, PaperUp) / paperSize.y + .5f);
            return uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
        }

        void Paint(Vector2 uv, float pressure)
        {
            Vector2 end = uv * (Resolution - 1);
            Vector2 start = previous ?? end;
            float travel = Vector2.Distance(start, end);
            float width = ShodoDynamics.Radius(radius, pressure);
            bool fresh = !previous.HasValue;
            strokeEndPressure = pressure;
            // The master brush (first ema wish) holds twice as much ink.
            if (!virtualReality) inkLoad = Mathf.Max(0, inkLoad - travel * width * InkUse * (masterBrush ? .5f : 1));
            brushActivity = Mathf.Max(brushActivity, Mathf.Clamp01(travel / 5) * (.35f + .65f * pressure));
            if (fresh)
            {
                if (undoHistory.Count == UndoLimit) undoHistory.RemoveAt(0);
                undoHistory.Add((Color32[])pixels.Clone());
                currentStroke.Clear();
                if (review != null) { review = null; RebuildOverlay(); }
            }
            if (!fresh && travel < .2f && width <= lastRadius + .3f) return;
            currentStroke.Add(ToKanji(uv));
            if (travel > .1f)
            {
                strokeDirection = (end - start).normalized;
                // A tuft follows the drag with lag instead of instantly becoming a round marker.
                float follow = 1 - Mathf.Exp(-travel / 70);
                Vector2 desired = new Vector2(-strokeDirection.y, strokeDirection.x);
                if (Vector2.Dot(desired, tuftAxis) < 0) desired = -desired;
                tuftAxis = Vector2.Lerp(tuftAxis, desired, follow * .22f).normalized;
            }
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / Mathf.Max(.65f, Mathf.Min(fresh ? width : lastRadius, width) * .22f)));
            Vector2 oldAxis = fresh ? tuftAxis : previousAxis;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Stamp(Vector2.Lerp(start, end, t), Mathf.Lerp(fresh ? width : lastRadius, width, t),
                    Mathf.Lerp(fresh ? pressure : lastPressure, pressure, t), Vector2.Lerp(oldAxis, tuftAxis, t).normalized);
            }
            previous = end;
            previousAxis = tuftAxis;
            lastRadius = width;
            lastPressure = pressure;
            RefreshInk();
        }

        void Stamp(Vector2 point, float r, float pressure, Vector2 axis)
        {
            Vector2 longAxis = axis.sqrMagnitude > .001f ? axis : Vector2.right;
            Vector2 shortAxis = new Vector2(-longAxis.y, longAxis.x);
            float longRadius = r * Mathf.Lerp(1, 1.25f, nibTilt);
            float shortRadius = r * Mathf.Lerp(.28f, .66f, pressure);
            int extent = Mathf.CeilToInt(longRadius * 1.4f + 1);
            float dryness = Dryness;
            int cx = Mathf.RoundToInt(point.x), cy = Mathf.RoundToInt(point.y);
            for (int y = -extent; y <= extent; y++)
                for (int x = -extent; x <= extent; x++)
                {
                    int px = cx + x, py = cy + y;
                    if (px < 0 || py < 0 || px >= Resolution || py >= Resolution) continue;
                    Vector2 delta = new Vector2(px - point.x, py - point.y);
                    float along = Vector2.Dot(delta, longAxis) / Mathf.Max(.4f, longRadius);
                    float across = Vector2.Dot(delta, shortAxis) / Mathf.Max(.4f, shortRadius);
                    // Cheap rejection avoids expensive footprint math outside the tuft.
                    if (Mathf.Abs(along) > 1.1f || Mathf.Abs(across) > 1.4f) continue;
                    float shape = ShodoDynamics.Footprint(along, across, pressure);
                    if (shape > 1.3f) continue;
                    int index = py * Resolution + px;
                    float grain = paperGrain[index];
                    float coverage = Mathf.Clamp01((1 - shape) * Mathf.Max(1, shortRadius) + (grain - .5f) * .32f);
                    if (coverage <= 0) continue;
                    if (dryness > 0)
                    {
                        // Kasure: with little ink some bristle lines leave no ink, so the stroke streaks.
                        int band = Mathf.FloorToInt((px * longAxis.x + py * longAxis.y) * .55f) + strokeNumber * 31;
                        if (Hash01(band) < dryness * .85f) coverage *= .06f;
                        else coverage *= 1 - dryness * .3f;
                        if (coverage <= .01f) continue;
                    }
                    float fiber = Mathf.Sin((px * longAxis.x + py * longAxis.y) * 2.1f + strokeNumber * 1.73f);
                    float tone = 7 + grain * 7 + (fiber > .94f && shape > .60f ? 23 : 0);
                    Color32 old = pixels[index];
                    byte red = (byte)Mathf.Min(old.r, Mathf.Lerp(247, tone, coverage));
                    byte green = (byte)Mathf.Min(old.g, Mathf.Lerp(241, tone, coverage));
                    byte blue = (byte)Mathf.Min(old.b, Mathf.Lerp(220, tone, coverage));
                    pixels[index] = new Color32(red, green, blue, old.a);
                }
        }

        static float Hash01(int n)
        {
            unchecked
            {
                uint h = (uint)n * 747796405u + 2891336453u;
                h = ((h >> (int)((h >> 28) + 4)) ^ h) * 277803737u;
                return ((h >> 22) ^ h) / 4294967295f;
            }
        }

        // Dipping the brush in the suzuri fills it with ink again.
        void DipBrush()
        {
            inkLoad = 1;
            brushActivity = 1;
        }

        void OnGUI()
        {
            if (virtualReality || station == null) return;
            EnsureSkin();
            GUI.skin = skin;
            if (titleOpen) { DrawTitle(); return; }
            if (pauseOpen) { DrawPause(); return; }
            if (diplomaOpen) { DrawDiploma(); return; }
            if (albumOpen) { DrawAlbum(); return; }
            if (!practicing)
            {
                var near = targeted;
                GUILayout.BeginArea(new Rect(16, 16, 420, near != null ? 430 : 300), GUI.skin.box);
                GUILayout.Label(Title("KANJI BRUSH") + "   " + ZoneAt(player.position));
                int completed = CompletedCount();
                GUILayout.Label("Kanji completados: " + completed + " de " + KanjiLibrary.All.Length + "   Rango: <b>" + RankName(completed) + "</b>");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Album de sellos (B)", GUILayout.Height(26))) OpenAlbum();
                if (NightUnlocked && GUILayout.Button(nightTarget > .5f ? "Volver al atardecer (T)" : "Hacer de noche (T)", GUILayout.Height(26))) SetNight(nightTarget < .5f);
                if (rainUnlocked && GUILayout.Button(raining ? "Parar la lluvia (L)" : "Que llueva (L)", GUILayout.Height(26))) SetRain(!raining);
                GUILayout.EndHorizontal();
                if (KoiBlessing) GUILayout.Label("<size=11><color=" + RedHex + ">Bendicion del koi:</color> en tu proximo examen podras ver el ejemplo una vez.</size>");
                GUILayout.Label("Clic: controlar la mirada | Mouse: mirar\nW A S D: caminar | Shift: caminar mas rapido\nEsc: menu de pausa | B: album de sellos\nExplora: hay hojas pegadas en objetos (una puerta, un arbol, una roca...).");
                if (near != null)
                {
                    var kanji = near.Current;
                    GUILayout.Space(6);
                    GUILayout.Label("<b>Hoja pegada en " + near.objectName + "</b>");
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(ModelTexture(kanji), GUILayout.Width(84), GUILayout.Height(84));
                    int best = BestScore(kanji);
                    GUILayout.Label("Se lee: " + kanji.Reading + "\nSignifica: " + kanji.Meaning + "\nTrazos: " + kanji.Strokes.Length +
                        " | Pincel: " + brushNames[kanji.Brush] + (best >= 0 ? "\nMejor puntuacion: " + best : ""));
                    GUILayout.EndHorizontal();
                    if (GUILayout.Button("Escribir este kanji en la hoja (E)", GUILayout.Height(32))) EnterStation(near);
                }
                else GUILayout.Label(HasDiploma ? "Eres maestro del pincel. Sigue explorando y practicando."
                    : "Meta: el diploma del sensei. Habla con el en la sala (E) para saber que te falta.");
                GUILayout.EndArea();
                if (dialogOpen) DrawDialog();
                else if (targetedThing != null && near == null)
                {
                    var prompt = new Rect(Screen.width * .5f - 170, Screen.height * .62f, 340, 44);
                    GUI.Box(prompt, "");
                    GUI.Label(new Rect(prompt.x + 14, prompt.y + 12, prompt.width - 28, 24), "<b>" + targetedThing.prompt + "</b>");
                }
                DrawBellMessage();
                DrawCelebration();
                return;
            }
            // The camera only draws right of the panel, so paint the strip it leaves behind
            // (otherwise old frames show through around the panel).
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(.16f, .11f, .08f);
                GUI.DrawTexture(new Rect(0, 0, desktopCamera.rect.x * Screen.width + 1, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            GUILayout.BeginArea(new Rect(10, 16, panelWidth, Screen.height - 32), GUI.skin.box);
            panelScroll = GUILayout.BeginScrollView(panelScroll);
            if (examActive) DrawExamPanel();
            else
            {
            GUILayout.Label(Title("KANJI BRUSH") + "\n" + station.zone + " - hoja en " + station.objectName);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ModelTexture(Current), GUILayout.Width(80), GUILayout.Height(80));
            GUILayout.Label("Se lee: " + Current.Reading + "\nSignifica: " + Current.Meaning + "\nTrazos: " + playerStrokes.Count + " / " + Current.Strokes.Length);
            GUILayout.EndHorizontal();
            GUILayout.Label("Pincel recomendado: <b>" + brushNames[Current.Brush] + "</b>");
            if (review != null && review.Passed && pendingReactions.Contains(Current.Id))
                GUILayout.Label("<b><color=" + RedHex + ">El kanji cobro vida!</color></b> Sal (E) y mira: " + ReactionText(Current.Id) + ".");
            if (GUILayout.Button(demoPlaying ? "Mostrando ejemplo... (clic: saltar)" : "Ver trazo de ejemplo (V)", GUILayout.Height(30))) StartDemo();
            int total = Current.Strokes.Length;
            if (demoPlaying)
            {
                int shown = Mathf.Min(demoStroke, total - 1);
                GUILayout.Label("Ejemplo: trazo " + (shown + 1) + " de " + total + "\n" + StrokeStyle.Hint(Current.Ends[shown]));
            }
            else if (review == null && playerStrokes.Count < total)
                GUILayout.Label("Tu turno: trazo " + (playerStrokes.Count + 1) + " de " + total + "\n" + StrokeStyle.Hint(Current.Ends[playerStrokes.Count]));
            GUI.enabled = playerStrokes.Count > 0 || previous.HasValue;
            if (GUILayout.Button("Revisar mi kanji (Enter)", GUILayout.Height(30))) RequestReview();
            GUI.enabled = true;
            if (review != null)
            {
                GUILayout.Label("<size=16><b>" + review.Score + " / 100</b></size>   <color=" + RedHex + ">" + new string('*', review.Stars) + "</color> " + review.Stars + " de 3");
                GUILayout.Label(review.Passed ? "Completado. Verde: bien | Naranja: regular | Rojo: corregir" : "Aun no: necesitas " + StrokeReview.PassScore + ". Mira los colores del papel.");
                foreach (var note in review.Notes) GUILayout.Label("- " + note);
            }
            else GUILayout.Label("Sigue el ejemplo: el punto rojo marca donde empieza cada trazo.");
            int bestScore = BestScore(Current);
            if (bestScore >= 0) GUILayout.Label("Mejor puntuacion: " + bestScore);
            }

            GUILayout.Space(8);
            GUILayout.Label("Pincel: " + brushNames[brushPreset]);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < brushNames.Length; i++)
                if (GUILayout.Button((brushPreset == i ? "> " : "") + brushNames[i], GUILayout.Height(26))) SelectBrush(i);
            GUILayout.EndHorizontal();
            if (!examActive)
            {
                bool guide = GUILayout.Toggle(showGuide, "Kanji tenue para repasar");
                if (guide != showGuide) { showGuide = guide; RebuildOverlay(); }
            }
            GUI.enabled = undoHistory.Count > 0;
            if (GUILayout.Button("Deshacer ultimo trazo (Ctrl+Z)", GUILayout.Height(28))) UndoLastStroke();
            GUI.enabled = true;

            GUILayout.Space(8);
            GUILayout.Label("Clic: comenzar grueso\nManten Shift y sigue: afinar a punta\nSuelta Shift: recuperar grosor\nCtrl: levantar rapido | Q/R: girar\n1/2/3: pincel | Ctrl+Z: deshacer\nF: mojar el pincel | C: borrar" + (station.kanji.Length > 1 && !examActive ? " | N: siguiente kanji" : ""));
            float shownPressure = demoPlaying ? demoPressure : contactPressure;
            GUILayout.Label((demoPlaying ? "Presion del ejemplo: " : "Presion: ") + Mathf.RoundToInt(shownPressure * 100) + "%");
            Rect meter = GUILayoutUtility.GetRect(100, 10);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(.2f, .23f, .22f);
                GUI.DrawTexture(meter, Texture2D.whiteTexture);
                GUI.color = demoPlaying ? new Color(.75f, .15f, .1f) : new Color(.8f, .65f, .3f);
                GUI.DrawTexture(new Rect(meter.x, meter.y, meter.width * shownPressure, meter.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            GUILayout.Label(Dryness > .5f ? "<b><color=" + RedHex + ">Tinta: el pincel esta seco. Mojalo (F)</color></b>" : "Tinta en el pincel: " + Mathf.RoundToInt(inkLoad * 100) + "%");
            Rect inkBar = GUILayoutUtility.GetRect(100, 10);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(.78f, .72f, .62f);
                GUI.DrawTexture(inkBar, Texture2D.whiteTexture);
                GUI.color = new Color(.08f, .07f, .07f);
                GUI.DrawTexture(new Rect(inkBar.x, inkBar.y, inkBar.width * inkLoad, inkBar.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            if (GUILayout.Button("Mojar el pincel en el suzuri (F)", GUILayout.Height(26))) DipBrush();
            GUILayout.Label("Acercamiento");
            zoom = GUILayout.HorizontalSlider(zoom, .8f, 1.15f);
            GUILayout.Space(12);
            if (GUILayout.Button("Borrar papel (C)", GUILayout.Height(28))) ClearPaper();
            if (station.kanji.Length > 1 && !examActive && GUILayout.Button("Siguiente kanji (N)", GUILayout.Height(28))) NextReference();
            if (GUILayout.Button("Dejar de escribir (E / Esc)", GUILayout.Height(28))) SetPractice(false);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            DrawCelebration();
        }

        void BuildShodoBrush()
        {
            var bamboo = MakeMaterial(new Color(.62f, .38f, .13f));
            var band = MakeMaterial(new Color(.25f, .14f, .055f));
            brushShaft = bamboo;
            brushBand = band;
            var cream = MakeMaterial(new Color(.78f, .67f, .47f));
            var wet = MakeMaterial(new Color(.035f, .026f, .02f));
            var handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            handle.name = "Fude - bamboo shaft";
            handle.transform.SetParent(brush, false);
            handle.transform.localPosition = new Vector3(0, .04f, 0);
            handle.transform.localScale = new Vector3(.018f, .14f, .018f);
            handle.GetComponent<Renderer>().sharedMaterial = bamboo;
            foreach (float y in new[] { -.095f, -.085f, .09f, .17f })
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "Bamboo node";
                ring.transform.SetParent(brush, false);
                ring.transform.localPosition = new Vector3(0, y, 0);
                ring.transform.localScale = new Vector3(.0195f, .0015f, .0195f);
                ring.GetComponent<Renderer>().sharedMaterial = band;
                Destroy(ring.GetComponent<Collider>());
            }
            var tuft = new GameObject("Fude - tapered bristles", typeof(MeshFilter), typeof(MeshRenderer));
            bristles = tuft.transform;
            bristles.SetParent(brush, false);
            bristles.localPosition = new Vector3(0, -.1f, 0);
            float[] heights = { 0, -.012f, -.03f, -.05f, -.067f, -.078f, -.08f };
            float[] radii = { .0075f, .0105f, .011f, .008f, .0045f, .0012f, .00015f };
            const int segments = 32;
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var dryTriangles = new List<int>();
            var wetTriangles = new List<int>();
            for (int row = 0; row < heights.Length; row++)
            {
                for (int j = 0; j <= segments; j++)
                {
                    float angle = j * Mathf.PI * 2 / segments;
                    float fiber = 1 + .035f * Mathf.Sin(j * 7.1f);
                    vertices.Add(new Vector3(Mathf.Cos(angle) * radii[row] * fiber, heights[row], Mathf.Sin(angle) * radii[row] * fiber));
                    uv.Add(new Vector2(j / (float)segments, row / (float)(heights.Length - 1)));
                    if (row == 0 || j == segments) continue;
                    int a = (row - 1) * (segments + 1) + j, b = row * (segments + 1) + j;
                    var triangles = row < 3 ? dryTriangles : wetTriangles;
                    triangles.Add(a); triangles.Add(a + 1); triangles.Add(b);
                    triangles.Add(a + 1); triangles.Add(b + 1); triangles.Add(b);
                }
            }
            bristleMesh = new Mesh { name = "Procedural fude tuft" };
            bristleMesh.SetVertices(vertices);
            bristleMesh.SetUVs(0, uv);
            bristleMesh.subMeshCount = 2;
            bristleMesh.SetTriangles(dryTriangles, 0);
            bristleMesh.SetTriangles(wetTriangles, 1);
            bristleMesh.RecalculateNormals();
            bristleMesh.RecalculateBounds();
            restingBristles = bristleMesh.vertices;
            bentBristles = new Vector3[restingBristles.Length];
            bristleMesh.MarkDynamic();
            tuft.GetComponent<MeshFilter>().sharedMesh = bristleMesh;
            tuft.GetComponent<MeshRenderer>().sharedMaterials = new[] { cream, wet };
            var tipCollider = brush.gameObject.AddComponent<CapsuleCollider>();
            tipCollider.center = new Vector3(0, -.14f, 0);
            tipCollider.radius = .011f;
            tipCollider.height = .08f;
        }

        void OnDestroy()
        {
            if (!virtualReality)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (player != null) Destroy(player.gameObject);
            }
            if (ink != null) Destroy(ink);
            if (overlay != null) Destroy(overlay);
            foreach (var s in stations) if (s.sheetTexture != null) Destroy(s.sheetTexture);
            foreach (var texture in modelTextures.Values) if (texture != null) Destroy(texture);
            if (bristleMesh != null) Destroy(bristleMesh);
            foreach (var mesh in meshes) if (mesh != null) Destroy(mesh);
            foreach (var material in materials) if (material != null) Destroy(material);
            DestroyLook();
            DestroySound();
            DestroyUi();
        }
    }
}
