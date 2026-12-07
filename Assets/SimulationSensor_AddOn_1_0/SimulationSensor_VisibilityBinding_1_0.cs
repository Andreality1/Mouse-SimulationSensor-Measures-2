#pragma warning disable 0414   // status fields are shown in the Inspector only (CS0414 "never used")
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// VisibilityBinding 1_0 - ADD-ON: links the "Main View Objects" check boxes of the simulation script to the
// measurements. Untick Show Lens on the camera's simulation script -> the lens disappears AND every measurement of
// the lens (Measurement T's, their number panels, rulers) disappears with it. Tick it again -> they come back.
//
// Nothing is written into the simulation script. This component READS its check boxes by name (showLens,
// showHousingWalls, ...), so it works with any version that has them (27_0 and later). A check box a version
// does not have counts as ticked.
//
// Which part each size belongs to: PartOf() below. A new size (SimulationSensor_Link_1_0.cs) goes there too.
//
// Add it once, anywhere (e.g. on "Sensor Measurements"). By default it handles every measurement in the scene.
// Only the drawing is switched (the renderers), so the measurements keep following the mouse while hidden.
[ExecuteAlways]
[DisallowMultipleComponent]
public class SimulationSensor_VisibilityBinding_1_0 : MonoBehaviour
{
    // The parts the simulation can hide, each with the name of its check box in the simulation script.
    public enum SimulationPart { Always, Surface, LedBody, Lens, LensHolder, PinholePlate, HousingWalls, ChipGlass, SiliconDie, SensorPlane }

    private static readonly Dictionary<SimulationPart, string> CheckBox = new Dictionary<SimulationPart, string>
    {
        { SimulationPart.Surface,      "showSurface" },
        { SimulationPart.LedBody,      "showLedBody" },
        { SimulationPart.Lens,         "showLens" },
        { SimulationPart.LensHolder,   "showLensHolder" },
        { SimulationPart.PinholePlate, "showHousingFloor" },
        { SimulationPart.HousingWalls, "showHousingWalls" },
        { SimulationPart.ChipGlass,    "showChipGlass" },
        { SimulationPart.SiliconDie,   "showSiliconDie" },
        { SimulationPart.SensorPlane,  "showSensorPlane" },
    };

    // The part a size belongs to: when that part is hidden, the size's measurements are hidden too.
    public static SimulationPart PartOf(SimulationMeasure m)
    {
        switch (m)
        {
            case SimulationMeasure.SurfaceToLens_a:
            case SimulationMeasure.LensToSurfaceGap:
            case SimulationMeasure.LensDiameter:
            case SimulationMeasure.LensCenterThickness:
            case SimulationMeasure.LensEdgeThickness:      return SimulationPart.Lens;

            case SimulationMeasure.PinholeDiameter:
            case SimulationMeasure.PinholePlateThickness:  return SimulationPart.PinholePlate;

            case SimulationMeasure.LensHolderWidthX:
            case SimulationMeasure.LensHolderDepthZ:
            case SimulationMeasure.LensHolderThickness:    return SimulationPart.LensHolder;

            case SimulationMeasure.HousingWidthX:
            case SimulationMeasure.HousingDepthZ:
            case SimulationMeasure.HousingHeight:
            case SimulationMeasure.HousingOutsideHeight:
            case SimulationMeasure.HousingWallThickness:
            case SimulationMeasure.ShieldBottomHeight:     return SimulationPart.HousingWalls;

            case SimulationMeasure.SensorToSurface_2a:
            case SimulationMeasure.SensorWidthX:
            case SimulationMeasure.SensorDepthZ:           return SimulationPart.SensorPlane;

            case SimulationMeasure.ChipGlassThickness:     return SimulationPart.ChipGlass;

            case SimulationMeasure.SurfaceToChipTop:
            case SimulationMeasure.ChipBodyWidthX:
            case SimulationMeasure.ChipBodyDepthZ:
            case SimulationMeasure.ChipHeight:             return SimulationPart.SiliconDie;

            case SimulationMeasure.LedWindowHeight:
            case SimulationMeasure.LedDistanceFromAxis:
            case SimulationMeasure.LedToSpot:
            case SimulationMeasure.LedBodyLength:
            case SimulationMeasure.LedBodyWidth:
            case SimulationMeasure.LedBodyHeight:          return SimulationPart.LedBody;

            case SimulationMeasure.FieldOfViewX:
            case SimulationMeasure.FieldOfViewZ:           return SimulationPart.Surface;

            default:                                       return SimulationPart.Always;
        }
    }

    [Tooltip("ON: hiding a part on the simulation script also hides its measurements. OFF: measurements always shown.")]
    [SerializeField] private bool followCheckBoxes = true;
    [Tooltip("ON: every measurement in the scene. OFF: only the ones under this GameObject.")]
    [SerializeField] private bool wholeScene = true;
    [Tooltip("Optional. Empty = the simulation is found by itself. Or drop any object carrying it (e.g. the camera).")]
    [SerializeField] private Object simulation;

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private string status;
    [SerializeField] private int measurementsFound;
    [SerializeField] private int measurementsHidden;

    private ISimulationSensor_1_0 _sim;
    private Object _simHint;
    private readonly Dictionary<System.Type, Dictionary<string, FieldInfo>> _fields = new Dictionary<System.Type, Dictionary<string, FieldInfo>>();
    private readonly List<KeyValuePair<Component, SimulationMeasure>> _items = new List<KeyValuePair<Component, SimulationMeasure>>();
    private float _nextScan = -1.0f;
    private int _lastHiddenMask = -1;
    private int _lastCount = -1;

    private void OnEnable() { _nextScan = -1.0f; _lastHiddenMask = -1; }

    // Shows everything again when the binding is switched off or removed.
    private void OnDisable()
    {
        foreach (var it in _items) SetDrawn(it.Key, true);
        SimulationSensorLink_1_0.OverlayChanged();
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

    // Reads one check box of the simulation script by name. Missing check box = ticked.
    private bool IsShown(ISimulationSensor_1_0 sim, SimulationPart part)
    {
        if (part == SimulationPart.Always || !CheckBox.TryGetValue(part, out string field)) return true;
        System.Type t = sim.GetType();
        if (!_fields.TryGetValue(t, out var byName)) { byName = new Dictionary<string, FieldInfo>(); _fields[t] = byName; }
        if (!byName.TryGetValue(field, out FieldInfo fi))
        {
            fi = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fi != null && fi.FieldType != typeof(bool)) fi = null;
            byName[field] = fi;
        }
        return fi == null || (bool)fi.GetValue(sim);
    }

    // Finds the measurements (Measurement T's, number panels, rulers). Done once a second, not every frame.
    private void Scan()
    {
        _items.Clear();
        IEnumerable<MeasureT_SimulationSensor_1_0> ts = wholeScene ? FindObjectsOfType<MeasureT_SimulationSensor_1_0>(true) : GetComponentsInChildren<MeasureT_SimulationSensor_1_0>(true);
        foreach (var t in ts) _items.Add(new KeyValuePair<Component, SimulationMeasure>(t, t.Measure));
        IEnumerable<NumberPanel_SimulationSensor_1_0> ps = wholeScene ? FindObjectsOfType<NumberPanel_SimulationSensor_1_0>(true) : GetComponentsInChildren<NumberPanel_SimulationSensor_1_0>(true);
        foreach (var p in ps) _items.Add(new KeyValuePair<Component, SimulationMeasure>(p, p.Measure));
        IEnumerable<Ruler_SimulationSensor_1_0> rs = wholeScene ? FindObjectsOfType<Ruler_SimulationSensor_1_0>(true) : GetComponentsInChildren<Ruler_SimulationSensor_1_0>(true);
        foreach (var r in rs) if (r.MeasuresSimulation) _items.Add(new KeyValuePair<Component, SimulationMeasure>(r, r.Measure));
        measurementsFound = _items.Count;
    }

    // Switches the drawing of one measurement. A T's renderers include its own number panel (a child of the T).
    private static void SetDrawn(Component c, bool on)
    {
        if (c == null) return;
        foreach (Renderer r in c.GetComponentsInChildren<Renderer>(true))
            if (r.enabled != on) r.enabled = on;
    }

    private void LateUpdate()
    {
        float now = Application.isPlaying ? Time.unscaledTime : (float)Time.realtimeSinceStartupAsDouble;
        if (now >= _nextScan) { Scan(); _nextScan = now + 1.0f; }

        ISimulationSensor_1_0 sim = Sim();
        if (sim == null) { status = "No simulation found: the camera needs an enabled simulation script (e.g. Main_SimulationSensor_31_0)."; return; }

        // which parts are hidden right now (one bit per part)
        int hiddenMask = 0;
        if (followCheckBoxes)
            foreach (SimulationPart p in CheckBox.Keys)
                if (!IsShown(sim, p)) hiddenMask |= 1 << (int)p;

        // Ruler and Measurement T rebuild their pieces every frame (new pieces start drawn), so apply every frame;
        // only the main-view restart waits for a real change.
        int hidden = 0;
        foreach (var it in _items)
        {
            bool on = (hiddenMask & (1 << (int)PartOf(it.Value))) == 0;
            SetDrawn(it.Key, on);
            if (!on) hidden++;
        }
        measurementsHidden = hidden;

        if (hiddenMask != _lastHiddenMask || _items.Count != _lastCount)
        {
            _lastHiddenMask = hiddenMask;
            _lastCount = _items.Count;
            SimulationSensorLink_1_0.OverlayChanged();   // the traced view restarts its average (no ghost of a hidden T)
        }

        var names = new List<string>();
        foreach (var kv in CheckBox) if ((hiddenMask & (1 << (int)kv.Key)) != 0) names.Add(kv.Key.ToString());
        status = !followCheckBoxes ? "Off: measurements are always shown."
               : names.Count == 0 ? "OK - every part is shown, so every measurement is shown."
               : "OK - hidden with their part: " + string.Join(", ", names) + ".";
    }
}
