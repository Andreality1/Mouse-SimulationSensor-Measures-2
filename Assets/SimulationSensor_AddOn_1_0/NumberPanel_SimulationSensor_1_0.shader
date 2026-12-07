// Number Panel 1_0: a flat panel that always faces the camera and shows a number (like 3.20), drawn by math (no texture).
//
// Facing the camera: done in the vertex shader (same as Letter Panel 1_0). The quad's corners are laid out along the
// camera's right and up directions around the object's center. Object scale X / Y = panel width / height.
//
// The digits: seven-segment style (the segments of a calculator display). Each segment is a short line; for every pixel
// the shader measures its distance to the lit segments of each character and paints it as digit where that distance is
// under half the stroke width. Edges are softened over one screen pixel, so they stay sharp at any size.
//
// The text comes from the component as codes (up to 8 characters):
//   0..9 = digits     10 = decimal point     11 = minus sign     12 = space
//   _Chars0 = characters 1-4, _Chars1 = characters 5-8, _CharCount = how many are used.
//
// No lighting, no shading: the colors are shown exactly as set. It writes depth (and has a ShadowCaster pass, which
// Unity uses for the camera depth texture), so the traced view places it in front of / behind the traced parts.
Shader "SimulationSensor/Number Panel 1_0"
{
    Properties
    {
        _TextColor ("Number Color", Color) = (0.05, 0.05, 0.05, 1)
        _BackColor ("Panel Color", Color) = (1, 1, 1, 1)
        _BorderColor ("Border Color", Color) = (0.05, 0.05, 0.05, 1)
        _Stroke ("Stroke Width (share of the digit height)", Range(0.04, 0.25)) = 0.14
        _Border ("Border Width (share of the panel height)", Range(0.0, 0.2)) = 0.05
        _GlyphHeight ("Digit Height (share of the panel height)", Range(0.2, 0.95)) = 0.62
        [Toggle] _CutBackground ("Numbers Only (no panel)", Float) = 0
        _Chars0 ("Characters 1-4", Vector) = (12, 12, 12, 12)
        _Chars1 ("Characters 5-8", Vector) = (12, 12, 12, 12)
        _CharCount ("Character Count", Float) = 0
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    fixed4 _TextColor, _BackColor, _BorderColor;
    float _Stroke, _Border, _GlyphHeight, _CutBackground, _CharCount;
    float4 _Chars0, _Chars1;

    // Clip-space position of a quad corner, turned to face the camera (object scale X / Y = width / height).
    float4 BillboardClipPos(float4 vertex)
    {
        float3 center = unity_ObjectToWorld._m03_m13_m23;
        float sx = length(unity_ObjectToWorld._m00_m10_m20);
        float sy = length(unity_ObjectToWorld._m01_m11_m21);
        float4 viewCenter = mul(UNITY_MATRIX_V, float4(center, 1.0));
        viewCenter.xy += vertex.xy * float2(sx, sy);
        return mul(UNITY_MATRIX_P, viewCenter);
    }

    float PanelAspect()   // width / height
    {
        float sx = length(unity_ObjectToWorld._m00_m10_m20);
        float sy = length(unity_ObjectToWorld._m01_m11_m21);
        return sx / max(sy, 1e-9);
    }

    float Segment(float2 p, float2 a, float2 b)
    {
        float2 pa = p - a, ba = b - a;
        float h = saturate(dot(pa, ba) / dot(ba, ba));
        return length(pa - ba * h);
    }

    // --- one character, in digit units: the digit box is 0.5 wide and 1 tall, its lower-left corner at (0, 0) ---
    #define DIGIT_W 0.5
    #define GAP 0.07          // small gap at the segment ends, so the segments read as separate strokes

    // Lit segments of each digit, one bit per segment: a = 1 (top), b = 2 (upper right), c = 4 (lower right),
    // d = 8 (bottom), e = 16 (lower left), f = 32 (upper left), g = 64 (middle).
    //                                         0    1    2    3     4     5     6    7     8     9
    //                                    abcdef   bc abdeg abcdg  bcfg acdfg acdefg abc   all abcdfg
    static const uint DIGIT_SEGMENTS[10] = { 63u, 6u, 91u, 79u, 102u, 109u, 125u, 7u, 127u, 111u };

    float CharWidth(float code)   // advance to the next character (digit units)
    {
        if (code == 10.0) return 0.32;   // decimal point
        if (code == 12.0) return 0.45;   // space
        return DIGIT_W + 0.26;           // digit or minus
    }

    float CharCode(int k) { return k < 4 ? _Chars0[k] : _Chars1[k - 4]; }

    float CharDistance(float code, float2 q)
    {
        if (code == 12.0) return 1e5;
        if (code == 10.0) return length(q - float2(0.08, 0.0)) - 0.03;   // dot on the baseline (radius + stroke)

        // segments a b c d e f g  ->  bit 0..6
        uint mask;
        if (code == 11.0) mask = 64u;                       // minus = g only
        else
        {
            mask = DIGIT_SEGMENTS[min((uint)code, 9u)];
        }
        float x0 = 0.0, x1 = DIGIT_W, y0 = 0.0, y1 = 0.5, y2 = 1.0;
        float g = GAP;
        float dist = 1e5;
        if (mask & 1u)  dist = min(dist, Segment(q, float2(x0 + g, y2), float2(x1 - g, y2)));   // a top
        if (mask & 2u)  dist = min(dist, Segment(q, float2(x1, y2 - g), float2(x1, y1 + g)));   // b upper right
        if (mask & 4u)  dist = min(dist, Segment(q, float2(x1, y1 - g), float2(x1, y0 + g)));   // c lower right
        if (mask & 8u)  dist = min(dist, Segment(q, float2(x0 + g, y0), float2(x1 - g, y0)));   // d bottom
        if (mask & 16u) dist = min(dist, Segment(q, float2(x0, y1 - g), float2(x0, y0 + g)));   // e lower left
        if (mask & 32u) dist = min(dist, Segment(q, float2(x0, y2 - g), float2(x0, y1 + g)));   // f upper left
        if (mask & 64u) dist = min(dist, Segment(q, float2(x0 + g, y1), float2(x1 - g, y1)));   // g middle
        return dist;
    }

    // 1 = number, 0 = panel, softened over one screen pixel.
    float TextMask(float2 uv)
    {
        float aspect = PanelAspect();
        float2 p = float2(uv.x * aspect, uv.y);              // panel-height units
        int count = (int)clamp(_CharCount, 0.0, 8.0);
        float gh = _GlyphHeight;

        float total = 0.0;                                   // text width (digit units), to center it
        [unroll] for (int k = 0; k < 8; k++) if (k < count) total += CharWidth(CharCode(k));
        total -= 0.26;                                       // no space after the last character

        float x = (aspect - total * gh) * 0.5;
        float y = (1.0 - gh) * 0.5;
        float dist = 1e5;
        [unroll] for (int j = 0; j < 8; j++)
        {
            if (j < count)
            {
                float code = CharCode(j);
                float2 q = (p - float2(x, y)) / gh;          // into this character's digit units
                dist = min(dist, CharDistance(code, q));
                x += CharWidth(code) * gh;
            }
        }
        float d = dist - _Stroke * 0.5;                      // inside the stroke when d < 0
        float aa = max(fwidth(d), 1e-5);
        return 1.0 - smoothstep(-aa, aa, d);
    }

    float BorderMask(float2 uv)
    {
        float aspect = PanelAspect();
        float2 p = float2(uv.x * aspect, uv.y);
        float2 e = min(p, float2(aspect, 1.0) - p);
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
                float text = TextMask(i.uv);
                if (_CutBackground > 0.5) clip(text - 0.5);
                fixed3 col = lerp(_BackColor.rgb, _BorderColor.rgb, BorderMask(i.uv));
                col = lerp(col, _TextColor.rgb, text);
                return fixed4(col, 1.0);
            }
            ENDCG
        }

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
                if (_CutBackground > 0.5) clip(TextMask(i.uv) - 0.5);
                return 0;
            }
            ENDCG
        }
    }
}
