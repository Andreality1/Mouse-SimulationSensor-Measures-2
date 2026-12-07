// DitherFade_SimulationSensor_1_0.shader - a Standard-lit opaque material with a dither fade.
// _Fade = 1: fully there. _Fade = 0: gone. Between them, a fixed grain of pixels is dropped, so the
// traced picture shows through the gaps: that is the blend.
// It stays opaque on purpose: opaque surfaces write the camera depth buffer, which the depth mix needs to
// place the object in the traced view. A normal transparent material would not be placed.
// Set by SimulationSensor_Motion_1_0 (through a MaterialPropertyBlock), or by hand in the Inspector.

Shader "SimulationSensor/Dither Fade 1_0"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _Metallic ("Metallic", Range(0,1)) = 0.0
        _Fade ("Fade (0 = gone, 1 = full)", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        half _Glossiness;
        half _Metallic;
        fixed4 _Color;
        float _Fade;

        struct Input
        {
            float2 uv_MainTex;
            float4 screenPos;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // A fixed random threshold per screen pixel (0..1). The pixel is kept while _Fade is above it.
            float2 px = IN.screenPos.xy / IN.screenPos.w * _ScreenParams.xy;
            float threshold = frac(sin(dot(px, float2(12.9898, 78.233))) * 43758.5453);
            clip(_Fade - threshold);

            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = 1.0;
        }
        ENDCG
    }
    Fallback Off
}
