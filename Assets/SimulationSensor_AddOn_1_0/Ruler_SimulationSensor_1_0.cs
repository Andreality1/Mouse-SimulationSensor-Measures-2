using System.Collections.Generic;
using UnityEngine;

// Ruler 1_0: a dimension line (engineering style) drawn as GameObjects, so it shows in the path-traced view
// (mixed in by the camera depth buffer) and in the normal Scene/Game views.
// It works with ANY simulation script that has ": ISimulationSensor_1_0" (see SimulationSensor_Link_1_0.cs),
// whatever its name or version. Leave the Simulation box empty (found by itself) or drop any object that carries it.
//
//   point A ----------- point B          the two measured points
//      |                   |             extension lines
//      |--|--|--|--|--|--|-|             dimension line, end bars, tick marks (every Tick Spacing)
//          "a  0.900 mm"                 label, always facing the camera
//
// Add it to an empty GameObject. Every value is in mm (1 scene unit = 10 mm).
// What it measures: a size of the simulation (follows the mouse and the Inspector values), two typed points, or two Transforms.
[ExecuteAlways]
public class Ruler_SimulationSensor_1_0 : MonoBehaviour
{
    public enum Source { Simulation, Points, Transforms }

    private const float MmToUnit = 0.1f;
    private const int FontPixels = 64;       // font size the letters are made at (sharpness only)
    private const int MaxTicks = 400;

    [Header("What to measure")]
    [SerializeField] private Source source = Source.Simulation;
    [Tooltip("Optional. Empty = the simulation is found by itself. Or drop ANY object here: the camera GameObject, the simulation component, or anything under it. Any version or name works.")]
    [SerializeField] private Object simulation;
    [Tooltip("Source = Simulation: the size to show.")]
    [SerializeField] private SimulationMeasure measure = SimulationMeasure.SurfaceToLens_a;
    [Tooltip("Source = Points: the two points (mm).")]
    [SerializeField] private Vector3 pointAMM = new Vector3(-0.5f, 0.0f, 0.0f);
    [SerializeField] private Vector3 pointBMM = new Vector3(0.5f, 0.0f, 0.0f);
    [Tooltip("Source = Points: ON = the points are measured from the paper spot under the lens (they move with the mouse). OFF = scene mm.")]
    [SerializeField] private bool pointsFollowSensor = true;
    [Tooltip("Source = Transforms: the two GameObjects to measure between (their pivots).")]
    [SerializeField] private Transform pointA;
    [SerializeField] private Transform pointB;

    // The visibility binding hides a ruler with its part (only rulers that show a simulation size).
    public bool MeasuresSimulation => source == Source.Simulation;
    public SimulationMeasure Measure => measure;

    [Header("Placement (mm)")]
    [Tooltip("Distance from the measured points to the dimension line. 0 = drawn right on them.")]
    [SerializeField] private float offsetMM = 0.25f;
    [Tooltip("Side the dimension line is moved to (scene direction). Only its part across the measured line is used.")]
    [SerializeField] private Vector3 offsetDirection = new Vector3(1.0f, 0.0f, 0.0f);

    [Header("Look (mm)")]
    [SerializeField, Min(0.0005f)] private float lineThicknessMM = 0.008f;
    [SerializeField] private bool showExtensionLines = true;
    [SerializeField] private bool showEndBars = true;
    [SerializeField] private bool showTicks = true;
    [Tooltip("Distance between small ticks. 0.03 = one sensor pixel at 1:1.")]
    [SerializeField, Min(0.001f)] private float tickSpacingMM = 0.1f;
    [Tooltip("Every Nth tick is a long one.")]
    [SerializeField, Min(1)] private int majorTickEvery = 5;
    [SerializeField, Min(0.0f)] private float tickLengthMM = 0.06f;
    [SerializeField] private Color lineColor = new Color(0.95f, 0.80f, 0.15f, 1.0f);

    [Header("Label")]
    [SerializeField] private bool showLabel = true;
    [Tooltip("Text in front of the value. Empty = the name of the simulation size (or nothing).")]
    [SerializeField] private string labelName = "";
    [SerializeField, Range(0, 5)] private int decimals = 3;
    [Tooltip("Letter size (font em height).")]
    [SerializeField, Min(0.005f)] private float textHeightMM = 0.12f;
    [SerializeField] private Color labelColor = new Color(0.95f, 0.95f, 0.95f, 1.0f);
    [Tooltip("Font of the label. Empty = Unity's built-in font.")]
    [SerializeField] private Font font;
    [Tooltip("Empty = finds 'SimulationSensor/Ruler Unlit 1_0'. Must write depth to show in the traced view.")]
    [SerializeField] private Shader rulerShader;

    [Header("Results (calculated - edits are ignored)")]
    [Tooltip("The simulation this ruler is linked to (or why it is not).")]
    [SerializeField] private string linkedTo;
    [SerializeField] private float lengthMM;
    [SerializeField] private string labelText;

    private GameObject _linesGO, _labelGO;
    private Mesh _linesMesh, _labelMesh;
    private Material _lineMat, _labelMat;
    private bool _dirty = true;
    private Vector3 _lastA, _lastB;
    private string _lastLabel;
    private ISimulationSensor_1_0 _sim;    // Link 1_0: found simulation (any script with the interface)
    private Object _simHint;               // the box value it was found from
    private float _nextSearch;

    private readonly List<Vector3> _v = new List<Vector3>();
    private readonly List<Vector3> _n = new List<Vector3>();
    private readonly List<int> _t = new List<int>();

    private void OnEnable()
    {
        Font.textureRebuilt += OnFontRebuilt;
        _dirty = true;
    }

    private void OnDisable()
    {
        Font.textureRebuilt -= OnFontRebuilt;
        Kill(_linesGO); Kill(_labelGO);
        Kill(_linesMesh); Kill(_labelMesh);
        Kill(_lineMat); Kill(_labelMat);
        _linesGO = _labelGO = null; _linesMesh = _labelMesh = null; _lineMat = _labelMat = null;
        SimulationSensorLink_1_0.OverlayChanged();
    }

    private void OnValidate() { _dirty = true; _nextSearch = 0.0f; }

    private void OnFontRebuilt(Font f) { if (f == GetFont()) _dirty = true; }

    private static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    private Font GetFont()
    {
        if (font != null) return font;
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    // Link 1_0: the simulation, found through the shared interface (never by a script name).
    // Kept until it is destroyed, disabled, or the box changes; searched again at most twice a second when missing.
    private ISimulationSensor_1_0 GetSimulation()
    {
        bool stale = SimulationSensorLink_1_0.IsGone(_sim) || _simHint != simulation
                     || (_sim is Behaviour b && !b.isActiveAndEnabled);
        if (stale && Time.realtimeSinceStartup >= _nextSearch)
        {
            _sim = SimulationSensorLink_1_0.Find(simulation);
            _simHint = simulation;
            _nextSearch = SimulationSensorLink_1_0.IsGone(_sim) ? Time.realtimeSinceStartup + 0.5f : 0.0f;
            if (SimulationSensorLink_1_0.IsGone(_sim))
                linkedTo = simulation != null ? "Nothing with ISimulationSensor_1_0 on '" + simulation.name + "' - searching the scene found none either."
                                              : "No simulation in the scene (no script with ISimulationSensor_1_0 is enabled).";
            else
            {
                Object o = (Object)_sim;
                linkedTo = o.name + " (" + _sim.GetType().Name + ")" + (simulation == null ? " - found by itself" : "");
            }
        }
        return SimulationSensorLink_1_0.IsGone(_sim) ? null : _sim;
    }

    // The two measured points in scene mm, and the default label name.
    private bool GetPoints(out Vector3 a, out Vector3 b, out string name)
    {
        a = b = Vector3.zero;
        name = "";
        switch (source)
        {
            case Source.Simulation:
            {
                var sim = GetSimulation();
                if (sim == null) return false;
                name = sim.GetMeasurement(measure, out a, out b);
                return true;
            }
            case Source.Points:
            {
                Vector3 origin = Vector3.zero;
                if (pointsFollowSensor)
                {
                    var sim = GetSimulation();
                    if (sim != null) origin = sim.SensorAxisSpotMM;
                }
                a = origin + pointAMM;
                b = origin + pointBMM;
                return true;
            }
            default:
                if (pointA == null || pointB == null) return false;
                a = pointA.position / MmToUnit;
                b = pointB.position / MmToUnit;
                return true;
        }
    }

    private void LateUpdate()
    {
        if (!GetPoints(out Vector3 a, out Vector3 b, out string defName))
        {
            if (_linesGO != null) { _linesGO.SetActive(false); _labelGO.SetActive(false); }
            return;
        }

        lengthMM = Vector3.Distance(a, b);
        string name = string.IsNullOrEmpty(labelName) ? defName : labelName;
        labelText = (string.IsNullOrEmpty(name) ? "" : name + "  ") + lengthMM.ToString("F" + Mathf.Clamp(decimals, 0, 5)) + " mm";

        EnsureObjects();
        if (transform.hasChanged) { _dirty = true; transform.hasChanged = false; }   // the mesh is stored relative to this object
        if (_dirty || a != _lastA || b != _lastB || labelText != _lastLabel)
        {
            _dirty = false;
            _lastA = a; _lastB = b; _lastLabel = labelText;
            Rebuild(a, b);
            SimulationSensorLink_1_0.OverlayChanged();
        }
        FaceCamera();
    }

    private void EnsureObjects()
    {
        Shader sh = rulerShader != null ? rulerShader : Shader.Find("SimulationSensor/Ruler Unlit 1_0");
        if (_lineMat == null) _lineMat = new Material(sh) { hideFlags = HideFlags.DontSave };
        if (_labelMat == null) _labelMat = new Material(sh) { hideFlags = HideFlags.DontSave };
        _lineMat.color = lineColor;
        _labelMat.color = labelColor;
        Font f = GetFont();
        _labelMat.mainTexture = f != null ? f.material.mainTexture : null;

        if (_linesGO == null) _linesGO = MakeChild("Ruler Lines", _lineMat, out _linesMesh);
        if (_labelGO == null) _labelGO = MakeChild("Ruler Label", _labelMat, out _labelMesh);
        _linesGO.layer = _labelGO.layer = gameObject.layer;   // the camera's Culling Mask applies
        _linesGO.SetActive(true);
        _labelGO.SetActive(showLabel);
    }

    private GameObject MakeChild(string childName, Material mat, out Mesh mesh)
    {
        var go = new GameObject(childName) { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
        go.transform.SetParent(transform, false);
        mesh = new Mesh { name = childName, hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    // --- Lines, end bars, ticks (one mesh of thin boxes, built in scene mm, stored in the child's local space) ---
    private void Rebuild(Vector3 a, Vector3 b)
    {
        _v.Clear(); _n.Clear(); _t.Clear();
        float len = Vector3.Distance(a, b);
        Vector3 u = len > 1e-6f ? (b - a) / len : Vector3.right;

        Vector3 side = offsetDirection - u * Vector3.Dot(u, offsetDirection);
        if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(u, Mathf.Abs(u.y) < 0.9f ? Vector3.up : Vector3.right);
        side.Normalize();

        float th = Mathf.Max(lineThicknessMM, 0.0005f);
        float tick = Mathf.Max(tickLengthMM, 0.0f);
        Vector3 off = side * offsetMM;
        Vector3 a2 = a + off, b2 = b + off;
        float sgn = offsetMM >= 0.0f ? 1.0f : -1.0f;

        if (len > 1e-6f) AddBox(a2, b2, side, th);                                   // dimension line
        if (showExtensionLines && Mathf.Abs(offsetMM) > th)
        {
            Vector3 over = side * sgn * tick * 0.5f;                                   // a little past the dimension line
            AddBox(a, a2 + over, u, th * 0.6f);
            AddBox(b, b2 + over, u, th * 0.6f);
        }
        if (showEndBars && tick > 0.0f)
        {
            AddBox(a2 - side * tick, a2 + side * tick, u, th);
            AddBox(b2 - side * tick, b2 + side * tick, u, th);
        }
        if (showTicks && tick > 0.0f && len > 1e-6f)
        {
            float step = Mathf.Max(tickSpacingMM, 0.001f);
            int every = Mathf.Max(majorTickEvery, 1);
            while (len / step > MaxTicks) { step *= every; every = 1; }                // too many: keep the long ones only
            int count = Mathf.FloorToInt(len / step + 1e-4f);
            Vector3 toward = -side * sgn;                                              // ticks point at the measured points
            for (int k = 1; k <= count; k++)
            {
                float d = k * step;
                if (d >= len - step * 0.01f) break;                                    // the end bar is there
                float tl = (k % every == 0) ? tick : tick * 0.5f;
                Vector3 p = a2 + u * d;
                AddBox(p, p + toward * tl, u, th * 0.7f);
            }
        }

        _linesMesh.Clear();
        _linesMesh.SetVertices(_v);
        _linesMesh.SetNormals(_n);
        var uv = new Vector2[_v.Count];
        var col = new Color[_v.Count];
        for (int i = 0; i < col.Length; i++) col[i] = Color.white;
        _linesMesh.uv = uv;
        _linesMesh.colors = col;
        _linesMesh.SetTriangles(_t, 0);
        _linesMesh.RecalculateBounds();

        // label sits past the dimension line, on the far side from the measured points
        Vector3 mid = (a2 + b2) * 0.5f + side * sgn * (tick + textHeightMM * 0.6f);
        _labelGO.transform.position = mid * MmToUnit;
        BuildLabel();
    }

    // Box from p to q with a square cross-section of width w. hint = a direction across the box.
    private void AddBox(Vector3 p, Vector3 q, Vector3 hint, float w)
    {
        Vector3 ax = q - p;
        float l = ax.magnitude;
        if (l < 1e-7f) return;
        ax /= l;
        Vector3 s1 = hint - ax * Vector3.Dot(ax, hint);
        if (s1.sqrMagnitude < 1e-8f) s1 = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right);
        s1 = s1.normalized * (w * 0.5f);
        Vector3 s2 = Vector3.Cross(ax, s1.normalized) * (w * 0.5f);

        // 6 faces: (normal, two in-face axes)
        Vector3[] fn = { s1.normalized, -s1.normalized, s2.normalized, -s2.normalized };
        Vector3[] fa = { s2, s2, s1, s1 };
        Vector3[] fo = { s1, -s1, s2, -s2 };
        for (int f = 0; f < 4; f++)   // long faces
            AddQuad(p + fo[f] - fa[f], p + fo[f] + fa[f], q + fo[f] + fa[f], q + fo[f] - fa[f], fn[f]);
        AddQuad(p - s1 - s2, p + s1 - s2, p + s1 + s2, p - s1 + s2, -ax);   // end caps
        AddQuad(q - s1 - s2, q + s1 - s2, q + s1 + s2, q - s1 + s2, ax);
    }

    private void AddQuad(Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3, Vector3 normalMM)
    {
        int i = _v.Count;
        Transform t = _linesGO.transform;
        _v.Add(t.InverseTransformPoint(c0 * MmToUnit));
        _v.Add(t.InverseTransformPoint(c1 * MmToUnit));
        _v.Add(t.InverseTransformPoint(c2 * MmToUnit));
        _v.Add(t.InverseTransformPoint(c3 * MmToUnit));
        Vector3 nl = t.InverseTransformDirection(normalMM).normalized;
        _n.Add(nl); _n.Add(nl); _n.Add(nl); _n.Add(nl);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);   // Cull Off in the shader: the winding does not matter
        _t.Add(i); _t.Add(i + 2); _t.Add(i + 3);
    }

    // --- Label: one quad per letter from the font texture, centered on the label object, in its local XY plane ---
    private void BuildLabel()
    {
        _labelMesh.Clear();
        Font f = GetFont();
        if (!showLabel || f == null || string.IsNullOrEmpty(labelText)) return;
        f.RequestCharactersInTexture(labelText, FontPixels);
        _labelMat.mainTexture = f.material.mainTexture;

        // pixels at FontPixels -> local units of the label object (it may be scaled by the parents)
        float s = textHeightMM * MmToUnit / FontPixels;
        Vector3 ls = _labelGO.transform.lossyScale;
        float k = s / Mathf.Max(Mathf.Abs(ls.x), 1e-9f);
        float ky = s / Mathf.Max(Mathf.Abs(ls.y), 1e-9f);

        float width = 0.0f;
        foreach (char c in labelText)
            if (f.GetCharacterInfo(c, out CharacterInfo ci, FontPixels)) width += ci.advance;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        float x = -width * 0.5f;
        float y0 = -FontPixels * 0.35f;   // about the middle of the capital letters on the label center
        foreach (char c in labelText)
        {
            if (!f.GetCharacterInfo(c, out CharacterInfo ci, FontPixels)) continue;
            int i = verts.Count;
            verts.Add(new Vector3((x + ci.minX) * k, (y0 + ci.minY) * ky, 0.0f));
            verts.Add(new Vector3((x + ci.maxX) * k, (y0 + ci.minY) * ky, 0.0f));
            verts.Add(new Vector3((x + ci.maxX) * k, (y0 + ci.maxY) * ky, 0.0f));
            verts.Add(new Vector3((x + ci.minX) * k, (y0 + ci.maxY) * ky, 0.0f));
            uvs.Add(ci.uvBottomLeft); uvs.Add(ci.uvBottomRight); uvs.Add(ci.uvTopRight); uvs.Add(ci.uvTopLeft);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
            tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            x += ci.advance;
        }
        var col = new Color[verts.Count];
        var nrm = new Vector3[verts.Count];
        for (int i = 0; i < col.Length; i++) { col[i] = Color.white; nrm[i] = Vector3.back; }
        _labelMesh.SetVertices(verts);
        _labelMesh.SetUVs(0, uvs);
        _labelMesh.colors = col;
        _labelMesh.normals = nrm;
        _labelMesh.SetTriangles(tris, 0);
        _labelMesh.RecalculateBounds();
    }

    // The label turns with the camera so it is always readable (the traced view restarts when the camera moves anyway).
    private void FaceCamera()
    {
        if (_labelGO == null || !showLabel) return;
        Camera cam = null;
        var sim = GetSimulation();
        if (sim != null) cam = sim.ViewCamera;
        if (cam == null) cam = Camera.main;
#if UNITY_EDITOR
        if (!Application.isPlaying && UnityEditor.SceneView.lastActiveSceneView != null)
            cam = UnityEditor.SceneView.lastActiveSceneView.camera;
#endif
        if (cam == null) return;
        _labelGO.transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
    }
}
