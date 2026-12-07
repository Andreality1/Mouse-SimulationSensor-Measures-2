// SimulationSensor_DepthMix_1_0.hlsl - ADD-ON for any path-tracing compute shader of this project.
//
// Shows the 3D GameObjects that Unity draws with the camera inside the path-traced main view, using the camera's
// color image and depth buffer. Per screen pixel: whichever is nearer to the camera wins - the GameObject (shown
// exactly as Unity drew it, no lighting or shading added) or the traced scene. Main view only: sensor rays are
// never touched. Steps to connect it: SimulationSensor_AddOn_Steps_1_0.md.
//
// It does not depend on the shader's own structs: it only needs the ray's index, direction and the distance of
// the traced hit, so it works with any Ray / HitRecord layout.
//
// The C# side (SimulationSensor_DepthMix_1_0.Bind) fills every value below.

#ifndef SIMULATIONSENSOR_DEPTHMIX_1_0
#define SIMULATIONSENSOR_DEPTHMIX_1_0

#ifndef DEPTHMIX_MATERIAL
#define DEPTHMIX_MATERIAL 20          // material ID used for "a GameObject was hit" (change before the #include if taken)
#endif
#ifndef DEPTHMIX_EPS
#define DEPTHMIX_EPS 0.0001           // smallest hit distance (scene units), like T_EPS
#endif

Texture2D<float4> _RasterColor;      // camera image before the effect (the GameObjects as Unity drew them)
Texture2D<float>  _RasterDepth;      // camera depth buffer (_CameraDepthTexture), raw values
float4 _RasterDepthParams;           // eye depth = 1 / (z * raw + w), same layout as Unity's _ZBufferParams
float  _RasterFarRaw;                // raw depth of an empty pixel (0 with reversed Z, 1 otherwise)
float3 _CameraForward;               // camera look direction (eye depth is measured along it)
float  _RasterEnabled;               // 1 = mix the GameObjects in
float  _RasterBrightness;            // 1 = the same look as Unity draws them

// What the depth buffer says for one screen pixel (the same for every sample of that pixel).
struct DepthMixPixel
{
    float  t;      // distance along the camera ray to the nearest GameObject (1e20 = none)
    float3 rgb;    // its color, ready to add (already turned back through the display curve, see below)
};

// Where one path is: the depth buffer is only valid on the straight camera ray.
struct DepthMixRay
{
    bool  onPrimary;    // still on the straight camera ray
    float travelled;    // distance already travelled from the camera along it
};

// 1. Once per pixel, before the sample loop. px = screen pixel, dir = the camera ray's direction.
DepthMixPixel DepthMix_ReadPixel(uint2 px, float3 dir)
{
    DepthMixPixel p;
    p.t = 1e20;
    p.rgb = float3(0.0, 0.0, 0.0);
    if (_RasterEnabled < 0.5) return p;
    float raw = _RasterDepth.Load(int3(px, 0));
    if (abs(raw - _RasterFarRaw) < 1e-7) return p;                       // nothing drawn here (background)
    float eye = 1.0 / (_RasterDepthParams.z * raw + _RasterDepthParams.w);
    float c = dot(dir, _CameraForward);
    if (c <= 1e-4 || eye <= 0.0) return p;
    p.t = eye / c;                                                       // eye depth -> distance along this ray
    // Color: turned back through the display curve x/(x+1) then 1/2.2 at the end of CSMain,
    // so after that curve the pixel shows exactly the value Unity drew. (Change this line if your
    // shader ends with a different curve.)
    float3 s = saturate(_RasterColor.Load(int3(px, 0)).rgb);
    float3 lin = min(pow(s, 2.2), 0.999);
    p.rgb = lin / (1.0 - lin) * _RasterBrightness;
    return p;
}

// 2. At the start of every sample (path).
DepthMixRay DepthMix_NewRay()
{
    DepthMixRay r;
    r.onPrimary = true;
    r.travelled = 0.0;
    return r;
}

// 3. After all intersection tests of a bounce: is a GameObject nearer than the traced hit (hitT, 1e20 = no hit)?
//    If yes, objT is its distance on the current ray: make the hit material DEPTHMIX_MATERIAL at objT.
bool DepthMix_Nearer(DepthMixPixel p, DepthMixRay r, float hitT, out float objT)
{
    objT = p.t - r.travelled;
    return r.onPrimary && p.t < 1e19 && objT > DEPTHMIX_EPS && objT < hitT;
}

// 4a. The ray goes on in the SAME direction from a hit at distance t (e.g. through a see-through sensor plane).
void DepthMix_Straight(inout DepthMixRay r, float t) { if (r.onPrimary) r.travelled += t; }

// 4b. The ray changed direction (refraction, reflection, diffuse bounce): the depth buffer no longer applies.
void DepthMix_Bent(inout DepthMixRay r) { r.onPrimary = false; }

#endif
