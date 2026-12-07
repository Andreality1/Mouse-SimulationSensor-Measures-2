using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Letter Panel 1_0: a panel that always faces the camera with the letter A drawn by the shader
// "SimulationSensor/Letter Panel 1_0" (math, no texture, no lighting).
//
//   Add one:  right-click in the Hierarchy > Simulation Sensor > Letter Panel (A)
//             or through the Confirm Changes window (shape "LetterPanel").
//
// The panel is a Unity Quad. Its colors and stroke are set here per panel (each panel can differ).
// Its place and size in mm are set on the SimulationSensor_Object_1_0 component next to it:
//   Size MM X / Y = panel width / height (Z is not used). Position MM = panel center.
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
public class LetterPanel_SimulationSensor_1_0 : MonoBehaviour
{
    public const string ShaderName = "SimulationSensor/Letter Panel 1_0";

    [Header("Look (no lighting: shown exactly as set)")]
    [SerializeField] private Color letterColor = new Color(0.1f, 0.1f, 0.1f, 1.0f);
    [SerializeField] private Color panelColor = new Color(0.95f, 0.85f, 0.2f, 1.0f);
    [SerializeField] private Color borderColor = new Color(0.1f, 0.1f, 0.1f, 1.0f);
    [Tooltip("Thickness of the letter strokes, as a share of the panel size.")]
    [SerializeField, Range(0.02f, 0.3f)] private float strokeWidth = 0.13f;
    [Tooltip("Thickness of the border, as a share of the panel size. 0 = no border.")]
    [SerializeField, Range(0.0f, 0.2f)] private float borderWidth = 0.04f;
    [Tooltip("ON: only the letter is drawn (the panel around it is cut away).")]
    [SerializeField] private bool letterOnly = false;

    private MaterialPropertyBlock _mpb;

    private void OnEnable() { Apply(); }
    private void OnValidate() { Apply(); SimulationSensorLink_1_0.OverlayChanged(); }
    private void LateUpdate() { KeepBounds(); }

    private void Apply()
    {
        var r = GetComponent<MeshRenderer>();
        if (r == null) return;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(_mpb);
        _mpb.SetColor("_LetterColor", letterColor);
        _mpb.SetColor("_BackColor", panelColor);
        _mpb.SetColor("_BorderColor", borderColor);
        _mpb.SetFloat("_Stroke", strokeWidth);
        _mpb.SetFloat("_Border", borderWidth);
        _mpb.SetFloat("_CutBackground", letterOnly ? 1.0f : 0.0f);
        r.SetPropertyBlock(_mpb);
        r.receiveShadows = false;
        KeepBounds();
    }

    // The shader turns the quad toward the camera, but Unity checks visibility with the flat quad's box.
    // A cube-shaped box around the panel keeps it from disappearing when seen from the side.
    private void KeepBounds()
    {
        var r = GetComponent<MeshRenderer>();
        if (r == null) return;
        Vector3 s = transform.lossyScale;
        float big = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), 1e-6f);
        Vector3 local = new Vector3(big / Mathf.Max(Mathf.Abs(s.x), 1e-9f), big / Mathf.Max(Mathf.Abs(s.y), 1e-9f), big / Mathf.Max(Mathf.Abs(s.z), 1e-9f));
        Bounds b = new Bounds(Vector3.zero, local * 1.5f);
        if (r.localBounds != b) r.localBounds = b;
    }

#if UNITY_EDITOR
    // The shared material (saved once in Assets/Materials, so the scene keeps it after reloading).
    // The shared material (found anywhere in the project, or made once in <add-on folder>/Materials).
    public static Material GetMaterial()
    {
        return SimulationSensor_AddOnPaths_1_0.GetOrCreateMaterial("LetterPanel_SimulationSensor_1_0", ShaderName);
    }

    // Creates a letter panel in the open scene. positionMM = panel center, from the paper spot under the lens
    // (Y = height above the paper). sizeMM.x / .y = width / height.
    public static GameObject Create(string name, Vector3 positionMM, Vector3 sizeMM, Transform parent = null)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = string.IsNullOrEmpty(name) ? "Letter Panel A" : name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        if (parent != null) go.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Create Letter Panel");
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = GetMaterial();
        r.receiveShadows = false;
        go.AddComponent<LetterPanel_SimulationSensor_1_0>();
        go.AddComponent<SimulationSensor_Object_1_0>().Configure(positionMM, new Vector3(sizeMM.x, sizeMM.y, Mathf.Max(sizeMM.z, 0.01f)));
        return go;
    }

    [MenuItem("GameObject/Simulation Sensor/Letter Panel (A)", false, 14)]
    private static void CreateFromMenu(MenuCommand cmd)
    {
        GameObject go = Create("Letter Panel A", new Vector3(-2.5f, 1.0f, 0.0f), new Vector3(1.0f, 1.0f, 1.0f), (cmd.context as GameObject)?.transform);
        Selection.activeObject = go;
    }
#endif
}
