using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace KanjiBrush
{
    // Both desktop input and the XR brush write through the same paper coordinates.
    public sealed class BrushStudio : MonoBehaviour
    {
        public bool virtualReality;
        public GameObject xrRigPrefab;
        const int Resolution = 1024;
        readonly Vector3 paperCenter = new Vector3(0, .815f, .65f);
        readonly Vector2 paperSize = new Vector2(.65f, .55f);
        Texture2D ink;
        Color32[] pixels;
        Transform brush;
        Camera desktopCamera;
        XRGrabInteractable grab;
        Vector2? previous;
        int referenceIndex;
        int radius = 24;
        int brushPreset = 1;
        readonly int[] brushSizes = { 12, 24, 40 };
        readonly string[] brushNames = { "Fino", "Mediano", "Grueso" };
        readonly List<Color32[]> undoHistory = new List<Color32[]>();
        const int UndoLimit = 12;
        bool showGuide = true;
        bool[] guideMask;
        Color32[] displayPixels;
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
        readonly List<GameObject> referenceLines = new List<GameObject>();
        readonly List<Material> materials = new List<Material>();
        Material referenceMaterial;

        void Start()
        {
            BuildRoom();
            if (virtualReality && xrRigPrefab != null)
            {
                Instantiate(xrRigPrefab, Vector3.zero, Quaternion.identity);
            }
            else
            {
                virtualReality = false;
                var cameraObject = new GameObject("Desktop Camera", typeof(Camera), typeof(AudioListener));
                desktopCamera = cameraObject.GetComponent<Camera>();
                desktopCamera.tag = "MainCamera";
                cameraObject.transform.position = paperCenter + new Vector3(0, 1.1f, -.16f);
                cameraObject.transform.LookAt(paperCenter);
                desktopCamera.nearClipPlane = .01f;
                desktopCamera.orthographic = true;
                desktopCamera.backgroundColor = new Color(.17f, .20f, .18f);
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
                SetPractice(false);
                UpdateCamera();
            }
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
            var wood = MakeMaterial(new Color(.25f, .12f, .065f));
            var wall = MakeMaterial(new Color(.57f, .64f, .59f));
            var dark = MakeMaterial(new Color(.035f, .035f, .03f));
            Box("Floor", new Vector3(0, -.06f, 1), new Vector3(5, .1f, 5), wood);
            Box("Back wall", new Vector3(0, 1.5f, 2.4f), new Vector3(5, 3, .1f), wall);
            Box("Left wall", new Vector3(-2.5f, 1.5f, .5f), new Vector3(.1f, 3, 4), wall);
            Box("Right wall", new Vector3(2.5f, 1.5f, .5f), new Vector3(.1f, 3, 4), wall);
            Box("Front wall", new Vector3(0, 1.5f, -1.5f), new Vector3(5, 3, .1f), wall);
            Box("Ceiling", new Vector3(0, 3, .5f), new Vector3(5, .1f, 4), wall);
            Box("Table", new Vector3(0, .75f, .7f), new Vector3(1.7f, .1f, 1), wood);
            foreach (float x in new[] { -.7f, .7f })
                foreach (float z in new[] { .35f, 1.05f })
                    Box("Table leg", new Vector3(x, .35f, z), new Vector3(.08f, .7f, .08f), wood);

            ink = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false);
            ink.wrapMode = TextureWrapMode.Clamp;
            pixels = new Color32[Resolution * Resolution];
            paperGrain = new float[pixels.Length];
            for (int y = 0; y < Resolution; y++)
                for (int x = 0; x < Resolution; x++)
                    paperGrain[y * Resolution + x] = Mathf.PerlinNoise(x * .42f, y * .42f);
            ClearPaper();
            var paperMaterial = MakeMaterial(Color.white, true);
            paperMaterial.mainTexture = ink;
            // A quad's texture coordinates match local X/Y; rotate it to lie on the table.
            var paper = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paper.name = "Paintable paper";
            paper.transform.SetParent(transform);
            paper.transform.position = paperCenter;
            paper.transform.rotation = Quaternion.Euler(90, 0, 0);
            paper.transform.localScale = new Vector3(paperSize.x, paperSize.y, 1);
            paper.GetComponent<Renderer>().sharedMaterial = paperMaterial;
            Destroy(paper.GetComponent<Collider>());

            var brushObject = new GameObject("Grabbable brush");
            brush = brushObject.transform;
            brush.SetParent(transform);
            brush.position = new Vector3(.48f, 1.02f, .55f);
            BuildShodoBrush();
            var body = brushObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            grab = brushObject.AddComponent<XRGrabInteractable>();
            grab.throwOnDetach = false;
            if (!virtualReality) { grab.enabled = false; }


            referenceMaterial = MakeMaterial(new Color(.12f, .14f, .12f), true);
            Box("Reference card", new Vector3(-.58f, 1.24f, 1.02f), new Vector3(.3f, .35f, .018f), MakeMaterial(new Color(.94f, .90f, .77f)));
            if (virtualReality) Label("KANJI BRUSH", new Vector3(0, 1.8f, 1.3f), .07f, Color.white);
            if (virtualReality) Label("Modelo", new Vector3(-.58f, 1.45f, 1f), .035f, Color.white);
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
            ShowReference();
            var lightObject = new GameObject("Studio light", typeof(Light));
            lightObject.transform.SetParent(transform);
            lightObject.transform.rotation = Quaternion.Euler(50, -30, 0);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.3f;
        }

        Transform Label(string value, Vector3 position, float size, Color color)
        {
            var label = new GameObject(value, typeof(TextMesh));
            label.transform.SetParent(transform);
            label.transform.position = position;
            var text = label.GetComponent<TextMesh>();
            text.text = value;
            text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 64;
            text.characterSize = size * .12f;
            text.color = color;
            return label.transform;
        }

        void ShowReference()
        {
            foreach (var line in referenceLines) Destroy(line);
            referenceLines.Clear();
            // Geometric references avoid requiring a Japanese font on teammates' machines.
            for (int i = 0; i <= referenceIndex; i++)
            {
                float y = 1.24f + (referenceIndex * .5f - i) * .075f;
                float width = i == referenceIndex ? .23f : .17f;
                referenceLines.Add(Box("Reference stroke", new Vector3(-.58f, y, 1.005f), new Vector3(width, .012f, .003f), referenceMaterial));
            }
            BuildGuide();
            RefreshInk();
        }

        void SelectBrush(int index)
        {
            EndStroke();
            brushPreset = Mathf.Clamp(index, 0, 2);
            radius = brushSizes[brushPreset];
        }

        void BuildGuide()
        {
            guideMask = new bool[Resolution * Resolution];
            for (int stroke = 0; stroke <= referenceIndex; stroke++)
            {
                float centerY = .5f + (referenceIndex * .5f - stroke) * .22f;
                float width = stroke == referenceIndex ? .66f : .49f;
                int left = Mathf.RoundToInt((.5f - width * .5f) * Resolution);
                int right = Mathf.RoundToInt((.5f + width * .5f) * Resolution);
                int center = Mathf.RoundToInt(centerY * Resolution);
                for (int y = center - 16; y <= center + 16; y++)
                    for (int x = left; x <= right; x++)
                        guideMask[y * Resolution + x] = true;
            }
        }

        void RefreshInk()
        {
            if (ink == null || pixels == null) return;
            if (displayPixels == null) displayPixels = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 color = pixels[i];
                if (showGuide && guideMask != null && guideMask[i])
                    color = new Color32((byte)Mathf.Min(color.r, 202), (byte)Mathf.Min(color.g, 197), (byte)Mathf.Min(color.b, 180), 255);
                displayPixels[i] = color;
            }
            ink.SetPixels32(displayPixels);
            ink.Apply(false);
        }

        public void UndoLastStroke()
        {
            EndStroke();
            if (undoHistory.Count == 0) return;
            int last = undoHistory.Count - 1;
            pixels = undoHistory[last];
            undoHistory.RemoveAt(last);
            RefreshInk();
        }

        public void ClearPaper()
        {
            if (pixels == null) return;
            var paper = new Color32(247, 241, 220, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = paper;
            EndStroke();
            undoHistory.Clear();
            RefreshInk();
        }

        bool NearDesk()
        {
            if (player == null) return false;
            Vector3 offset = player.position - new Vector3(0, 0, -.08f);
            offset.y = 0;
            return offset.sqrMagnitude < 1.35f * 1.35f;
        }

        void SetPractice(bool active)
        {
            EndStroke();
            practicing = active;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            desktopCamera.orthographic = active;
            if (active)
            {
                desktopCamera.transform.position = paperCenter + new Vector3(0, 1.1f, -.16f);
                desktopCamera.transform.LookAt(paperCenter);
            }
            else
            {
                desktopCamera.transform.localPosition = new Vector3(0, 1.6f, 0);
                desktopCamera.transform.localRotation = Quaternion.Euler(lookPitch, 0, 0);
                brush.position = new Vector3(.48f, 1.02f, .55f);
                brush.rotation = Quaternion.identity;
            }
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
            Vector2 look = mouse.delta.ReadValue() * .09f;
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
            var keyboard = Keyboard.current;
            if (!virtualReality)
            {
                if (keyboard != null)
                {
                    if (practicing && (keyboard.escapeKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame)) SetPractice(false);
                    else if (!practicing && NearDesk() && keyboard.eKey.wasPressedThisFrame) SetPractice(true);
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
                if (keyboard.digit1Key.wasPressedThisFrame) SelectBrush(0);
                if (keyboard.digit2Key.wasPressedThisFrame) SelectBrush(1);
                if (keyboard.digit3Key.wasPressedThisFrame) SelectBrush(2);
                if (keyboard.zKey.wasPressedThisFrame && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)) UndoLastStroke();
            }
        }

        void NextReference()
        {
            referenceIndex = (referenceIndex + 1) % 3;
            ShowReference();
            ClearPaper();
        }

        void UpdateCamera()
        {
            panelWidth = Mathf.Clamp(Screen.width * .23f, 170, 270);
            if (!practicing)
            {
                desktopCamera.rect = new Rect(0, 0, 1, 1);
                desktopCamera.fieldOfView = 65;
                return;
            }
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
            if (!desktopCamera.pixelRect.Contains(screen)) { EndStroke(); return; }

            var ray = desktopCamera.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, paperCenter);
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
                    brush.rotation = Quaternion.Euler(-8, 0, -16);
                    brush.position = point - brush.TransformVector(Vector3.down * .18f) + Vector3.up * (down ? 0 : .018f);
                    DeformBristles(down ? contactPressure : 0);
                }
                if (inside && down) { Paint(uv, contactPressure); return; }
            }
            EndStroke();
        }

        void EndStroke()
        {
            // Never invent a tail beyond the player's final contact position.
            if (previous.HasValue) strokeNumber++;
            previous = null;
            lastRadius = .45f;
            contactPressure = 0;
            lastPressure = 0;
            if (bristles != null) DeformBristles(0);
        }

        void DeformBristles(float pressure)
        {
            if (restingBristles == null) return;
            // Fan and bend the tuft while keeping its endpoint at the paper contact.
            float worldWidth = ShodoDynamics.Radius(radius, pressure) / Resolution * paperSize.x;
            float fan = Mathf.Lerp(.75f, Mathf.Clamp(worldWidth / .011f, .75f, 5.5f), pressure);
            Vector3 localSide = brush.InverseTransformDirection(new Vector3(tuftAxis.x, 0, tuftAxis.y));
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
            float height = tip.y - paperCenter.y;
            if (grab.isSelected && Mathf.Abs(height) < .018f && ToPaper(tip, out Vector2 uv))
            {
                float target = Mathf.InverseLerp(.018f, -.012f, height);
                contactPressure = ShodoDynamics.Pressure(contactPressure, target, Time.deltaTime, 8);
                Vector3 projected = Vector3.ProjectOnPlane(brush.up, Vector3.up);
                nibTilt = Mathf.Clamp01(projected.magnitude);
                if (projected.sqrMagnitude > .001f) tuftAxis = new Vector2(projected.x, projected.z).normalized;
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
            uv = new Vector2((world.x - paperCenter.x) / paperSize.x + .5f, .5f + (world.z - paperCenter.z) / paperSize.y);
            return uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
        }

        void Paint(Vector2 uv, float pressure)
        {
            Vector2 end = uv * (Resolution - 1);
            Vector2 start = previous ?? end;
            float travel = Vector2.Distance(start, end);
            float width = ShodoDynamics.Radius(radius, pressure);
            bool fresh = !previous.HasValue;
            if (fresh)
            {
                if (undoHistory.Count == UndoLimit) undoHistory.RemoveAt(0);
                undoHistory.Add((Color32[])pixels.Clone());
            }
            if (!fresh && travel < .2f && width <= lastRadius + .3f) return;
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
                    float fiber = Mathf.Sin((px * longAxis.x + py * longAxis.y) * 2.1f + strokeNumber * 1.73f);
                    float tone = 7 + grain * 7 + (fiber > .94f && shape > .60f ? 23 : 0);
                    Color32 old = pixels[index];
                    byte red = (byte)Mathf.Min(old.r, Mathf.Lerp(247, tone, coverage));
                    byte green = (byte)Mathf.Min(old.g, Mathf.Lerp(241, tone, coverage));
                    byte blue = (byte)Mathf.Min(old.b, Mathf.Lerp(220, tone, coverage));
                    pixels[index] = new Color32(red, green, blue, 255);
                }
        }

        void OnGUI()
        {
            if (virtualReality) return;
            if (!practicing)
            {
                GUILayout.BeginArea(new Rect(16, 16, 370, 175), GUI.skin.box);
                GUILayout.Label("KANJI BRUSH | Explorar el cuarto");
                GUILayout.Label("Clic: controlar la mirada | Mouse: mirar\nW A S D: caminar | Shift: caminar mas rapido\nEsc: liberar el cursor");
                GUILayout.Space(10);
                GUILayout.Label(NearDesk() ? "E: sentarte a practicar caligrafia" : "Acercate a la mesa para practicar.");
                if (NearDesk() && GUILayout.Button("Practicar caligrafia (E)", GUILayout.Height(32))) SetPractice(true);
                GUILayout.EndArea();
                return;
            }
            GUILayout.BeginArea(new Rect(10, 16, panelWidth, Screen.height - 32), GUI.skin.box);
            panelScroll = GUILayout.BeginScrollView(panelScroll);
            GUILayout.Label("KANJI BRUSH | Shodo");
            GUILayout.Label("Pincel: " + brushNames[brushPreset]);
            for (int i = 0; i < brushNames.Length; i++)
                if (GUILayout.Button((brushPreset == i ? "> " : "") + brushNames[i] + " (" + (i + 1) + ")", GUILayout.Height(28))) SelectBrush(i);
            bool guide = GUILayout.Toggle(showGuide, "Kanji tenue para repasar");
            if (guide != showGuide) { showGuide = guide; RefreshInk(); }
            GUI.enabled = undoHistory.Count > 0;
            if (GUILayout.Button("Deshacer ultimo trazo (Ctrl+Z)", GUILayout.Height(30))) UndoLastStroke();
            GUI.enabled = true;
            GUILayout.Label("Trazos para deshacer: " + undoHistory.Count);

            GUILayout.Space(8);
            GUILayout.Label("Clic: comenzar grueso\nManten Shift y sigue: afinar a punta\nSuelta Shift: recuperar grosor\nCtrl: levantar rapido | Q/R: girar\n1/2/3: pincel | Ctrl+Z: deshacer\nC: borrar | N: modelo");
            GUILayout.Space(12);
            GUILayout.Label("Modelo: " + new[] { "Ichi - uno", "Ni - dos", "San - tres" }[referenceIndex]);
            Rect reference = GUILayoutUtility.GetRect(100, 100);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(.97f, .94f, .86f);
                GUI.DrawTexture(reference, Texture2D.whiteTexture);
                GUI.color = new Color(.08f, .09f, .08f);
                for (int i = 0; i <= referenceIndex; i++)
                {
                    float w = reference.width * (i == referenceIndex ? .7f : .5f);
                    GUI.DrawTexture(new Rect(reference.center.x - w / 2, reference.center.y + (i - referenceIndex * .5f) * 24, w, 5), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
            }
            GUILayout.Space(12);
            GUILayout.Label("Presion: " + Mathf.RoundToInt(contactPressure * 100) + "%");
            Rect meter = GUILayoutUtility.GetRect(100, 10);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(.2f, .23f, .22f);
                GUI.DrawTexture(meter, Texture2D.whiteTexture);
                GUI.color = new Color(.8f, .65f, .3f);
                GUI.DrawTexture(new Rect(meter.x, meter.y, meter.width * contactPressure, meter.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            GUILayout.Label("Acercamiento");
            zoom = GUILayout.HorizontalSlider(zoom, .8f, 1.15f);
            GUILayout.Space(12);
            if (GUILayout.Button("Borrar papel (C)", GUILayout.Height(30))) ClearPaper();
            if (GUILayout.Button("Siguiente kanji (N)", GUILayout.Height(30))) NextReference();
            if (GUILayout.Button("Levantarse (E / Esc)", GUILayout.Height(30))) SetPractice(false);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void BuildShodoBrush()
        {
            var bamboo = MakeMaterial(new Color(.62f, .38f, .13f));
            var band = MakeMaterial(new Color(.25f, .14f, .055f));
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
            if (bristleMesh != null) Destroy(bristleMesh);
            foreach (var material in materials) if (material != null) Destroy(material);
        }
    }
}




