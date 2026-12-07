using UnityEngine;

// SimulationSensor_DepthMix_1_0 - ADD-ON, C# side of SimulationSensor_DepthMix_1_0.hlsl.
// Gives a path-tracing compute shader the camera's color image and depth buffer, so the 3D GameObjects Unity draws
// show up inside the traced main view (placed by depth, drawn exactly as Unity drew them).
// Steps to connect it: SimulationSensor_AddOn_Steps_1_0.md. Nothing here depends on a version of the simulation.
public static class SimulationSensor_DepthMix_1_0
{
    // Call once (Start) and it is also called by Bind: asks Unity to draw the camera depth buffer.
    // autoNearClip lowers the camera's Near Clip to 0.001 (0.01 mm): Unity cuts everything nearer than Near Clip,
    // and the default 0.3 (= 3 mm) is about the size of this whole scene.
    public static void Prepare(Camera cam, bool autoNearClip = true)
    {
        if (cam == null) return;
        cam.depthTextureMode |= DepthTextureMode.Depth;
        if (autoNearClip && cam.nearClipPlane > 0.001f) cam.nearClipPlane = 0.001f;
    }

    // Call every frame in OnRenderImage, before dispatching the main kernel.
    //   cs / kernel : the compute shader and the kernel that draws the main view (e.g. "CSMain")
    //   source      : OnRenderImage's source (the camera image with the GameObjects)
    //   on          : false = switched off (the shader then ignores the depth buffer)
    // Returns true when the GameObjects are being mixed in this frame (depth buffer found).
    public static bool Bind(ComputeShader cs, int kernel, Camera cam, RenderTexture source,
                            bool on = true, float brightness = 1.0f, bool autoNearClip = true)
    {
        if (on) Prepare(cam, autoNearClip);

        Texture depth = on ? Shader.GetGlobalTexture("_CameraDepthTexture") : null;
        bool active = depth != null && depth.width == source.width && depth.height == source.height;

        cs.SetTexture(kernel, "_RasterColor", source);
        if (active) cs.SetTextureFromGlobal(kernel, "_RasterDepth", "_CameraDepthTexture");
        else cs.SetTexture(kernel, "_RasterDepth", Texture2D.blackTexture);   // unused, the shader is told it is off

        // eye depth = 1 / (z * raw + w), the same values Unity puts in _ZBufferParams
        float n = Mathf.Max(cam.nearClipPlane, 1e-6f), f = Mathf.Max(cam.farClipPlane, n * 1.0001f);
        Vector4 zp;
        float farRaw;
        if (SystemInfo.usesReversedZBuffer) { float x = -1.0f + f / n; zp = new Vector4(x, 1.0f, x / f, 1.0f / f); farRaw = 0.0f; }
        else                                { float x =  1.0f - f / n; zp = new Vector4(x, f / n, x / f, 1.0f / n); farRaw = 1.0f; }

        cs.SetVector("_RasterDepthParams", zp);
        cs.SetFloat("_RasterFarRaw", farRaw);
        cs.SetVector("_CameraForward", cam.transform.forward);
        cs.SetFloat("_RasterEnabled", active ? 1.0f : 0.0f);
        cs.SetFloat("_RasterBrightness", Mathf.Max(brightness, 0.0f));
        return active;
    }

    // Call every frame: true when a GameObject, panel, ruler or T moved or changed since the last call,
    // so the main view should restart its average (otherwise moving objects leave a trail).
    public static bool SceneObjectsChanged(ref int lastVersion)
    {
        if (SimulationSensorLink_1_0.OverlayVersion == lastVersion) return false;
        lastVersion = SimulationSensorLink_1_0.OverlayVersion;
        return true;
    }
}
