#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// AddModel 1_0: puts an animated model file (FBX) into the simulation space.
//   Hierarchy: right-click > Simulation Sensor > Add Animated Model
//   (uses the model file selected in the Project panel, or the Quaternius file if none is selected)
// It:
//   1. fixes the import settings (Bake Axis Conversion, Read/Write, Loop Time on the "_Loop" animations)
//   2. puts the model in the scene, standing on the paper, the given height tall
//   3. adds SimulationSensor_Animation_1_0, which plays the animations (an "Idle" one first if there is one)
//   4. adds SimulationSensor_Object_1_0 (mm placement and status only: the model is drawn by Unity as it is)
public static class SimulationSensor_AddModel_1_0
{
    // The Quaternius character, found wherever it is in the project (null if it is not there).
    public static string DefaultModel => SimulationSensor_AddOnPaths_1_0.FindModel("UAL1_Standard.fbx");
    private const float MmToUnit = 0.1f;

    // Adds the model at 'path' to the open scene. positionMM is measured from the paper spot under the lens
    // (Y = 0 = feet on the paper). Returns null (and says why in 'error') if the file is not a model.
    public static GameObject Add(string path, string name, float heightMM, Vector3 positionMM, out string error)
    {
        error = null;
        if (string.IsNullOrEmpty(path)) { error = "No model file given, and the Quaternius character (UAL1_Standard.fbx) is not in the project."; return null; }
        ModelImporter imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) { error = "No model file at '" + path + "'."; return null; }

        // 1. import settings (only re-imported when something is different: it takes a while)
        bool changed = false;
        if (!imp.bakeAxisConversion) { imp.bakeAxisConversion = true; changed = true; }
        if (!imp.isReadable) { imp.isReadable = true; changed = true; }
        ModelImporterClipAnimation[] clips = imp.clipAnimations != null && imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        foreach (ModelImporterClipAnimation c in clips)
            if (c.name.ToLowerInvariant().Contains("loop") && !c.loopTime) { c.loopTime = true; changed = true; }
        if (changed)
        {
            if (clips.Length > 0) imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }

        // 2. into the scene
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { error = "'" + path + "' could not be loaded as a model."; return null; }
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.name = string.IsNullOrEmpty(name) ? "Sim " + Path.GetFileNameWithoutExtension(path) : name;
        Undo.RegisterCreatedObjectUndo(go, "Add Animated Model");

        // 3. plays the animations directly (no Animator Controller needed)
        var player = go.AddComponent<SimulationSensor_Animation_1_0>();
        player.FindAnimations();

        // 4. size: scale it so it stands heightMM tall (model files are usually in meters = far too big here)
        bool any = false;
        Bounds b = new Bounds();
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        float height = any ? b.size.y : 0.0f;
        float scale = height > 1e-6f ? heightMM * MmToUnit / height : 0.01f;
        float bottomMM = any ? (b.min.y - go.transform.position.y) * scale / MmToUnit : 0.0f;   // pivot above its feet?

        var obj = go.AddComponent<SimulationSensor_Object_1_0>();
        obj.Configure(positionMM - new Vector3(0.0f, bottomMM, 0.0f), Vector3.one * (scale / MmToUnit));
        return go;
    }

    [MenuItem("GameObject/Simulation Sensor/Add Animated Model", false, 31)]
    private static void AddAnimatedModel()
    {
        string path = null;
        foreach (Object o in Selection.objects)
        {
            string p = AssetDatabase.GetAssetPath(o);
            if (!string.IsNullOrEmpty(p) && AssetImporter.GetAtPath(p) is ModelImporter) { path = p; break; }
        }
        if (path == null) path = DefaultModel;

        const float heightMM = 1.5f;
        GameObject go = Add(path, null, heightMM, new Vector3(2.5f, 0.0f, 0.0f), out string error);
        if (go == null)
        {
            EditorUtility.DisplayDialog("Add Animated Model",
                error + "\n\nClick a model file (.fbx) in the Project panel first, then run this again.", "OK");
            return;
        }
        Selection.activeObject = go;
        var player = go.GetComponent<SimulationSensor_Animation_1_0>();
        EditorUtility.DisplayDialog("Add Animated Model",
            "Added '" + go.name + "' to the scene.\n\n" +
            "Height: " + heightMM + " mm, 2.5 mm beside the lens, standing on the paper.\n" +
            (player.Clips.Length > 0 ? "Animation: " + SimulationSensor_Animation_1_0.NiceName(player.Clips[player.Selected]) + "  (" + player.Clips.Length + " animations in the file)\n" : "The file has no animations.\n") +
            "\nPress Play to see it. Its Status line (on the Simulation Sensor Object component) says if anything is wrong.\n" +
            "To play another animation: pick it in the Animation list on its Simulation Sensor Animation component.", "OK");
    }
}
#endif
