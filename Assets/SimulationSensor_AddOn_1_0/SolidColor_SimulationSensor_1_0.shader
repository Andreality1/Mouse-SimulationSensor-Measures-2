// Solid Color 1_0: one flat color, no lighting, no shading (used by the Measurement T prisms).
// Opaque, writes depth; the fallback adds the ShadowCaster pass Unity uses to draw the camera depth texture,
// so the path-traced view places it in front of / behind the traced parts.
Shader "SimulationSensor/Solid Color 1_0"
{
    Properties
    {
        _Color ("Color", Color) = (0.95, 0.3, 0.2, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;

            float4 vert (float4 vertex : POSITION) : SV_POSITION { return UnityObjectToClipPos(vertex); }
            fixed4 frag () : SV_Target { return fixed4(_Color.rgb, 1.0); }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}
