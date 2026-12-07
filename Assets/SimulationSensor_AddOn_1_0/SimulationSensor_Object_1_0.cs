#pragma warning disable 0414   // status text fields are shown in the Inspector only (CS0414 "never used")
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Object 1_0: helper for a 3D GameObject placed in the simulation space.
//
// How GameObjects are shown: Unity draws them exactly as they are (their own mesh, material and Unity lights).
// The path tracer does NOT trace, light or shade them. It only reads the camera depth buffer and, per pixel,
// shows whichever is nearer to the camera: the GameObject or the traced scene. Main view only.
//
// This component adds nothing to how the object looks. It only helps you set it up:
//   Place:    Position / Size / Rotation in mm (1 Unity unit = 10 mm). Moving it with the Unity tools updates them.
//             Follow Sensor: Position is measured from the paper spot under the lens (Y = 0 is the paper).
//   Trail:    when it moves, the main view restarts its average, so it leaves no trail.
//   Status:   "OK ..." or the exact reason it is not visible.
// It is optional: a GameObject without it is still shown by the depth buffer.
//
//   Make one:  right-click in the Hierarchy > Simulation Sensor > Cube / Sphere / Cylinder / Capsule
//   Or:        right-click > Simulation Sensor > Add to Selected Objects
// Works with any simulation script that has ": ISimulationSensor_1_0" (any version, any name).
[ExecuteAlways]
[DisallowMultipleComponent]
public class SimulationSensor_Object_1_0 : MonoBehaviour
{
    private const float MmToUnit = 0.1f;

    [Header("Place and size in mm (1 Unity unit = 10 mm)")]
    [Tooltip("ON: the values below set this object's Transform (moving it with the Unity tools updates them). OFF: use the Transform as usual.")]
    [SerializeField] private bool useMillimeters = true;
    [Tooltip("ON: Position is measured from the paper spot under the lens (Y = 0 is the paper), and the object moves with the mouse. OFF: measured from the scene origin.")]
    [SerializeField] private bool followSensor = true;
    [Tooltip("Position of the object's pivot, mm.")]
    [SerializeField] private Vector3 positionMM = new Vector3(2.0f, 0.25f, 0.0f);
    [Tooltip("Size, mm. Cube = its edges; Sphere = its diameter; Cylinder and Capsule: Y is half the height. For a model file: its Unity scale x 10.")]
    [SerializeField] private Vector3 sizeMM = new Vector3(0.5f, 0.5f, 0.5f);
    [SerializeField] private Vector3 rotationDeg = Vector3.zero;
    [SerializeField, HideInInspector] private bool mmValuesSet;   // false = first time: take the mm values from where the object already is

    [Header("Simulation (optional)")]
    [Tooltip("Empty = found by itself. Or drop any object carrying the simulation (e.g. the camera).")]
    [SerializeField] private Object simulation;

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private bool drawn;
    [SerializeField] private string status;

    private ISimulationSensor_1_0 _sim;
    private Object _simHint;
    private bool _applied;
    private Vector3 _setPos, _setScale;
    private Quaternion _setRot;

    // Sets the mm placement from code (used by the Simulation Sensor menu commands).
    public void Configure(Vector3 newPositionMM, Vector3 newSizeMM)
    {
        positionMM = newPositionMM;
        sizeMM = newSizeMM;
        useMillimeters = true;
        mmValuesSet = true;
        _applied = false;
        SimulationSensorLink_1_0.OverlayChanged();
    }

    private void OnEnable() { _applied = false; SimulationSensorLink_1_0.OverlayChanged(); }
    private void OnDisable() { SimulationSensorLink_1_0.OverlayChanged(); }
    private void OnValidate() { _applied = false; }

    private ISimulationSensor_1_0 Sim()
    {
        if (SimulationSensorLink_1_0.IsGone(_sim) || _simHint != simulation || (_sim is Behaviour b && !b.isActiveAndEnabled))
        {
            _sim = SimulationSensorLink_1_0.Find(simulation);
            _simHint = simulation;
        }
        return SimulationSensorLink_1_0.IsGone(_sim) ? null : _sim;
    }

    private void LateUpdate()
    {
        ISimulationSensor_1_0 sim = Sim();
        if (useMillimeters) SyncTransform(sim);
        TrackChanges();
        UpdateStatus(sim);
    }

    // mm values <-> Transform. If the Transform was moved by hand since we set it, read it back into the mm values.
    private void SyncTransform(ISimulationSensor_1_0 sim)
    {
        Vector3 originMM = (followSensor && sim != null) ? sim.SensorAxisSpotMM : Vector3.zero;
        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        Transform t = transform;

        bool movedByHand = _applied && (t.position != _setPos || t.localScale != _setScale || t.rotation != _setRot);
        if (movedByHand || !mmValuesSet)   // first time on an existing object: keep it where it is
        {
            mmValuesSet = true;
            positionMM = t.position / MmToUnit - originMM;
            sizeMM = Vector3.Scale(t.localScale, parentScale) / MmToUnit;
            rotationDeg = t.rotation.eulerAngles;
        }

        Vector3 pos = (originMM + positionMM) * MmToUnit;
        Vector3 scale = new Vector3(
            sizeMM.x * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.x), 1e-9f),
            sizeMM.y * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.y), 1e-9f),
            sizeMM.z * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.z), 1e-9f));
        Quaternion rot = Quaternion.Euler(rotationDeg);
        if (t.position != pos) t.position = pos;
        if (t.localScale != scale) t.localScale = scale;
        if (t.rotation != rot) t.rotation = rot;
        _setPos = t.position; _setScale = t.localScale; _setRot = t.rotation;
        _applied = true;
    }

    // Any move / turn / scale of this object or its children (animation bones too): the main view restarts its average.
    private void TrackChanges()
    {
        bool changed = false;
        foreach (Transform c in GetComponentsInChildren<Transform>())
            if (c.hasChanged) { changed = true; c.hasChanged = false; }
        if (changed) SimulationSensorLink_1_0.OverlayChanged();
    }

    private void UpdateStatus(ISimulationSensor_1_0 sim)
    {
        drawn = false;
        if (sim == null) { status = "No simulation found: the camera needs an enabled simulation script (e.g. Main_SimulationSensor_31_0)."; return; }

        Renderer[] rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { status = "Nothing to draw: this object (and its children) has no renderer."; return; }
        Bounds bounds = new Bounds();
        bool any = false;
        foreach (Renderer r in rs)
        {
            if (!r.enabled) continue;
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) { status = "'" + r.name + "' has an empty material slot. Give it a material."; return; }
                if (m.renderQueue > 2500)
                {
                    status = "Material '" + m.name + "' is transparent. Transparent materials write no depth, so the depth buffer cannot place them. Use an Opaque material.";
                    return;
                }
            }
            if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
        }
        if (!any) { status = "All its renderers are switched off."; return; }

        Camera cam = sim.ViewCamera;
        if (cam == null) { status = "The simulation has no camera."; return; }
        if ((cam.cullingMask & (1 << gameObject.layer)) == 0)
        {
            status = "The camera's Culling Mask hides layer '" + LayerMask.LayerToName(gameObject.layer) + "'. Tick it in the camera's Culling Mask.";
            return;
        }
        float nearest = Mathf.Sqrt(bounds.SqrDistance(cam.transform.position));
        if (nearest < cam.nearClipPlane)
        {
            status = string.Format("Too close to the camera ({0:F2} mm): Unity cuts everything nearer than the camera's Near Clip ({1:F2} mm).",
                                   nearest / MmToUnit, cam.nearClipPlane / MmToUnit);
            return;
        }
        if (!GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(cam), bounds))
        {
            status = "Off screen: the object is outside what the camera sees.";
            return;
        }
        if (!Application.isPlaying) { status = "OK - press Play to see it in the traced view."; return; }
        if (!sim.GameObjectsActive)
        {
            status = "The simulation is not showing GameObjects: tick 'Use Depth Buffer' on the camera's simulation script (Main_SimulationSensor_31_0, section 'GameObjects in the Main View').";
            return;
        }
        drawn = true;
        status = "OK - drawn by Unity as it is, placed by the depth buffer (hidden only where a traced part is in front of it).";
    }

#if UNITY_EDITOR
    // --- Hierarchy menu: right-click > Simulation Sensor > ... ---
    private static void Create(PrimitiveType type, string name, Vector3 sizeMM, MenuCommand cmd)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);   // not needed for drawing
        GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
        var obj = go.AddComponent<SimulationSensor_Object_1_0>();
        // resting on the paper, 2 mm beside the lens (not the new primitive's 10 mm default size)
        obj.Configure(new Vector3(2.0f, sizeMM.y * (type == PrimitiveType.Cylinder || type == PrimitiveType.Capsule ? 1.0f : 0.5f), 0.0f), sizeMM);
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        Selection.activeObject = go;
    }

    [MenuItem("GameObject/Simulation Sensor/Cube", false, 10)]
    private static void CreateCube(MenuCommand c) { Create(PrimitiveType.Cube, "Sim Cube", new Vector3(0.5f, 0.5f, 0.5f), c); }
    [MenuItem("GameObject/Simulation Sensor/Sphere", false, 11)]
    private static void CreateSphere(MenuCommand c) { Create(PrimitiveType.Sphere, "Sim Sphere", new Vector3(0.5f, 0.5f, 0.5f), c); }
    [MenuItem("GameObject/Simulation Sensor/Cylinder", false, 12)]
    private static void CreateCylinder(MenuCommand c) { Create(PrimitiveType.Cylinder, "Sim Cylinder", new Vector3(0.3f, 0.25f, 0.3f), c); }
    [MenuItem("GameObject/Simulation Sensor/Capsule", false, 13)]
    private static void CreateCapsule(MenuCommand c) { Create(PrimitiveType.Capsule, "Sim Capsule", new Vector3(0.3f, 0.25f, 0.3f), c); }

    [MenuItem("GameObject/Simulation Sensor/Add to Selected Objects", false, 30)]
    private static void AddToSelected()
    {
        foreach (GameObject go in Selection.gameObjects)
            if (go.GetComponent<SimulationSensor_Object_1_0>() == null)
                Undo.AddComponent<SimulationSensor_Object_1_0>(go);   // the mm values are read from where it already is
    }
#endif
}
