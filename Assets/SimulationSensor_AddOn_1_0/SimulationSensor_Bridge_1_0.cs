#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Bridge 1_0: the "Confirm Changes" window. Changes to the scene (new objects in the Hierarchy, new values in the
// Inspector) are written as a list into a request file. This window shows that list, with the value each parameter
// has NOW and the value it would get. NOTHING changes until you click Confirm. Every confirmed change can be undone
// with Ctrl+Z, and a result file records what was applied, skipped or failed.
//
//   Open it:       top menu  Simulation Sensor > Confirm Changes   (it also opens by itself when a new request arrives)
//   Request file:  <project folder>/SimulationSensor_Request.json      (written by Claude, or by hand)
//   Result file:   <project folder>/SimulationSensor_Result.txt        (written here after Confirm / Reject)
//
// Request format:  { "title": "...", "changes": [ { "op": "...", ... }, ... ] }
//   op "create"     name, shape (Cube | Sphere | Cylinder | Capsule | Empty | LetterPanel), positionMM, sizeMM, rotationDeg, followSensor
//                   shape NumberPanel: name, value = the simulation size to show (e.g. LedBodyLength); it places itself
//                   shape MeasureT:    name, value = the simulation size; two prisms (bar along the side + stem to its panel)
//   op "model"      file (model path under Assets), name, heightMM, positionMM, animation
//   op "set"        target (object name), positionMM, sizeMM, rotationDeg, followSensor, animation
//   op "component"  target, component (script name): adds that component
//   op "field"      target, component, field, value: sets one Inspector parameter
//                   (value as text: 12.5 | true | Name of an enum entry | 1,2,3 for vectors and colors | Assets/... for files)
//   op "delete"     target
//   op "sensorMeasurements"   adds a measurement T (with its number panel) for every part of the sensor, grouped by part
//   op "importTmpEssentials"   imports TextMeshPro's default font and shaders (needed once for TextMeshPro text)
//   every change may have a "note" (shown under it).
public class SimulationSensor_Bridge_1_0 : EditorWindow
{
    [Serializable]
    public class Change
    {
        public string op, name, target, shape, file, component, field, value, animation, followSensor, note;
        public float[] positionMM, sizeMM, rotationDeg;
        public float heightMM;
    }

    [Serializable]
    public class RequestFile
    {
        public string title;
        public Change[] changes;
    }

    private const float MmToUnit = 0.1f;
    private static string Root => Path.GetDirectoryName(Application.dataPath);
    private static string RequestPath => Path.Combine(Root, "SimulationSensor_Request.json");
    private static string ResultPath => Path.Combine(Root, "SimulationSensor_Result.txt");

    private RequestFile _req;
    private bool[] _tick;
    private string _loadError;
    private string _lastResult;
    private long _loadedStamp;
    private Vector2 _scroll;

    // ---------- opening ----------
    [MenuItem("Simulation Sensor/Confirm Changes", false, 0)]
    public static void Open()
    {
        var w = GetWindow<SimulationSensor_Bridge_1_0>(false, "Confirm Changes", true);
        w.minSize = new Vector2(460, 260);
        w.Load();
        w.Show();
    }

    // Looks for a new request once a second; opens the window when one arrives.
    [InitializeOnLoadMethod]
    private static void Watch()
    {
        double next = 0.0;
        EditorApplication.update += () =>
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 1.0;
            if (!File.Exists(RequestPath)) return;
            string stamp = File.GetLastWriteTimeUtc(RequestPath).Ticks.ToString();
            if (SessionState.GetString("SimSensorBridgeSeen", "") == stamp) return;
            SessionState.SetString("SimSensorBridgeSeen", stamp);
            Open();
        };
    }

    private void OnEnable() { Load(); }
    private void OnFocus() { if (File.Exists(RequestPath) && File.GetLastWriteTimeUtc(RequestPath).Ticks != _loadedStamp) Load(); }

    private void Load()
    {
        _req = null; _tick = null; _loadError = null;
        if (File.Exists(ResultPath)) _lastResult = File.ReadAllText(ResultPath);
        if (!File.Exists(RequestPath)) return;
        _loadedStamp = File.GetLastWriteTimeUtc(RequestPath).Ticks;
        try
        {
            _req = JsonUtility.FromJson<RequestFile>(File.ReadAllText(RequestPath));
            if (_req == null || _req.changes == null || _req.changes.Length == 0) { _req = null; _loadError = "The request file has no changes in it."; return; }
            _tick = new bool[_req.changes.Length];
            for (int i = 0; i < _tick.Length; i++) _tick[i] = true;
        }
        catch (Exception e) { _req = null; _loadError = "The request file could not be read: " + e.Message; }
        Repaint();
    }

    // ---------- window ----------
    private void OnGUI()
    {
        var wrap = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = true };
        var small = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };

        if (_loadError != null) EditorGUILayout.HelpBox(_loadError, MessageType.Warning);

        if (_req == null)
        {
            EditorGUILayout.HelpBox("No changes are waiting to be confirmed.", MessageType.Info);
            if (GUILayout.Button("Check again")) Load();
            if (!string.IsNullOrEmpty(_lastResult))
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last result", EditorStyles.boldLabel);
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                EditorGUILayout.LabelField(_lastResult, small);
                EditorGUILayout.EndScrollView();
            }
            return;
        }

        EditorGUILayout.LabelField(string.IsNullOrEmpty(_req.title) ? "Changes waiting for your confirmation" : _req.title, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Nothing changes until you click Confirm. Untick a line to leave it out. Ctrl+Z undoes confirmed changes.", small);
        if (EditorApplication.isPlaying)
            EditorGUILayout.HelpBox("Unity is in Play mode: changes made now are lost when you stop. Stop Play first.", MessageType.Warning);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        for (int i = 0; i < _req.changes.Length; i++)
        {
            Change c = _req.changes[i];
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            _tick[i] = EditorGUILayout.Toggle(_tick[i], GUILayout.Width(18));
            EditorGUILayout.BeginVertical();
            string problem;
            EditorGUILayout.LabelField((i + 1) + ".  " + Describe(c, out problem), wrap);
            if (!string.IsNullOrEmpty(c.note)) EditorGUILayout.LabelField(c.note, small);
            if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();

        int n = 0;
        foreach (bool t in _tick) if (t) n++;
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(n == 0 || EditorApplication.isPlaying))
        {
            GUI.backgroundColor = new Color(0.55f, 0.9f, 0.55f);
            if (GUILayout.Button("Confirm  (" + n + " of " + _req.changes.Length + ")", GUILayout.Height(32))) { Finish(true); GUIUtility.ExitGUI(); }
            GUI.backgroundColor = Color.white;
        }
        if (GUILayout.Button("Reject all", GUILayout.Height(32), GUILayout.Width(110))) { Finish(false); GUIUtility.ExitGUI(); }
        EditorGUILayout.EndHorizontal();
    }

    // ---------- confirm / reject ----------
    private void Finish(bool confirm)
    {
        var log = new StringBuilder();
        log.AppendLine((confirm ? "CONFIRMED" : "REJECTED") + "  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + _req.title);
        if (confirm)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Simulation Sensor: confirmed changes");
            for (int i = 0; i < _req.changes.Length; i++)
            {
                string what = Describe(_req.changes[i], out _);
                if (!_tick[i]) { log.AppendLine("SKIPPED  " + (i + 1) + ". " + Plain(what)); continue; }
                try { log.AppendLine("OK       " + (i + 1) + ". " + Apply(_req.changes[i])); }
                catch (Exception e) { log.AppendLine("FAILED   " + (i + 1) + ". " + Plain(what) + "  ->  " + e.Message); }
            }
            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
            if (!EditorApplication.isPlaying) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        }
        else
        {
            for (int i = 0; i < _req.changes.Length; i++) log.AppendLine("REJECTED " + (i + 1) + ". " + Plain(Describe(_req.changes[i], out _)));
        }
        File.WriteAllText(ResultPath, log.ToString());
        File.Delete(RequestPath);
        _lastResult = log.ToString();
        _req = null; _tick = null;
        Repaint();
    }

    private static string Plain(string rich) { return rich.Replace("<b>", "").Replace("</b>", ""); }

    // ---------- helpers ----------
    private static bool Has(float[] v) { return v != null && v.Length >= 3; }
    private static Vector3 V(float[] v) { return new Vector3(v[0], v[1], v[2]); }
    private static string S(float[] v) { return "(" + v[0].ToString("0.###", CultureInfo.InvariantCulture) + ", " + v[1].ToString("0.###", CultureInfo.InvariantCulture) + ", " + v[2].ToString("0.###", CultureInfo.InvariantCulture) + ")"; }
    private static bool IsOp(Change c, string op) { return string.Equals(c.op, op, StringComparison.OrdinalIgnoreCase); }

    private static GameObject FindTarget(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            if (go.name == name && go.scene.IsValid() && !EditorUtility.IsPersistent(go) && go.hideFlags == HideFlags.None) return go;
        return null;
    }

    private static GameObject Need(string name)
    {
        GameObject go = FindTarget(name);
        if (go == null) throw new Exception("No object named '" + name + "' in the Hierarchy.");
        return go;
    }

    private static Type FindType(string name)
    {
        foreach (Type t in TypeCache.GetTypesDerivedFrom<Component>())
            if (t.Name == name) return t;
        return null;
    }

    private static SerializedProperty FindField(GameObject go, string component, string field, out SerializedObject so)
    {
        so = null;
        Type t = FindType(component);
        if (t == null) throw new Exception("There is no script or component called '" + component + "'.");
        Component comp = go.GetComponent(t);
        if (comp == null) throw new Exception("'" + go.name + "' has no " + component + " component.");
        so = new SerializedObject(comp);
        SerializedProperty p = so.FindProperty(field);
        if (p == null) throw new Exception(component + " has no parameter called '" + field + "'.");
        return p;
    }

    private static string Read(SerializedProperty p)
    {
        switch (p.propertyType)
        {
            case SerializedPropertyType.Float: return p.floatValue.ToString("0.#####", CultureInfo.InvariantCulture);
            case SerializedPropertyType.Integer: return p.intValue.ToString();
            case SerializedPropertyType.Boolean: return p.boolValue ? "true" : "false";
            case SerializedPropertyType.String: return "\"" + p.stringValue + "\"";
            case SerializedPropertyType.Enum: return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length ? p.enumNames[p.enumValueIndex] : p.intValue.ToString();
            case SerializedPropertyType.Vector2: return p.vector2Value.ToString("0.###");
            case SerializedPropertyType.Vector3: return p.vector3Value.ToString("0.###");
            case SerializedPropertyType.Vector4: return p.vector4Value.ToString("0.###");
            case SerializedPropertyType.Color: return p.colorValue.ToString("0.###");
            case SerializedPropertyType.ObjectReference: return p.objectReferenceValue != null ? p.objectReferenceValue.name : "(none)";
            default: return "(" + p.propertyType + ")";
        }
    }

    private static float[] Numbers(string text)
    {
        string[] parts = text.Split(new[] { ',', ' ', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
        float[] v = new float[parts.Length];
        for (int i = 0; i < parts.Length; i++) v[i] = float.Parse(parts[i], CultureInfo.InvariantCulture);
        return v;
    }

    private static void Write(SerializedProperty p, string value)
    {
        value = value ?? "";
        switch (p.propertyType)
        {
            case SerializedPropertyType.Float: p.floatValue = float.Parse(value, CultureInfo.InvariantCulture); break;
            case SerializedPropertyType.Integer: p.intValue = int.Parse(value, CultureInfo.InvariantCulture); break;
            case SerializedPropertyType.Boolean: p.boolValue = bool.Parse(value); break;
            case SerializedPropertyType.String: p.stringValue = value; break;
            case SerializedPropertyType.Enum:
            {
                int idx = Array.FindIndex(p.enumNames, n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));
                if (idx < 0 && !int.TryParse(value, out idx)) throw new Exception("'" + value + "' is not one of: " + string.Join(", ", p.enumNames));
                p.enumValueIndex = idx;
                break;
            }
            case SerializedPropertyType.Vector2: { float[] v = Numbers(value); p.vector2Value = new Vector2(v[0], v[1]); break; }
            case SerializedPropertyType.Vector3: { float[] v = Numbers(value); p.vector3Value = new Vector3(v[0], v[1], v[2]); break; }
            case SerializedPropertyType.Vector4: { float[] v = Numbers(value); p.vector4Value = new Vector4(v[0], v[1], v[2], v[3]); break; }
            case SerializedPropertyType.Color: { float[] v = Numbers(value); p.colorValue = new Color(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1.0f); break; }
            case SerializedPropertyType.ObjectReference:
            {
                if (value == "" || value == "none") { p.objectReferenceValue = null; break; }
                if (value.StartsWith("Assets/"))
                {
                    Object asset = AssetDatabase.LoadMainAssetAtPath(value);
                    if (asset == null) throw new Exception("No file at '" + value + "'.");
                    p.objectReferenceValue = asset;
                    if (p.objectReferenceValue == null)          // wrong kind: try the things inside the file
                        foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(value)) { p.objectReferenceValue = sub; if (p.objectReferenceValue != null) break; }
                }
                else
                {
                    GameObject go = Need(value);
                    p.objectReferenceValue = go;
                    if (p.objectReferenceValue == null)          // the box wants a component of that object
                        foreach (Component c in go.GetComponents<Component>()) { p.objectReferenceValue = c; if (p.objectReferenceValue != null) break; }
                }
                if (p.objectReferenceValue == null) throw new Exception("'" + value + "' is not the kind of object this box accepts.");
                break;
            }
            default: throw new Exception("Parameters of type " + p.propertyType + " cannot be set from a request yet.");
        }
    }

    private static void SetAnimation(GameObject go, string animation)
    {
        var player = go.GetComponentInChildren<SimulationSensor_Animation_1_0>();
        if (player == null) player = Undo.AddComponent<SimulationSensor_Animation_1_0>(go);
        if (player.Clips == null || player.Clips.Length == 0) player.FindAnimations();
        int idx = Array.FindIndex(player.Clips, c => string.Equals(SimulationSensor_Animation_1_0.NiceName(c), animation, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) throw new Exception("'" + go.name + "' has no animation called '" + animation + "'.");
        Undo.RecordObject(player, "Set Animation");
        player.Selected = idx;
        EditorUtility.SetDirty(player);
    }

    // position / size / rotation / follow sensor on an existing object
    private static void Place(GameObject go, Change c)
    {
        var obj = go.GetComponent<SimulationSensor_Object_1_0>();
        if (obj != null)
        {
            var so = new SerializedObject(obj);
            if (Has(c.positionMM)) so.FindProperty("positionMM").vector3Value = V(c.positionMM);
            if (Has(c.sizeMM)) so.FindProperty("sizeMM").vector3Value = V(c.sizeMM);
            if (Has(c.rotationDeg)) so.FindProperty("rotationDeg").vector3Value = V(c.rotationDeg);
            if (!string.IsNullOrEmpty(c.followSensor)) so.FindProperty("followSensor").boolValue = bool.Parse(c.followSensor);
            so.FindProperty("useMillimeters").boolValue = true;
            so.FindProperty("mmValuesSet").boolValue = true;
            so.ApplyModifiedProperties();
        }
        else
        {
            Undo.RecordObject(go.transform, "Place");
            if (Has(c.positionMM)) go.transform.position = V(c.positionMM) * MmToUnit;
            if (Has(c.sizeMM)) go.transform.localScale = V(c.sizeMM) * MmToUnit;
            if (Has(c.rotationDeg)) go.transform.rotation = Quaternion.Euler(V(c.rotationDeg));
        }
    }

    // ---------- what a change says (for the list) ----------
    private static string Describe(Change c, out string problem)
    {
        problem = null;
        try
        {
            if (IsOp(c, "create"))
            {
                string shape = string.IsNullOrEmpty(c.shape) ? "Cube" : c.shape;
                if (string.Equals(shape, "MeasureT", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Enum.TryParse(c.value, true, out SimulationMeasure mt)) problem = "'" + c.value + "' is not a simulation size.";
                    return "Add a <b>measurement T</b> named <b>" + c.name + "</b> for <b>" + c.value + "</b> (top bar along that side, stem to its number panel).";
                }
                if (string.Equals(shape, "NumberPanel", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Enum.TryParse(c.value, true, out SimulationMeasure m)) problem = "'" + c.value + "' is not a simulation size. Sizes: " + string.Join(", ", Enum.GetNames(typeof(SimulationMeasure)));
                    return "Add a <b>number panel</b> named <b>" + c.name + "</b> showing the size <b>" + c.value + "</b> (placed beside that side by itself).";
                }
                return "Add a <b>" + shape + "</b> named <b>" + c.name + "</b> to the Hierarchy"
                     + (Has(c.positionMM) ? ", at " + S(c.positionMM) + " mm" : "") + (Has(c.sizeMM) ? ", size " + S(c.sizeMM) + " mm" : "") + ".";
            }
            if (IsOp(c, "model"))
            {
                string file = string.IsNullOrEmpty(c.file) ? SimulationSensor_AddModel_1_0.DefaultModel : c.file;
                if (string.IsNullOrEmpty(file)) problem = "No model file given, and the Quaternius character (UAL1_Standard.fbx) is not in the project.";
                else if (!(AssetImporter.GetAtPath(file) is ModelImporter)) problem = "There is no model file at " + file;
                return "Add the model <b>" + Path.GetFileNameWithoutExtension(file) + "</b>" + (string.IsNullOrEmpty(c.name) ? "" : " as <b>" + c.name + "</b>")
                     + ", " + (c.heightMM > 0 ? c.heightMM : 1.5f).ToString("0.###", CultureInfo.InvariantCulture) + " mm tall"
                     + (Has(c.positionMM) ? ", at " + S(c.positionMM) + " mm" : "") + (string.IsNullOrEmpty(c.animation) ? "" : ", playing <b>" + c.animation + "</b>") + ".";
            }
            if (IsOp(c, "set"))
            {
                if (FindTarget(c.target) == null) problem = "No object named '" + c.target + "' in the Hierarchy.";
                var parts = new List<string>();
                if (Has(c.positionMM)) parts.Add("position = " + S(c.positionMM) + " mm");
                if (Has(c.sizeMM)) parts.Add("size = " + S(c.sizeMM) + " mm");
                if (Has(c.rotationDeg)) parts.Add("rotation = " + S(c.rotationDeg) + " deg");
                if (!string.IsNullOrEmpty(c.followSensor)) parts.Add("follow sensor = " + c.followSensor);
                if (!string.IsNullOrEmpty(c.animation)) parts.Add("animation = " + c.animation);
                return "On <b>" + c.target + "</b>: " + string.Join(", ", parts) + ".";
            }
            if (IsOp(c, "component"))
            {
                GameObject go = FindTarget(c.target);
                if (go == null) problem = "No object named '" + c.target + "' in the Hierarchy.";
                else if (FindType(c.component) == null) problem = "There is no script or component called '" + c.component + "'.";
                else if (go.GetComponent(FindType(c.component)) != null) problem = "It already has this component (nothing will be added).";
                return "Add the component <b>" + c.component + "</b> to <b>" + c.target + "</b>.";
            }
            if (IsOp(c, "field"))
            {
                string now = "?";
                GameObject go = FindTarget(c.target);
                if (go == null) problem = "No object named '" + c.target + "' in the Hierarchy.";
                else
                {
                    try { now = Read(FindField(go, c.component, c.field, out _)); }
                    catch (Exception e) { problem = e.Message; }
                }
                return "<b>" + c.target + "</b>  >  " + c.component + "  >  <b>" + c.field + "</b>:   now " + now + "   ->   <b>" + c.value + "</b>";
            }
            if (IsOp(c, "importTmpEssentials"))
            {
                if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) problem = "Already in the project (nothing will be imported).";
                return "Import <b>TextMeshPro's Essential Resources</b> (its default font and shaders) into Assets/TextMesh Pro.";
            }
            if (IsOp(c, "sensorMeasurements"))
            {
                if (FindTarget("Sensor Measurements") != null) problem = "'Sensor Measurements' is already in the Hierarchy (a second set would be added).";
                return "Add <b>Sensor Measurements</b>: a measurement T with its number panel for every part of the sensor (heights, lens, pinhole plate, lens holder, housing, sensor and chip), in one group per part.";
            }
            if (IsOp(c, "delete"))
            {
                if (FindTarget(c.target) == null) problem = "No object named '" + c.target + "' in the Hierarchy.";
                return "Delete <b>" + c.target + "</b> from the Hierarchy.";
            }
            problem = "Unknown kind of change: '" + c.op + "'. It will fail.";
            return "(" + c.op + ")";
        }
        catch (Exception e) { problem = e.Message; return "(" + c.op + ")"; }
    }

    // ---------- doing one change ----------
    private static string Apply(Change c)
    {
        if (IsOp(c, "create"))
        {
            string shape = string.IsNullOrEmpty(c.shape) ? "Cube" : c.shape;
            GameObject go;
            if (string.Equals(shape, "Empty", StringComparison.OrdinalIgnoreCase))
            {
                go = new GameObject(string.IsNullOrEmpty(c.name) ? "GameObject" : c.name);
                Undo.RegisterCreatedObjectUndo(go, "Create");
                Place(go, c);
                return "Added empty object '" + go.name + "'.";
            }
            if (string.Equals(shape, "MeasureT", StringComparison.OrdinalIgnoreCase))
            {
                SimulationMeasure mt = (SimulationMeasure)Enum.Parse(typeof(SimulationMeasure), c.value, true);
                go = MeasureT_SimulationSensor_1_0.Create(c.name, mt);
                return "Added measurement T '" + go.name + "' for " + mt + ".";
            }
            if (string.Equals(shape, "NumberPanel", StringComparison.OrdinalIgnoreCase))
            {
                SimulationMeasure m = (SimulationMeasure)Enum.Parse(typeof(SimulationMeasure), c.value, true);
                go = NumberPanel_SimulationSensor_1_0.Create(c.name, m);
                return "Added number panel '" + go.name + "' showing " + m + ".";
            }
            if (string.Equals(shape, "LetterPanel", StringComparison.OrdinalIgnoreCase))
            {
                go = LetterPanel_SimulationSensor_1_0.Create(c.name,
                                                             Has(c.positionMM) ? V(c.positionMM) : new Vector3(-2.5f, 1.0f, 0.0f),
                                                             Has(c.sizeMM) ? V(c.sizeMM) : Vector3.one);
                return "Added letter panel '" + go.name + "'.";
            }
            PrimitiveType type = (PrimitiveType)Enum.Parse(typeof(PrimitiveType), shape, true);
            go = GameObject.CreatePrimitive(type);
            go.name = string.IsNullOrEmpty(c.name) ? "Sim " + type : c.name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
            Undo.RegisterCreatedObjectUndo(go, "Create");
            Vector3 size = Has(c.sizeMM) ? V(c.sizeMM) : new Vector3(0.5f, 0.5f, 0.5f);
            bool tall = type == PrimitiveType.Cylinder || type == PrimitiveType.Capsule;
            Vector3 pos = Has(c.positionMM) ? V(c.positionMM) : new Vector3(2.0f, size.y * (tall ? 1.0f : 0.5f), 0.0f);
            go.AddComponent<SimulationSensor_Object_1_0>().Configure(pos, size);
            Place(go, c);
            return "Added " + type + " '" + go.name + "'.";
        }
        if (IsOp(c, "model"))
        {
            string file = string.IsNullOrEmpty(c.file) ? SimulationSensor_AddModel_1_0.DefaultModel : c.file;
            Vector3 pos = Has(c.positionMM) ? V(c.positionMM) : new Vector3(2.5f, 0.0f, 0.0f);
            GameObject go = SimulationSensor_AddModel_1_0.Add(file, c.name, c.heightMM > 0 ? c.heightMM : 1.5f, pos, out string error);
            if (go == null) throw new Exception(error);
            if (Has(c.rotationDeg) || !string.IsNullOrEmpty(c.followSensor))
                Place(go, new Change { rotationDeg = c.rotationDeg, followSensor = c.followSensor });
            if (!string.IsNullOrEmpty(c.animation)) SetAnimation(go, c.animation);
            return "Added model '" + go.name + "'.";
        }
        if (IsOp(c, "set"))
        {
            GameObject go = Need(c.target);
            Place(go, c);
            if (!string.IsNullOrEmpty(c.animation)) SetAnimation(go, c.animation);
            return "Changed '" + go.name + "'.";
        }
        if (IsOp(c, "component"))
        {
            GameObject go = Need(c.target);
            Type t = FindType(c.component);
            if (t == null) throw new Exception("There is no script or component called '" + c.component + "'.");
            if (go.GetComponent(t) != null) return "'" + go.name + "' already had " + c.component + ".";
            Component added = Undo.AddComponent(go, t);
            if (added is SimulationSensor_Animation_1_0 player && player.Clips.Length == 0) player.FindAnimations();
            return "Added " + c.component + " to '" + go.name + "'.";
        }
        if (IsOp(c, "field"))
        {
            GameObject go = Need(c.target);
            SerializedProperty p = FindField(go, c.component, c.field, out SerializedObject so);
            string before = Read(p);
            Write(p, c.value);
            so.ApplyModifiedProperties();
            so.Update();
            return "'" + go.name + "' > " + c.component + " > " + c.field + ":  " + before + "  ->  " + Read(so.FindProperty(c.field));
        }
        if (IsOp(c, "importTmpEssentials"))
        {
            if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) return "TextMeshPro's Essential Resources were already in the project.";
            string pkg = Path.GetFullPath("Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage");
            if (!File.Exists(pkg)) throw new Exception("TextMeshPro's Essential Resources package was not found at " + pkg);
            AssetDatabase.ImportPackage(pkg, false);
            return "Imported TextMeshPro's Essential Resources into Assets/TextMesh Pro.";
        }
        if (IsOp(c, "sensorMeasurements"))
        {
            GameObject set = MeasureT_SimulationSensor_1_0.CreateWholeSensor();
            return "Added '" + set.name + "' (" + set.GetComponentsInChildren<MeasureT_SimulationSensor_1_0>(true).Length + " measurement T's).";
        }
        if (IsOp(c, "delete"))
        {
            GameObject go = Need(c.target);
            string n = go.name;
            Undo.DestroyObjectImmediate(go);
            return "Deleted '" + n + "'.";
        }
        throw new Exception("Unknown kind of change: '" + c.op + "'.");
    }
}
#endif
