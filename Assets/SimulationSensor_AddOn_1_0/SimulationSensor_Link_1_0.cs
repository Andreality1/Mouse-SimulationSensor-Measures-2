using UnityEngine;

// Link 1_0: the shared "plug" between the simulation and the things drawn inside it (SimulationSensor_Object_1_0, rulers).
// Nothing here names a version of the simulation. Any simulation script (Main_SimulationSensor_22_0, a future 23_0,
// or a script with a completely different name) works with every ruler as long as its class line ends with
//     : MonoBehaviour, ISimulationSensor_1_0
// and it has the five members below. Rulers find it by themselves, or you drag ANY object that carries it
// (the camera GameObject, or the component itself) into their Simulation box.

// The simulation sizes a ruler or a number panel can show. New entries go at the END (the order is saved in scenes).
public enum SimulationMeasure
{
    SurfaceToLens_a, SensorToSurface_2a, LensToSurfaceGap, SurfaceToChipTop,
    LensDiameter, SensorWidthX, SensorDepthZ, FieldOfViewX, FieldOfViewZ,
    HousingWidthX, HousingDepthZ, HousingHeight, ShieldBottomHeight,
    LedWindowHeight, LedDistanceFromAxis, LedToSpot,
    LedBodyLength, LedBodyWidth, LedBodyHeight,     // LED body sides (datasheet 3.20 x 1.60 x 1.10)
    // 31_0: every part of the sensor
    LensCenterThickness, LensEdgeThickness,                         // lens
    PinholeDiameter, PinholePlateThickness,                         // pinhole plate (housing floor)
    LensHolderWidthX, LensHolderDepthZ, LensHolderThickness,        // lens holder plate
    HousingWallThickness, HousingOutsideHeight,                     // housing outside
    ChipBodyWidthX, ChipBodyDepthZ, ChipHeight, ChipGlassThickness  // chip (PAW3220)
}

public interface ISimulationSensor_1_0
{
    // Camera that draws the path-traced view (labels turn toward it).
    Camera ViewCamera { get; }

    // Paper spot under the lens center, scene mm (scene units x 10).
    Vector3 SensorAxisSpotMM { get; }

    // End points of a simulation size (scene mm). Returns a short name for the label.
    string GetMeasurement(SimulationMeasure m, out Vector3 a, out Vector3 b);

    // Direction that points AWAY from the part a size belongs to (unit length), so a label can sit outside it.
    // Vector3.zero = no preference (the label uses its own direction).
    Vector3 GetMeasurementOutward(SimulationMeasure m);

    // True while GameObjects are being mixed into the traced view (switched on and the depth buffer found).
    bool GameObjectsActive { get; }
}

public static class SimulationSensorLink_1_0
{
    // Goes up whenever a GameObject shown in the scene changes (an object moved, a ruler changed).
    // The simulation compares it each frame and restarts the main-view average, so nothing leaves a trail.
    public static int OverlayVersion { get; private set; }
    public static void OverlayChanged() { OverlayVersion++; }

    // Finds the simulation from whatever was dropped in a box:
    //   - a component that is the simulation     -> it
    //   - a GameObject or any other component    -> the simulation on that GameObject (or its parents / children)
    //   - nothing, or nothing found there        -> the first enabled simulation in the scene
    public static ISimulationSensor_1_0 Find(Object hint)
    {
        ISimulationSensor_1_0 s = FromHint(hint);
        if (!IsGone(s)) return s;
        foreach (MonoBehaviour mb in Object.FindObjectsOfType<MonoBehaviour>())
            if (mb is ISimulationSensor_1_0 found && mb.isActiveAndEnabled) return found;
        return null;
    }

    private static ISimulationSensor_1_0 FromHint(Object hint)
    {
        if (hint == null) return null;
        if (hint is ISimulationSensor_1_0 direct) return direct;
        GameObject go = hint as GameObject;
        if (go == null && hint is Component c) go = c.gameObject;
        if (go == null) return null;
        // explicit checks, not ??: Unity's "missing" objects are not C# null
        ISimulationSensor_1_0 s = go.GetComponent<ISimulationSensor_1_0>();
        if (IsGone(s)) s = go.GetComponentInParent<ISimulationSensor_1_0>();
        if (IsGone(s)) s = go.GetComponentInChildren<ISimulationSensor_1_0>();
        return IsGone(s) ? null : s;
    }

    // True if a found simulation was destroyed or removed (Unity objects compare to null after Destroy).
    public static bool IsGone(ISimulationSensor_1_0 s)
    {
        return s == null || (s as Object) == null;
    }
}
