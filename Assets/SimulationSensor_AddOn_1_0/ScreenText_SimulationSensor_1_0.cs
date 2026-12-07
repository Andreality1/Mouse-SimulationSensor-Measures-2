using System.Globalization;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Screen Text 1_0: text stuck to the screen (TextMeshPro on a Screen Space - Overlay canvas, drawn on top of the
// traced image). Two boxes, each in a corner you choose:
//   Controls:   the keys and the mouse of the camera (read from Camera_SimulationSensor_* when it is there).
//   Distances:  the scale of the scene (1 Unity unit = 10 mm), how far the camera is from the lens, how many mm one
//               screen pixel covers at the lens, how much of the scene the screen shows there, and key sizes.
//               Updated live while you move.
// F1 hides / shows both boxes.
//
// Put it on any GameObject (e.g. the Main Camera). It builds its canvas and texts by itself (they are not saved in
// the scene). Needs TextMeshPro's Essential Resources (Window > TextMeshPro > Import TMP Essential Resources).
[ExecuteAlways]
[DisallowMultipleComponent]
public class ScreenText_SimulationSensor_1_0 : MonoBehaviour
{
    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    private const float MmToUnit = 0.1f;

    [Header("Boxes")]
    [SerializeField] private bool showControls = true;
    [SerializeField] private Corner controlsCorner = Corner.TopLeft;
    [SerializeField] private bool showDistances = true;
    [SerializeField] private Corner distancesCorner = Corner.BottomLeft;
    [Tooltip("Key that hides / shows both boxes while playing.")]
    [SerializeField] private KeyCode toggleKey = KeyCode.F1;
    [Tooltip("Key that saves a screenshot of the Game view plus a report of where the LED edges and the number panels are (project folder: SimulationSensor_Screenshot.png / SimulationSensor_Report.txt).")]
    [SerializeField] private KeyCode snapshotKey = KeyCode.F12;

    [Header("Look")]
    [Tooltip("Text size at 1080 pixels screen height (it scales with the screen).")]
    [SerializeField, Range(8, 48)] private float fontSize = 20.0f;
    [SerializeField] private Color textColor = new Color(0.95f, 0.95f, 0.95f, 1.0f);
    [SerializeField] private Color headingColor = new Color(1.0f, 0.82f, 0.25f, 1.0f);
    [SerializeField] private Color boxColor = new Color(0.0f, 0.0f, 0.0f, 0.6f);
    [Tooltip("Distance from the screen edges, pixels (at 1080 height).")]
    [SerializeField, Min(0.0f)] private float margin = 16.0f;

    [Header("Simulation (optional)")]
    [Tooltip("Empty = found by itself. Or drop any object carrying the simulation (e.g. the camera).")]
    [SerializeField] private Object simulation;

    private GameObject _canvasGO;
    private TextMeshProUGUI _controlsText, _distancesText;
    private RectTransform _controlsBox, _distancesBox;
    private ISimulationSensor_1_0 _sim;
    private Object _simHint;
    private bool _hidden;
    private float _nextUpdate;

    private void OnEnable() { Build(); }
    private void OnDisable() { Kill(); }
    private void OnValidate() { if (_canvasGO != null) { Place(); Style(); } }

    private void Kill()
    {
        if (_canvasGO == null) return;
        if (Application.isPlaying) Destroy(_canvasGO); else DestroyImmediate(_canvasGO);
        _canvasGO = null;
    }

    private ISimulationSensor_1_0 Sim()
    {
        if (SimulationSensorLink_1_0.IsGone(_sim) || _simHint != simulation || (_sim is Behaviour b && !b.isActiveAndEnabled))
        {
            _sim = SimulationSensorLink_1_0.Find(simulation);
            _simHint = simulation;
        }
        return SimulationSensorLink_1_0.IsGone(_sim) ? null : _sim;
    }

    // ---------- building the canvas ----------
    private void Build()
    {
        Kill();
        _controlsText = _distancesText = null;
        _controlsBox = _distancesBox = null;
        // TextMeshPro text without a font breaks its layout, so nothing is built until the font exists
        // (Update tries again; the font comes with TMP's Essential Resources).
        if (DefaultFont() == null) return;
        _canvasGO = new GameObject("Screen Text (built by ScreenText_SimulationSensor_1_0)") { hideFlags = HideFlags.DontSave };
        _canvasGO.transform.SetParent(transform, false);
        var canvas = _canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;   // drawn after the camera image: always on top, not in the depth buffer
        canvas.sortingOrder = 100;
        var scaler = _canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1.0f;

        _controlsBox = MakeBox("Controls", out _controlsText);
        _distancesBox = MakeBox("Distances", out _distancesText);
        Place();
        Style();
        _controlsText.text = ControlsText();
        UpdateDistances();
    }

    private RectTransform MakeBox(string name, out TextMeshProUGUI text)
    {
        var box = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)) { hideFlags = HideFlags.DontSave };
        box.transform.SetParent(_canvasGO.transform, false);
        var layout = box.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(14, 14, 10, 10);
        layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = false; layout.childForceExpandHeight = false;
        var fit = box.GetComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        box.GetComponent<Image>().raycastTarget = false;

        var tgo = new GameObject("Text", typeof(RectTransform)) { hideFlags = HideFlags.DontSave };
        tgo.transform.SetParent(box.transform, false);
        text = tgo.AddComponent<TextMeshProUGUI>();
        text.richText = true;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        TMP_FontAsset f = DefaultFont();
        if (text.font == null && f != null) text.font = f;
        return box.GetComponent<RectTransform>();
    }

    // TextMeshPro's default font, or null while its Essential Resources are not (yet) in the project.
    // (TMP_Settings.defaultFontAsset itself throws when the settings file is missing, so it is only asked when it exists.)
    private static TMP_FontAsset DefaultFont()
    {
        TMP_Settings settings = TMP_Settings.instance;
        return settings != null ? TMP_Settings.defaultFontAsset : null;
    }

    private void Place()
    {
        PlaceBox(_controlsBox, controlsCorner);
        PlaceBox(_distancesBox, distancesCorner);
        if (_controlsBox != null && _distancesBox != null && controlsCorner == distancesCorner)   // same corner: stack them
        {
            bool top = controlsCorner == Corner.TopLeft || controlsCorner == Corner.TopRight;
            LayoutRebuilder.ForceRebuildLayoutImmediate(_controlsBox);
            float h = _controlsBox.rect.height + 10.0f;
            _distancesBox.anchoredPosition += new Vector2(0.0f, top ? -h : h);
        }
    }

    private void PlaceBox(RectTransform r, Corner c)
    {
        if (r == null) return;
        Vector2 a = c == Corner.TopLeft ? new Vector2(0, 1) : c == Corner.TopRight ? new Vector2(1, 1) : c == Corner.BottomLeft ? new Vector2(0, 0) : new Vector2(1, 0);
        r.anchorMin = r.anchorMax = r.pivot = a;
        r.anchoredPosition = new Vector2(a.x == 0 ? margin : -margin, a.y == 0 ? margin : -margin);
    }

    private void Style()
    {
        foreach (var t in new[] { _controlsText, _distancesText })
        {
            if (t == null) continue;
            t.fontSize = fontSize;
            t.color = textColor;
        }
        foreach (var b in new[] { _controlsBox, _distancesBox })
            if (b != null) b.GetComponent<Image>().color = boxColor;
        if (_controlsBox != null) _controlsBox.gameObject.SetActive(showControls && !_hidden);
        if (_distancesBox != null) _distancesBox.gameObject.SetActive(showDistances && !_hidden);
    }

    // ---------- every frame ----------
    private void Update()
    {
        if (_canvasGO == null || _controlsText == null || _distancesText == null)   // not built yet, or half-built: (re)build
        {
            if (Time.realtimeSinceStartup < _nextUpdate) return;
            _nextUpdate = Time.realtimeSinceStartup + 0.5f;                        // while waiting for the font, try twice a second
            Build();
            if (_controlsText == null || _distancesText == null) return;
        }
        if (Application.isPlaying && Input.GetKeyDown(toggleKey)) { _hidden = !_hidden; Style(); }
        if (Application.isPlaying && Input.GetKeyDown(snapshotKey)) Snapshot();
        if (Time.realtimeSinceStartup >= _nextUpdate)   // ten times a second is plenty for reading
        {
            _nextUpdate = Time.realtimeSinceStartup + 0.1f;
            // the font arrives once TMP's Essential Resources are imported (maybe after this was built)
            if (_controlsText.font == null || _distancesText.font == null)
            {
                TMP_FontAsset f = DefaultFont();
                if (f == null) return;                    // still no font: wait (nothing to draw text with yet)
                _controlsText.font = f;
                _distancesText.font = f;
            }
            _controlsText.text = ControlsText();
            UpdateDistances();
            Place();
        }
    }

    // ---------- the texts ----------
    private string Heading(string s) { return "<color=#" + ColorUtility.ToHtmlStringRGB(headingColor) + "><b>" + s + "</b></color>\n"; }
    private static string Row(string left, string right) { return left + "<pos=13em>" + right + "\n"; }
    private static string F(float v, int d) { return v.ToString("F" + d, CultureInfo.InvariantCulture); }

    // Speeds of the camera script, if it is there (its fields are private, so they are read by name).
    private static bool CameraSpeeds(Camera cam, out float move, out float fast)
    {
        move = fast = 0.0f;
        if (cam == null) return false;
        foreach (MonoBehaviour mb in cam.GetComponents<MonoBehaviour>())
        {
            if (mb == null || !mb.GetType().Name.StartsWith("Camera_SimulationSensor")) continue;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo m = mb.GetType().GetField("moveSpeed", flags), f = mb.GetType().GetField("fastMoveSpeed", flags);
            if (m == null || f == null) return false;
            move = (float)m.GetValue(mb); fast = (float)f.GetValue(mb);
            return true;
        }
        return false;
    }

    private string ControlsText()
    {
        Camera cam = Sim()?.ViewCamera ?? Camera.main;
        bool speeds = CameraSpeeds(cam, out float move, out float fast);
        string s = Heading("CONTROLS");
        s += Row("Right mouse (hold) + move", "Look around");
        s += Row("W / S", "Forward / back");
        s += Row("A / D", "Left / right");
        s += Row("E / Q", "Up / down");
        s += Row("Left Shift (hold)", speeds ? "Faster: " + F(fast / MmToUnit, 0) + " mm/s  (normal " + F(move / MmToUnit, 0) + " mm/s)" : "Faster");
        s += Row(toggleKey.ToString(), "Hide / show this text");
        s += Row(snapshotKey.ToString(), "Save a screenshot + position report");
        return s.TrimEnd('\n');
    }

    // ---------- F12: screenshot + report (to check positions against what is really on screen) ----------
    private void Snapshot()
    {
        string root = System.IO.Path.GetDirectoryName(Application.dataPath);
        string png = System.IO.Path.Combine(root, "SimulationSensor_Screenshot.png");
        string txt = System.IO.Path.Combine(root, "SimulationSensor_Report.txt");
        ScreenCapture.CaptureScreenshot(png);   // the Game view as you see it (written at the end of this frame)

        var r = new System.Text.StringBuilder();
        r.AppendLine("Simulation Sensor report  " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        ISimulationSensor_1_0 sim = Sim();
        Camera cam = sim?.ViewCamera ?? Camera.main;
        if (cam == null || sim == null) { r.AppendLine("No simulation or camera."); System.IO.File.WriteAllText(txt, r.ToString()); return; }
        r.AppendLine("Screen " + cam.pixelWidth + " x " + cam.pixelHeight + " px  (screen x from the LEFT, y from the BOTTOM)");
        r.AppendLine("Camera position mm " + V(cam.transform.position / MmToUnit) + "  forward " + V(cam.transform.forward) + "  fov " + F(cam.fieldOfView, 1) + "  near " + F(cam.nearClipPlane, 5));
        r.AppendLine("Paper spot under the lens mm " + V(sim.SensorAxisSpotMM));
        r.AppendLine();
        r.AppendLine("LED edges (scene mm  ->  screen px):");
        foreach (SimulationMeasure m in new[] { SimulationMeasure.LedBodyLength, SimulationMeasure.LedBodyWidth, SimulationMeasure.LedBodyHeight })
        {
            sim.GetMeasurement(m, out Vector3 a, out Vector3 b);
            r.AppendLine("  " + m + "  length " + F(Vector3.Distance(a, b), 3) + " mm   outward " + V(sim.GetMeasurementOutward(m)));
            r.AppendLine("     A " + V(a) + "  ->  " + Px(cam, a));
            r.AppendLine("     B " + V(b) + "  ->  " + Px(cam, b));
            r.AppendLine("     middle " + V((a + b) * 0.5f) + "  ->  " + Px(cam, (a + b) * 0.5f));
        }
        r.AppendLine();
        r.AppendLine("Number panels:");
        foreach (NumberPanel_SimulationSensor_1_0 p in FindObjectsOfType<NumberPanel_SimulationSensor_1_0>())
        {
            Vector3 c = p.transform.position / MmToUnit;
            Vector3 s = p.transform.lossyScale / MmToUnit;
            r.AppendLine("  '" + p.name + "'  center mm " + V(c) + "  ->  " + Px(cam, c) + "   size mm " + F(s.x, 3) + " x " + F(s.y, 3)
                         + "   parent " + (p.transform.parent != null ? p.transform.parent.name : "(none)")
                         + "   active " + p.isActiveAndEnabled);
        }
        r.AppendLine();
        r.AppendLine("Other objects in the scene with a renderer:");
        foreach (Renderer rend in FindObjectsOfType<Renderer>())
        {
            if (rend.GetComponent<NumberPanel_SimulationSensor_1_0>() != null) continue;
            if (rend.gameObject.hideFlags != HideFlags.None) continue;
            Vector3 c = rend.bounds.center / MmToUnit;
            r.AppendLine("  '" + rend.name + "'  center mm " + V(c) + "  ->  " + Px(cam, c) + "   size mm " + V(rend.bounds.size / MmToUnit));
        }
        System.IO.File.WriteAllText(txt, r.ToString());
        Debug.Log("Simulation Sensor: saved " + png + " and " + txt);
    }

    private static string V(Vector3 v) { return "(" + F(v.x, 3) + ", " + F(v.y, 3) + ", " + F(v.z, 3) + ")"; }
    private static string Px(Camera cam, Vector3 mm)
    {
        Vector3 sp = cam.WorldToScreenPoint(mm * MmToUnit);
        return sp.z <= 0 ? "behind the camera" : "(" + F(sp.x, 0) + ", " + F(sp.y, 0) + ") px";
    }

    private void UpdateDistances()
    {
        if (_distancesText == null) return;
        ISimulationSensor_1_0 sim = Sim();
        string s = Heading("DISTANCES");
        s += Row("Scale", "1 Unity unit = 10 mm   (1 mm = 0.1 unit)");
        Camera cam = sim?.ViewCamera ?? Camera.main;
        if (sim == null || cam == null)
        {
            s += Row("Simulation", "not found");
            _distancesText.text = s.TrimEnd('\n');
            return;
        }

        // the lens center, and the camera's distance to it
        sim.GetMeasurement(SimulationMeasure.SurfaceToLens_a, out Vector3 paperMM, out Vector3 lensMM);
        Vector3 lens = lensMM * MmToUnit;
        Vector3 toLens = lens - cam.transform.position;
        float distMM = toLens.magnitude / MmToUnit;
        s += Row("Camera to lens", F(distMM, 2) + " mm");

        // what the screen shows at the lens distance (perspective: it grows with the distance)
        float depth = Vector3.Dot(toLens, cam.transform.forward);
        if (depth > 1e-6f && !cam.orthographic)
        {
            float screenHmm = 2.0f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / MmToUnit;
            float screenWmm = screenHmm * cam.aspect;
            float pxMM = screenHmm / Mathf.Max(cam.pixelHeight, 1);
            s += Row("At the lens", "1 screen pixel = " + F(pxMM * 1000.0f, 1) + " um   (" + F(1.0f / Mathf.Max(pxMM, 1e-9f), 0) + " pixels per mm)");
            s += Row("Screen shows", F(screenWmm, 2) + " x " + F(screenHmm, 2) + " mm   (at the lens)");
        }
        else s += Row("At the lens", "the lens is behind the camera");

        s += Row("Surface to lens (a)", F(Vector3.Distance(paperMM, lensMM), 3) + " mm");
        sim.GetMeasurement(SimulationMeasure.SensorToSurface_2a, out Vector3 sa, out Vector3 sb);
        s += Row("Surface to sensor (2a)", F(Vector3.Distance(sa, sb), 3) + " mm");
        sim.GetMeasurement(SimulationMeasure.LedBodyLength, out Vector3 la, out Vector3 lb);
        sim.GetMeasurement(SimulationMeasure.LedBodyWidth, out Vector3 wa, out Vector3 wb);
        sim.GetMeasurement(SimulationMeasure.LedBodyHeight, out Vector3 ha, out Vector3 hb);
        s += Row("LED body", F(Vector3.Distance(la, lb), 2) + " x " + F(Vector3.Distance(wa, wb), 2) + " x " + F(Vector3.Distance(ha, hb), 2) + " mm");
        sim.GetMeasurement(SimulationMeasure.LedToSpot, out Vector3 ta, out Vector3 tb);
        s += Row("LED to paper spot", F(Vector3.Distance(ta, tb), 3) + " mm");
        _distancesText.text = s.TrimEnd('\n');
    }
}
