using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Animation 1_0: plays the animations of a model (e.g. the Quaternius character) during Play.
//   - Animation: pick any of the model's animations from the list. Change it while playing to switch.
//   - Loop / Speed / Paused.
// It plays the clip directly (Unity Playables), so no Animator Controller has to be built or edited.
// It only moves the model's bones. How the model is drawn is unchanged (by Unity, placed by the depth buffer).
//
// Add it: select the model in the Hierarchy > right-click > Simulation Sensor > Play Animations on Selected
// (the Add Animated Model command adds it by itself).
[DisallowMultipleComponent]
public class SimulationSensor_Animation_1_0 : MonoBehaviour
{
    [Tooltip("The model's animations. Filled by itself from the model file (right-click the component > Find Animations to refill).")]
    [SerializeField] private AnimationClip[] clips = new AnimationClip[0];
    [Tooltip("Which animation plays (position in the list above).")]
    [SerializeField] private int selected = 0;
    [Tooltip("ON: the animation starts again when it ends. OFF: it stops on its last pose.")]
    [SerializeField] private bool loop = true;
    [Tooltip("1 = normal speed, 0.5 = half speed, 2 = double.")]
    [SerializeField, Range(0.0f, 3.0f)] private float speed = 1.0f;
    [SerializeField] private bool paused = false;

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private string playing;
    [SerializeField] private float timeSeconds;
    [SerializeField] private float lengthSeconds;

    private PlayableGraph _graph;
    private AnimationClipPlayable _clipPlayable;
    private AnimationPlayableOutput _output;
    private int _playingIndex = -1;
    private Animator _animator;

    public AnimationClip[] Clips => clips;
    public int Selected { get { return selected; } set { selected = value; } }

    // Short name for the list: "Armature|Idle_Loop" -> "Idle_Loop"
    public static string NiceName(AnimationClip c)
    {
        if (c == null) return "(empty)";
        int bar = c.name.LastIndexOf('|');
        return bar >= 0 ? c.name.Substring(bar + 1) : c.name;
    }

    private void OnEnable()
    {
        _animator = GetComponentInChildren<Animator>();
        if (_animator == null) _animator = gameObject.AddComponent<Animator>();
        _animator.applyRootMotion = false;                              // the model stays where it is placed
        _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _animator.runtimeAnimatorController = null;                     // this component drives the bones (Play only)
        _graph = PlayableGraph.Create("SimulationSensor Animation");
        _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        _output = AnimationPlayableOutput.Create(_graph, "Animation", _animator);
        _playingIndex = -1;
    }

    private void OnDisable()
    {
        if (_graph.IsValid()) _graph.Destroy();
        _playingIndex = -1;
    }

    private void Update()
    {
        if (!_graph.IsValid()) return;
        if (clips == null || clips.Length == 0) { playing = "No animations in the list: right-click this component > Find Animations."; return; }
        selected = Mathf.Clamp(selected, 0, clips.Length - 1);
        AnimationClip clip = clips[selected];
        if (clip == null) { playing = "Entry " + selected + " of the list is empty."; return; }

        if (selected != _playingIndex)   // start (or switch to) the chosen animation
        {
            if (_clipPlayable.IsValid()) _clipPlayable.Destroy();
            _clipPlayable = AnimationClipPlayable.Create(_graph, clip);
            _output.SetSourcePlayable(_clipPlayable);
            _graph.Play();
            _playingIndex = selected;
        }

        _clipPlayable.SetSpeed(paused ? 0.0 : speed);
        double t = _clipPlayable.GetTime();
        if (clip.length > 0.0f && t >= clip.length)
        {
            if (loop) { t %= clip.length; _clipPlayable.SetTime(t); }     // also loops clips not marked as looping
            else                                                           // hold the last pose
            {
                t = clip.length;
                _clipPlayable.SetTime(clip.length - 1e-4);
                _clipPlayable.SetSpeed(0.0);
            }
        }
        timeSeconds = (float)t;
        lengthSeconds = clip.length;
        playing = NiceName(clip) + (paused ? "  (paused)" : "");
    }

#if UNITY_EDITOR
    private void Reset() { FindAnimations(); }

    // Fills the list from the model file this object came from, and picks an Idle animation if there is one.
    [ContextMenu("Find Animations")]
    public void FindAnimations()
    {
        GameObject src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(gameObject);
        string path = src != null ? AssetDatabase.GetAssetPath(src) : null;
        if (string.IsNullOrEmpty(path))
        {
            // not placed from a model file: look at the meshes it uses
            foreach (SkinnedMeshRenderer r in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.sharedMesh != null) { path = AssetDatabase.GetAssetPath(r.sharedMesh); if (!string.IsNullOrEmpty(path)) break; }
        }
        if (string.IsNullOrEmpty(path)) return;

        var found = new System.Collections.Generic.List<AnimationClip>();
        foreach (Object a in AssetDatabase.LoadAllAssetsAtPath(path))
            if (a is AnimationClip c && !c.name.StartsWith("__preview__")) found.Add(c);
        found.Sort((x, y) => string.CompareOrdinal(NiceName(x), NiceName(y)));
        if (found.Count == 0) return;
        Undo.RecordObject(this, "Find Animations");
        clips = found.ToArray();
        selected = 0;
        for (int i = 0; i < clips.Length; i++)
            if (NiceName(clips[i]) == "Idle_Loop") { selected = i; break; }
        EditorUtility.SetDirty(this);
    }

    [MenuItem("GameObject/Simulation Sensor/Play Animations on Selected", false, 32)]
    private static void AddToSelected()
    {
        foreach (GameObject go in Selection.gameObjects)
        {
            var a = go.GetComponent<SimulationSensor_Animation_1_0>();
            if (a == null) a = Undo.AddComponent<SimulationSensor_Animation_1_0>(go);
            if (a.clips == null || a.clips.Length == 0) a.FindAnimations();
        }
    }
#endif
}

#if UNITY_EDITOR
// Inspector: the Animation box is a dropdown of the clip names, with Previous / Next buttons.
[CustomEditor(typeof(SimulationSensor_Animation_1_0))]
public class SimulationSensor_AnimationEditor_1_0 : Editor
{
    public override void OnInspectorGUI()
    {
        var t = (SimulationSensor_Animation_1_0)target;
        serializedObject.Update();
        SerializedProperty sel = serializedObject.FindProperty("selected");
        int n = t.Clips != null ? t.Clips.Length : 0;
        if (n > 0)
        {
            string[] names = new string[n];
            for (int i = 0; i < n; i++) names[i] = SimulationSensor_Animation_1_0.NiceName(t.Clips[i]);
            sel.intValue = EditorGUILayout.Popup("Animation", Mathf.Clamp(sel.intValue, 0, n - 1), names);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("< Previous")) sel.intValue = (sel.intValue - 1 + n) % n;
            if (GUILayout.Button("Next >")) sel.intValue = (sel.intValue + 1) % n;
            EditorGUILayout.EndHorizontal();
        }
        else
        {
            EditorGUILayout.HelpBox("No animations found yet.", MessageType.Info);
            if (GUILayout.Button("Find Animations")) t.FindAnimations();
        }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("loop"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("speed"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("paused"));
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("playing"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("timeSeconds"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("lengthSeconds"));
        }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("clips"), new GUIContent("All Animations (" + n + ")"), true);
        serializedObject.ApplyModifiedProperties();
        if (Application.isPlaying) Repaint();   // keeps the time moving in the Inspector
    }
}
#endif
