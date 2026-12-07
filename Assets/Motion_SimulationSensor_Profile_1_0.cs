using UnityEngine;

// Mouse motion profile: where the mouse sits on the surface, over time (mm, X and Z).
// Make one: right-click in the Project panel > Create > Mouse Motion > Profile.
// Put it in the Main script's "Mouse Motion" slot. Empty slot = Static at the origin.
//
// Modes:
//   Static   - the mouse stays at Start XZ.
//   Linear   - sine back and forth along Amplitude (X, Z), at Frequency Hz.
//   Circular - a circle of radius Amplitude.X around Start XZ, at Frequency Hz.
//   Curves   - Curve X and Curve Z give the offset from Start XZ, over Duration seconds.
//              Edit them in the Inspector like any Unity curve. Loop repeats them.
[CreateAssetMenu(fileName = "Motion_Static", menuName = "Mouse Motion/Profile")]
public class Motion_SimulationSensor_Profile_1_0 : ScriptableObject
{
    public enum Mode { Static, Linear, Circular, Curves }

    [Header("Mode")]
    [Tooltip("How the mouse moves.")]
    [SerializeField] private Mode mode = Mode.Static;
    [Tooltip("Where the mouse starts, on the surface (mm, X and Z). Used by every mode.")]
    [SerializeField] private Vector2 startXZ = Vector2.zero;

    [Header("Linear / Circular (mm)")]
    [Tooltip("Linear: swing size along X and Z. Circular: X = radius.")]
    [SerializeField] private Vector2 amplitude = new Vector2(1.0f, 0.0f);
    [Tooltip("How many back-and-forth or round trips per second.")]
    [SerializeField, Min(0.0f)] private float frequencyHz = 0.25f;

    [Header("Curves (mm, offset from Start XZ)")]
    [Tooltip("Offset along X (mm) over time. Time runs from 0 to Duration seconds.")]
    [SerializeField] private AnimationCurve curveX = AnimationCurve.Linear(0.0f, 0.0f, 1.0f, 0.0f);
    [Tooltip("Offset along Z (mm) over time.")]
    [SerializeField] private AnimationCurve curveZ = AnimationCurve.Linear(0.0f, 0.0f, 1.0f, 0.0f);
    [Tooltip("Length of the curves in seconds.")]
    [SerializeField, Min(0.01f)] private float durationSeconds = 4.0f;
    [Tooltip("ON: the curves repeat after Duration. OFF: the mouse stops at the last value.")]
    [SerializeField] private bool loop = true;

    // Mouse position in mm at time t (seconds).
    public Vector2 Evaluate(float t)
    {
        switch (mode)
        {
            case Mode.Linear:
            {
                float w = 2.0f * Mathf.PI * frequencyHz;
                return startXZ + amplitude * Mathf.Sin(w * t);
            }
            case Mode.Circular:
            {
                float w = 2.0f * Mathf.PI * frequencyHz;
                return startXZ + new Vector2(Mathf.Cos(w * t), Mathf.Sin(w * t)) * amplitude.x;
            }
            case Mode.Curves:
            {
                float d = Mathf.Max(durationSeconds, 0.01f);
                float tc = loop ? Mathf.Repeat(t, d) : Mathf.Min(t, d);
                return startXZ + new Vector2(curveX.Evaluate(tc), curveZ.Evaluate(tc));
            }
            default:
                return startXZ;
        }
    }

    public Vector2 StartXZ => startXZ;
}
