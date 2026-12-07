using UnityEngine;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.Timeline;
#endif

// Motion 1_0: moves this GameObject by three rules that you set in this component:
//   1. PATH  - a cubic Bezier curve through the points you list: anchor, handle, handle, anchor, handle, handle, anchor...
//   2. FADE  - blends the object in and out. Needs the Dither Fade material (right-click the component > Use Dither Fade Material).
//   3. SCALE - size keys over time. The size changes smoothly between the keys.
// The clock is the Sensor Timeline: scrub it in the Timeline window, or press Play. Without a Timeline, Play time is used,
// and in Edit mode the Preview Seconds value. The Status box shows the time, position, fade and size used right now.
// Do not put this on a GameObject that also has Simulation Sensor Object: both would set its position.
[ExecuteAlways]
[DisallowMultipleComponent]
public class SimulationSensor_Motion_1_0 : MonoBehaviour
{
    private const int PathSteps = 64;   // samples per Bezier segment (gives an even speed along the curve)

    [System.Serializable]
    public struct ScaleKey
    {
        [Tooltip("Time in seconds on the Sensor Timeline.")]
        public float timeSec;
        [Tooltip("Size at this time (x, y, z). 1, 1, 1 = as imported.")]
        public Vector3 scale;
    }

    [Header("Clock")]
    [Tooltip("The Sensor Timeline. Found by name when empty. Its time drives this object.")]
    [SerializeField] private PlayableDirector timeline;
    [Tooltip("Edit mode with no Timeline: the time shown in the Scene view.")]
    [SerializeField, Min(0.0f)] private float previewSeconds = 0.0f;

    [Header("1. Path (Bezier, Unity units; 1 unit = 10 mm)")]
    [Tooltip("On: the path moves the object. Off: the object stays where it is.")]
    [SerializeField] private bool usePath = true;
    [Tooltip("Points in order: anchor, handle, handle, anchor, handle, handle, anchor... Use 4, 7, 10... points. The object goes from anchor to anchor.")]
    [SerializeField] private Vector3[] pathPoints = new Vector3[0];
    [Tooltip("Second when the object leaves the first point. Before this it waits there.")]
    [SerializeField] private float pathStartSec = 0.0f;
    [Tooltip("Second when the object reaches the last point. After this it waits there.")]
    [SerializeField] private float pathEndSec = 4.0f;
    [Tooltip("Speed over the time, from 0 (start) to 1 (end). Straight line = even speed. An S-curve = slow start and end.")]
    [SerializeField] private AnimationCurve pathSpeed = AnimationCurve.Linear(0.0f, 0.0f, 1.0f, 1.0f);

    [Header("2. Fade (0 = gone, 1 = full)")]
    [Tooltip("On: the object fades in and out at the times below. Needs the Dither Fade material.")]
    [SerializeField] private bool useFade = false;
    [Tooltip("Fade in: from the first time to the second, the object goes from gone to full.")]
    [SerializeField] private float fadeInStartSec = 0.0f;
    [SerializeField] private float fadeInEndSec = 1.0f;
    [Tooltip("Fade out: from the first time to the second, the object goes from full to gone.")]
    [SerializeField] private float fadeOutStartSec = 4.0f;
    [SerializeField] private float fadeOutEndSec = 5.0f;

    [Header("3. Scale (size keys, smooth between them)")]
    [Tooltip("On: the size follows the keys below. Off, or no keys: the object keeps its own size.")]
    [SerializeField] private bool useScale = false;
    [Tooltip("Keys in time order. Before the first key the object has the first key's size; after the last key, the last key's size.")]
    [SerializeField] private ScaleKey[] scaleKeys = new ScaleKey[0];

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private string status;
    [SerializeField] private float timeNow;
    [SerializeField] private float fadeNow;
    [SerializeField] private Vector3 positionNow;
    [SerializeField] private Vector3 scaleNow;

    private Renderer[] _renderers;
    private MaterialPropertyBlock _block;
    private Vector3 _lastPos, _lastScale;
    private float _lastFade;
    private bool _hasLast;
    private float _playStart;
    private Vector3[] _poly;   // the path as a fine polyline, reused every frame
    private float[] _cum;      // distance along _poly at each point

    private bool PathValid => pathPoints != null && pathPoints.Length >= 4 && (pathPoints.Length - 1) % 3 == 0;

    private void OnEnable()
    {
        _playStart = Time.time;
        _hasLast = false;
        _renderers = GetComponentsInChildren<Renderer>(true);
        if (timeline == null) timeline = FindTimeline();
        if (GetComponent<SimulationSensor_Object_1_0>() != null)
            Debug.LogWarning(name + ": Motion and Simulation Sensor Object both move this object. Remove one of them.", this);
    }

    // Unity calls this when the component is added: a straight path starts from where the object is now.
    private void Reset()
    {
        if (pathPoints == null || pathPoints.Length < 4) MakeStarterPath();
    }

    private void OnDisable()
    {
        if (_renderers != null) SetFade(1.0f);   // leave the object fully drawn
    }

    private void LateUpdate()
    {
        ApplyAt(ClockSeconds());
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Inspector edits show at once in Edit mode (after Unity finishes the change).
        if (!Application.isPlaying)
            EditorApplication.delayCall += () => { if (this != null) ApplyAt(ClockSeconds()); };
    }
#endif

    private static PlayableDirector FindTimeline()
    {
        GameObject go = GameObject.Find("Sensor Timeline");
        return go != null ? go.GetComponent<PlayableDirector>() : null;
    }

    // Seconds on the clock. Playing: the time since Play started, so the Timeline's length never cuts a move short.
    // Editing: the Sensor Timeline (scrub it), else the Preview Seconds value.
    private float ClockSeconds()
    {
        if (Application.isPlaying) return Time.time - _playStart;
        if (timeline != null) return (float)timeline.time;
        return previewSeconds;
    }

    // Puts the object where the three rules say at time t (seconds). Restarts the main view when something changed.
    public void ApplyAt(float t)
    {
        if (_renderers == null) _renderers = GetComponentsInChildren<Renderer>(true);

        Vector3 pos = transform.position;
        if (usePath && PathValid) pos = PointOnPath(t);
        float fade = useFade ? FadeAt(t) : 1.0f;
        Vector3 scale = transform.localScale;
        if (useScale && scaleKeys != null && scaleKeys.Length > 0) scale = ScaleAt(t);

        if (transform.position != pos) transform.position = pos;
        if (transform.localScale != scale) transform.localScale = scale;
        SetFade(fade);

        timeNow = t;
        positionNow = pos;
        scaleNow = scale;
        fadeNow = fade;

        bool changed = !_hasLast || pos != _lastPos || scale != _lastScale || !Mathf.Approximately(fade, _lastFade);
        if (!changed) return;
        _hasLast = true;
        _lastPos = pos;
        _lastScale = scale;
        _lastFade = fade;
        SimulationSensorLink_1_0.OverlayChanged();   // the main view restarts its average (no trail)
        status = BuildStatus(t);
    }

    private string BuildStatus(float t)
    {
        string s = "t " + t.ToString("0.00") + " s";
        if (usePath && !PathValid) s += "  |  path needs 4, 7, 10... points";
        if (useFade && !HasFadeMaterial()) s += "  |  fade: right-click the component > Use Dither Fade Material";
        return s;
    }

    private bool HasFadeMaterial()
    {
        foreach (Renderer r in _renderers)
            if (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Fade")) return true;
        return false;
    }

    // ---- 1. Path -------------------------------------------------------------------------------------------

    // Position on the path at time t. Time becomes a 0..1 fraction, the speed curve reshapes it, and the
    // fraction is measured along the curve, so the object moves at an even speed where the curve is.
    private Vector3 PointOnPath(float t)
    {
        float span = Mathf.Max(pathEndSec - pathStartSec, 1e-4f);
        float f = Mathf.Clamp01((t - pathStartSec) / span);
        f = Mathf.Clamp01(pathSpeed.Evaluate(f));

        BuildPolyline();
        float total = _cum[_cum.Length - 1];
        if (total <= 1e-6f) return pathPoints[0];

        float d = f * total;
        int lo = 0, hi = _cum.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (_cum[mid] <= d) lo = mid; else hi = mid;
        }
        float seg = _cum[hi] - _cum[lo];
        float a = seg > 1e-9f ? (d - _cum[lo]) / seg : 0.0f;
        return Vector3.Lerp(_poly[lo], _poly[hi], a);
    }

    private void BuildPolyline()
    {
        int segments = (pathPoints.Length - 1) / 3;
        int n = segments * PathSteps;
        if (_poly == null || _poly.Length != n + 1)
        {
            _poly = new Vector3[n + 1];
            _cum = new float[n + 1];
        }
        _poly[0] = pathPoints[0];
        int k = 0;
        for (int s = 0; s < segments; s++)
        {
            Vector3 p0 = pathPoints[3 * s], p1 = pathPoints[3 * s + 1], p2 = pathPoints[3 * s + 2], p3 = pathPoints[3 * s + 3];
            for (int i = 1; i <= PathSteps; i++)
            {
                k++;
                _poly[k] = Bezier(p0, p1, p2, p3, i / (float)PathSteps);
            }
        }
        _cum[0] = 0.0f;
        for (int i = 1; i <= n; i++) _cum[i] = _cum[i - 1] + Vector3.Distance(_poly[i - 1], _poly[i]);
    }

    private static Vector3 Bezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float v = 1.0f - u;
        return v * v * v * p0 + 3.0f * v * v * u * p1 + 3.0f * v * u * u * p2 + u * u * u * p3;
    }

    // ---- 2. Fade -------------------------------------------------------------------------------------------

    // 0..1: fades in between the fade-in times, and out between the fade-out times.
    private float FadeAt(float t)
    {
        float inA = Smooth01(fadeInStartSec, fadeInEndSec, t);    // 0 before the start, 1 after the end
        float outA = Smooth01(fadeOutStartSec, fadeOutEndSec, t);
        return inA * (1.0f - outA);
    }

    private static float Smooth01(float a, float b, float t)
    {
        if (b <= a) return t >= a ? 1.0f : 0.0f;   // no ramp: a sudden step
        float x = Mathf.Clamp01((t - a) / (b - a));
        return x * x * (3.0f - 2.0f * x);
    }

    // Sets _Fade on every renderer of this object, without changing the material asset.
    private void SetFade(float fade)
    {
        if (_block == null) _block = new MaterialPropertyBlock();
        foreach (Renderer r in _renderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(_block);
            _block.SetFloat("_Fade", fade);
            r.SetPropertyBlock(_block);
        }
    }

    // ---- 3. Scale ------------------------------------------------------------------------------------------

    // Size at time t: smooth between the keys (keys must be in time order), held before the first and after the last.
    private Vector3 ScaleAt(float t)
    {
        ScaleKey[] k = scaleKeys;
        if (t <= k[0].timeSec) return k[0].scale;
        if (t >= k[k.Length - 1].timeSec) return k[k.Length - 1].scale;
        for (int i = 0; i < k.Length - 1; i++)
        {
            if (t < k[i + 1].timeSec)
            {
                float span = k[i + 1].timeSec - k[i].timeSec;
                float x = span > 1e-6f ? (t - k[i].timeSec) / span : 1.0f;
                x = x * x * (3.0f - 2.0f * x);
                return Vector3.Lerp(k[i].scale, k[i + 1].scale, x);
            }
        }
        return k[k.Length - 1].scale;
    }

    // ---- Helpers for other tools -------------------------------------------------------------------------

    // The last second this object needs on the timeline (path end, fade end, last scale key).
    public float LastEventSeconds()
    {
        float end = 0.0f;
        if (usePath) end = Mathf.Max(end, pathEndSec);
        if (useFade) end = Mathf.Max(end, Mathf.Max(fadeInEndSec, fadeOutEndSec));
        if (useScale && scaleKeys != null)
        {
            foreach (ScaleKey key in scaleKeys) end = Mathf.Max(end, key.timeSec);
        }
        return end;
    }

    // ---- Right-click menu on the component -------------------------------------------------------------

    [ContextMenu("Find Sensor Timeline")]
    private void FindTimelineNow()
    {
        timeline = FindTimeline();
        ApplyAt(ClockSeconds());
    }

    [ContextMenu("Path: make a straight starter path from here")]
    private void MakeStarterPath()
    {
        Vector3 p0 = transform.position;
        pathPoints = new Vector3[]
        {
            p0, p0 + new Vector3(1.0f, 0.0f, 0.0f), p0 + new Vector3(2.0f, 0.0f, 0.0f), p0 + new Vector3(3.0f, 0.0f, 0.0f)
        };
#if UNITY_EDITOR
        EditorUtility.SetDirty(this);
#endif
        ApplyAt(ClockSeconds());
    }

    [ContextMenu("Use Dither Fade Material")]
    private void UseDitherFadeMaterial()
    {
#if UNITY_EDITOR
        Shader fade = Shader.Find("SimulationSensor/Dither Fade 1_0");
        if (fade == null)
        {
            Debug.LogError("Dither Fade shader not found. Check that DitherFade_SimulationSensor_1_0.shader is in the project.", this);
            return;
        }
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogError(name + " has no Renderer (no mesh to fade).", this);
            return;
        }
        string folder = "Assets/SimulationSensor_AddOn_1_0/Materials";
        foreach (Renderer r in renderers)
        {
            Material source = r.sharedMaterial;
            Material mat = new Material(fade);
            if (source != null) mat.CopyPropertiesFromMaterial(source);   // color, texture, metallic, smoothness
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + "_" + r.name + "_DitherFade.mat");
            AssetDatabase.CreateAsset(mat, path);
            Undo.RecordObject(r, "Use Dither Fade Material");
            r.sharedMaterial = mat;
            EditorUtility.SetDirty(r);
        }
        Debug.Log("Dither Fade material set on " + name + " (saved in " + folder + ").", this);
#endif
    }

    // ---- Bake: the path as ordinary keyframes (an AnimationClip you can open in the Animation or Timeline window) ----

    // Writes the path into an AnimationClip: a key every 0.1 s, with the position as local values.
    // Use the clip on an Animation track. Turn Use Path off on this component, or the code will move the object too.
    [ContextMenu("Path: bake to keyframes (AnimationClip)")]
    public void BakePathToClip()
    {
#if UNITY_EDITOR
        if (!PathValid)
        {
            Debug.LogError(name + ": the path needs 4, 7, 10... points before it can be baked.", this);
            return;
        }

        const float step = 0.1f;
        float end = Mathf.Max(pathEndSec, 0.0f);
        System.Collections.Generic.List<float> times = new System.Collections.Generic.List<float>();
        for (float t = 0.0f; t < end; t += step) times.Add(t);
        times.Add(end);
        int n = times.Count;

        float[] xs = new float[n];
        float[] ys = new float[n];
        float[] zs = new float[n];
        Transform parent = transform.parent;
        for (int i = 0; i < n; i++)
        {
            Vector3 world = PointOnPath(times[i]);
            Vector3 local = parent != null ? parent.InverseTransformPoint(world) : world;
            xs[i] = local.x;
            ys[i] = local.y;
            zs[i] = local.z;
        }

        float[] timeArray = times.ToArray();
        AnimationClip clip = new AnimationClip();
        clip.frameRate = 30.0f;
        clip.legacy = false;
        clip.SetCurve("", typeof(Transform), "m_LocalPosition.x", CurveFromSamples(timeArray, xs));
        clip.SetCurve("", typeof(Transform), "m_LocalPosition.y", CurveFromSamples(timeArray, ys));
        clip.SetCurve("", typeof(Transform), "m_LocalPosition.z", CurveFromSamples(timeArray, zs));

        string folder = "Assets/SimulationSensor_AddOn_1_0/Clips";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets/SimulationSensor_AddOn_1_0", "Clips");
        string assetPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + "_Path.anim");
        AssetDatabase.CreateAsset(clip, assetPath);
        AssetDatabase.SaveAssets();
        Debug.Log(name + ": path baked to " + assetPath + " (" + n + " keys, " + end.ToString("0.0") + " s).", this);
#endif
    }

    // Keys with tangents taken from the neighbouring samples, so the curve follows the samples smoothly.
    private static AnimationCurve CurveFromSamples(float[] times, float[] values)
    {
        int n = times.Length;
        Keyframe[] keys = new Keyframe[n];
        for (int i = 0; i < n; i++)
        {
            int a = Mathf.Max(i - 1, 0);
            int b = Mathf.Min(i + 1, n - 1);
            float dt = times[b] - times[a];
            float slope = dt > 1e-6f ? (values[b] - values[a]) / dt : 0.0f;
            keys[i] = new Keyframe(times[i], values[i], slope, slope);
        }
        return new AnimationCurve(keys);
    }

    // ---- Gizmos: the path in the Scene view ----------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        if (!usePath || !PathValid) return;
        int segments = (pathPoints.Length - 1) / 3;
        for (int s = 0; s < segments; s++)
        {
            Vector3 p0 = pathPoints[3 * s], p1 = pathPoints[3 * s + 1], p2 = pathPoints[3 * s + 2], p3 = pathPoints[3 * s + 3];
            Gizmos.color = new Color(1.0f, 0.9f, 0.2f, 0.5f);
            Gizmos.DrawLine(p0, p1);   // handles
            Gizmos.DrawLine(p3, p2);
            Gizmos.color = Color.yellow;
            Vector3 prev = p0;
            for (int i = 1; i <= 24; i++)
            {
                Vector3 q = Bezier(p0, p1, p2, p3, i / 24.0f);
                Gizmos.DrawLine(prev, q);
                prev = q;
            }
        }
        Gizmos.color = Color.white;
        for (int i = 0; i < pathPoints.Length; i++)
        {
            float radius = 0.05f;
#if UNITY_EDITOR
            radius = UnityEditor.HandleUtility.GetHandleSize(pathPoints[i]) * 0.04f;
#endif
            Gizmos.DrawWireSphere(pathPoints[i], radius);
        }
    }
}

#if UNITY_EDITOR
// GameObject > Simulation Sensor > Fit Sensor Timeline to Motions: makes the Sensor Timeline as long as the longest motion.
public static class SimulationSensor_MotionMenu_1_0
{
    [MenuItem("GameObject/Simulation Sensor/Fit Sensor Timeline to Motions", false, 34)]
    private static void FitTimeline()
    {
        float end = 0.0f;
        int count = 0;
        foreach (SimulationSensor_Motion_1_0 m in UnityEngine.Object.FindObjectsOfType<SimulationSensor_Motion_1_0>())
        {
            end = Mathf.Max(end, m.LastEventSeconds());
            count++;
        }

        GameObject host = GameObject.Find("Sensor Timeline");
        PlayableDirector director = host != null ? host.GetComponent<PlayableDirector>() : null;
        TimelineAsset asset = director != null ? director.playableAsset as TimelineAsset : null;
        if (asset == null)
        {
            EditorUtility.DisplayDialog("Fit Sensor Timeline", "Make the Sensor Timeline first: GameObject > Simulation Sensor > Timeline for Selected.", "OK");
            return;
        }

        asset.durationMode = TimelineAsset.DurationMode.FixedLength;
        asset.fixedDuration = end + 1.0;   // one second after the last event
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Debug.Log("Sensor Timeline set to " + (end + 1.0).ToString("0.0") + " s for " + count + " motion(s).");
    }
}
#endif
