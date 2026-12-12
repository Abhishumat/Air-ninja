Shader "Hidden/FruitNinja/PainterlyPostProcess"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _PaintStrength ("Painterly Blend", Range(0, 1)) = 0.52
        _BrushRadius ("Brush Radius", Range(0.5, 3.0)) = 1.65
        _CanvasGrain ("Canvas Grain", Range(0, 0.15)) = 0.032
        _ShadowTint ("Shadow Tint", Color) = (0.88, 0.92, 1.06, 1)
        _HighlightTint ("Highlight Tint", Color) = (1.06, 1.01, 0.95, 1)
        _Saturation ("Saturation", Range(0.5, 1.5)) = 1.08
        _Contrast ("Contrast", Range(0.7, 1.4)) = 1.04
        _VignetteStrength ("Vignette Strength", Range(0, 0.8)) = 0.24
        _VignetteColor ("Vignette Color", Color) = (0.04, 0.08, 0.16, 1)
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            float _PaintStrength;
            float _BrushRadius;
            float _CanvasGrain;
            fixed4 _ShadowTint;
            fixed4 _HighlightTint;
            float _Saturation;
            float _Contrast;
            float _VignetteStrength;
            fixed4 _VignetteColor;

            void EvalQuadrant(float2 uv, float2 stepUv, int startX, int startY, out float3 meanCol, out float lumVar)
            {
                float3 sum = float3(0.0, 0.0, 0.0);
                float3 sumSq = float3(0.0, 0.0, 0.0);

                for (int y = 0; y < 3; y++)
                {
                    for (int x = 0; x < 3; x++)
                    {
                        float2 offset = float2((float)(startX + x), (float)(startY + y)) * stepUv;
                        float3 s = tex2D(_MainTex, saturate(uv + offset)).rgb;
                        sum += s;
                        sumSq += s * s;
                    }
                }

                const float invN = 1.0 / 9.0;
                meanCol = sum * invN;
                float3 varRgb = abs(sumSq * invN - meanCol * meanCol);
                lumVar = dot(varRgb, float3(0.299, 0.587, 0.114));
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                fixed4 sharp = tex2D(_MainTex, uv);

                float scale = max(1.0, _ScreenParams.y / 1080.0);
                float2 stepUv = _MainTex_TexelSize.xy * (_BrushRadius * scale * 0.85);

                float3 m0, m1, m2, m3;
                float v0, v1, v2, v3;
                EvalQuadrant(uv, stepUv, -2, -2, m0, v0);
                EvalQuadrant(uv, stepUv,  0, -2, m1, v1);
                EvalQuadrant(uv, stepUv, -2,  0, m2, v2);
                EvalQuadrant(uv, stepUv,  0,  0, m3, v3);

                float3 paintCol = m0;
                float minVar = v0;
                if (v1 < minVar) { minVar = v1; paintCol = m1; }
                if (v2 < minVar) { minVar = v2; paintCol = m2; }
                if (v3 < minVar) { paintCol = m3; }

                float3 col = lerp(sharp.rgb, paintCol, _PaintStrength);

                // Subtle canvas / cold-press paper weave + brush tooth
                float2 px = uv * _ScreenParams.xy;
                float weave = sin(px.x * 0.85) * cos(px.y * 0.85) * 0.5
                            + (frac(sin(dot(floor(px * 0.5), float2(12.9898, 78.233))) * 43758.5453) - 0.5);
                col += col * (weave * _CanvasGrain);

                // Painterly split-tone shadow / highlight grading
                float lum = dot(col, float3(0.299, 0.587, 0.114));
                float3 grade = lerp(_ShadowTint.rgb, _HighlightTint.rgb, smoothstep(0.12, 0.88, lum));
                col *= grade;

                // Vibrance & gentle contrast
                float gradedLum = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(float3(gradedLum, gradedLum, gradedLum), col, _Saturation);
                col = saturate((col - 0.5) * _Contrast + 0.5);

                // Soft atmospheric edge vignette
                float2 centered = (uv - 0.5) * float2(1.15, 1.0);
                float vig = smoothstep(0.38, 0.88, dot(centered, centered));
                col = lerp(col, _VignetteColor.rgb, saturate(vig * _VignetteStrength));

                return fixed4(saturate(col), sharp.a);
            }
            ENDCG
        }
    }

    Fallback Off
}
