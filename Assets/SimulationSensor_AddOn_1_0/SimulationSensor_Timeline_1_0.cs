#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

// Timeline 1_0: one Unity Timeline that animates every selected GameObject.
//   Select the objects in the Hierarchy > right-click > Simulation Sensor > Timeline for Selected.
//   It makes a "Sensor Timeline" object (PlayableDirector) with one Animation track per selected object,
//   and opens the Timeline window.
//   - Scrub the timeline in Edit mode to see each object's position, rotation and scale at any time.
//   - Press Record in the Timeline window, move the object, and the keys are saved.
//   - Play runs the same timeline. The depth buffer places the objects in the traced view.
// Nothing here changes the sensor or its shader.
public static class SimulationSensor_Timeline_1_0
{
    private const string HostName = "Sensor Timeline";

    [MenuItem("GameObject/Simulation Sensor/Timeline for Selected", false, 33)]
    private static void CreateForSelected()
    {
        GameObject[] picked = Selection.gameObjects;
        if (picked.Length == 0)
        {
            EditorUtility.DisplayDialog("Timeline for Selected", "Select one or more GameObjects first.", "OK");
            return;
        }

        // One timeline object per scene: reuse it if it exists.
        GameObject host = GameObject.Find(HostName);
        if (host == null)
        {
            host = new GameObject(HostName);
            Undo.RegisterCreatedObjectUndo(host, "Create Sensor Timeline");
        }

        PlayableDirector director = host.GetComponent<PlayableDirector>();
        if (director == null) director = Undo.AddComponent<PlayableDirector>(host);

        TimelineAsset asset = director.playableAsset as TimelineAsset;
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<TimelineAsset>();
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Sensor_Timeline_1_0.playable");
            AssetDatabase.CreateAsset(asset, path);
            director.playableAsset = asset;
        }

        int added = 0;
        foreach (GameObject go in picked)
        {
            if (HasTrackFor(asset, director, go)) continue;   // already in the timeline

            AnimationTrack track = asset.CreateTrack<AnimationTrack>(null, go.name);
            track.CreateCurves(go.name + " (curves)");        // gives the track a clip to record keys into
            director.SetGenericBinding(track, go);            // the track animates this object
            added++;
        }

        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = host;
        EditorApplication.ExecuteMenuItem("Window/Sequencing/Timeline");   // open the Timeline window
        Debug.Log("Sensor Timeline: " + added + " track(s) added. Open Window > Sequencing > Timeline to scrub or record.");
    }

    private static bool HasTrackFor(TimelineAsset asset, PlayableDirector director, GameObject go)
    {
        foreach (TrackAsset t in asset.GetOutputTracks())
            if (t is AnimationTrack && director.GetGenericBinding(t) == go) return true;
        return false;
    }
}
#endif
