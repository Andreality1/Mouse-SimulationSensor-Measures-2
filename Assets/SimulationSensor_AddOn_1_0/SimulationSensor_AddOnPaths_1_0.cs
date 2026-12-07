#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// AddOnPaths 1_0 (editor only): finds the add-on's own files wherever its folder is.
// No path is written into the code, so the folder can be moved, renamed, or copied into another project.
public static class SimulationSensor_AddOnPaths_1_0
{
    // The add-on folder = the folder this file is in (found by its name).
    public static string Folder
    {
        get
        {
            foreach (string g in AssetDatabase.FindAssets("SimulationSensor_AddOnPaths_1_0 t:Script"))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (p.EndsWith("/SimulationSensor_AddOnPaths_1_0.cs")) return Path.GetDirectoryName(p).Replace('\\', '/');
            }
            return "Assets";
        }
    }

    // A material by name, anywhere in the project; made (in <add-on folder>/Materials) if there is none yet.
    public static Material GetOrCreateMaterial(string name, string shaderName)
    {
        foreach (string g in AssetDatabase.FindAssets(name + " t:Material"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) != name) continue;
            Material found = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (found != null) return found;
        }
        Shader sh = Shader.Find(shaderName);
        if (sh == null) { Debug.LogError("Simulation Sensor add-on: the shader '" + shaderName + "' was not found."); return null; }
        string folder = Folder;
        string dir = folder + "/Materials";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(folder, "Materials");
        var m = new Material(sh) { name = name };
        AssetDatabase.CreateAsset(m, dir + "/" + name + ".mat");
        AssetDatabase.SaveAssets();
        return m;
    }

    // A model file by its file name (e.g. "UAL1_Standard.fbx"), anywhere in the project. Null if it is not there.
    public static string FindModel(string fileName)
    {
        string bare = Path.GetFileNameWithoutExtension(fileName);
        foreach (string g in AssetDatabase.FindAssets(bare + " t:Model"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileName(p) == fileName) return p;
        }
        return null;
    }
}
#endif
