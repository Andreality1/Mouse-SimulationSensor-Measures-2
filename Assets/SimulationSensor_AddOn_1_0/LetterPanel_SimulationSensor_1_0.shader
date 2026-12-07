// Letter Panel 1_0: a flat panel that always faces the camera, with the letter A drawn by math (no texture).
//
// Facing the camera: done in the vertex shader. The quad's corners are laid out along the camera's right and up
// directions around the object's center, so it turns with the camera in every view (Scene, Game, depth buffer).
// The object's scale X / Y = panel width / height; its rotation is ignored.
//
// The letter: a distance field. For each pixel the shader measures how far it is from the three strokes of the "A"
// (left leg, right leg, crossbar) and paints it as letter where that distance is under half the stroke width.
// The edge is softened over one screen pixel (fwidth), so it stays sharp at any size.
//
// No lighting, no shading: the colors are shown exactly as set.
// It writes depth (and has a ShadowCaster pass, which Unity uses to draw the camera depth texture), so the
// path-traced view of the simulation can place it in front of or behind the traced parts.
Shader "SimulationSensor/Letter Panel 1_0"
{
    Properties
    {
        _LetterColor ("Letter Color", Color) = (0.1, 0.1, 0.1, 1)
        _BackColor ("Panel Color", Color) = (0.95, 0.85, 0.2, 1)
        _BorderColor ("Border Color", Color) = (0.1, 0.1, 0.1, 1)
        _Stroke ("Stroke Width (share of the panel)", Range(0.02, 0.3)) = 0.13
        _Border ("Border Width (share of the panel)", Range(0.0, 0.2)) = 0.04
        [Toggle] _CutBackground ("Letter Only (no panel)", Float) = 0
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    fixed4 _LetterColor, _BackColor, _BorderColor;
    float _Stroke, _Border, _CutBackground;

    // Clip-space position of a quad corner, turned to face the camera.
    // v.xy are the corner's offsets on the quad (-0.5 .. 0.5), scaled by the object's X / Y scale.
    float4 BillboardClipPos(float4 vertex)
    {
        float3 center = unity_ObjectToWorld._m03_m13_m23;
        float sx = length(unity_ObjectToWorld._m00_m10_m20);
        float sy = length(unity_ObjectToWorld._m01_m11_m21);
        float4 viewCenter = mul(UNITY_MATRIX_V, float4(center, 1.0));
        viewCenter.xy += vertex.xy * float2(sx, sy);       // camera right / camera up in view space
        return mul(UNITY_MATRIX_P, viewCenter);
    }

    // Distance from p to the segment a-b.
    float Segment(float2 p, float2 a, float2 b)
    {
        float2 pa = p - a, ba = b - a;
        float h = saturate(dot(pa, ba) / dot(ba, ba));
        return length(pa - ba * h);
    }

    // Distance to the strokes of the letter A. p goes from -1 to 1 across the panel (y up).
    float LetterA(float2 p)
    {
        const float2 top   = float2( 0.00,  0.70);
        const float2 left  = float2(-0.52, -0.70);
        const float2 right = float2( 0.52, -0.70);
        const float barY = -0.18;
        float barX = 0.52 * (0.70 - barY) / 1.40;           // where the bar meets the legs
        float d = Segment(p, top, left);
        d = min(d, Segment(p, top, right));
        d = min(d, Segment(p, float2(-barX, barY), float2(barX, barY)));
        return d;
    }

    // 1 = letter, 0 = panel, softened over one screen pixel.
    float LetterMask(float2 uv)
    {
        float2 p = uv * 2.0 - 1.0;
        float d = LetterA(p) - _Stroke;                      // _Stroke is the half width in -1..1 units = width share of the panel
        float aa = max(fwidth(d), 1e-5);
        return 1.0 - smoothstep(-aa, aa, d);
    }

    // 1 = border, 0 = inside.
    float BorderMask(float2 uv)
    {
        float2 e = min(uv, 1.0 - uv);
        float d = min(e.x, e.y) - _Border;
        float aa = max(fwidth(d), 1e-5);
        return (_Border > 0.0) ? 1.0 - smoothstep(-aa, aa, d) : 0.0;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Cull Off

        Pass
        {
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = BillboardClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float letter = LetterMask(i.uv);
                if (_CutBackground > 0.5) clip(letter - 0.5);
                fixed3 col = lerp(_BackColor.rgb, _BorderColor.rgb, BorderMask(i.uv));
                col = lerp(col, _LetterColor.rgb, letter);
                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // Writes the panel's depth (camera depth texture and shadows), facing the camera like the visible pass.
        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityApplyLinearShadowBias(BillboardClipPos(v.vertex));
                o.uv = v.uv;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                if (_CutBackground > 0.5) clip(LetterMask(i.uv) - 0.5);
                return 0;
            }
            ENDCG
        }
    }
}
