Shader "Hidden/FruitNinja/PainterlyPostProcess"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _PaintStrength ("Painterly Blend", Range(0, 1)) = 0.48
        _BrushRadius ("Brush Radius", Range(0.5, 3.0)) = 1.55
        _CanvasGrain ("Canvas Grain", Range(0, 0.15)) = 0.030
        _ShadowTint ("Shadow Tint", Color) = (0.88, 0.92, 1.06, 1)
        _HighlightTint ("Highlight Tint", Color) = (1.06, 1.01, 0.95, 1)
        _Saturation ("Saturation", Range(0.5, 1.5)) = 1.08
        _Contrast ("Contrast", Range(0.7, 1.4)) = 1.04
        _VignetteStrength ("Vignette Strength", Range(0, 0.8)) = 0.22
        _VignetteColor ("Vignette Color", Color) = (0.04, 0.08, 0.16, 1)

        // Depth of Field (near falling fragments blur cleanly)
        _FocusDistance ("Focus Distance", Float) = 30.8
        _NearFocusStart ("Near Blur Start", Float) = 27.2
        _NearFocusFull ("Near Blur Full", Float) = 13.5
        _DofMaxBlurPixels ("DoF Max Blur Pixels", Float) = 11.5
        _FarBlurStrength ("Far Blur Strength", Range(0, 0.6)) = 0.14

        // Volumetric Light Shafts + Depth Mist + Side Glow
        _VolumetricSourceUV ("Volumetric Source UV", Vector) = (0.50, 0.72, 0, 0)
        _VolumetricColor ("Volumetric Ray Color", Color) = (0.55, 0.82, 1.0, 1)
        _VolumetricRayStrength ("Volumetric Ray Strength", Range(0, 1.5)) = 0.42
        _VolumetricDecay ("Volumetric Decay", Range(0.4, 0.98)) = 0.90
        _DepthMistColor ("Depth Mist Color", Color) = (0.10, 0.18, 0.34, 1)
        _DepthMistStrength ("Depth Mist Strength", Range(0, 0.8)) = 0.18
        _SideLightColor ("Side Glow Color", Color) = (1.0, 0.46, 0.14, 1)
        _SideLightGlowStrength ("Side Glow Strength", Range(0, 1.0)) = 0.28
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
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            float _PaintStrength;
            float _BrushRadius;
            float _CanvasGrain;
            fixed4 _ShadowTint;
            fixed4 _HighlightTint;
            float _Saturation;
            float _Contrast;
            float _VignetteStrength;
            fixed4 _VignetteColor;

            float _FocusDistance;
            float _NearFocusStart;
            float _NearFocusFull;
            float _DofMaxBlurPixels;
            float _FarBlurStrength;

            float4 _VolumetricSourceUV;
            fixed4 _VolumetricColor;
            float _VolumetricRayStrength;
            float _VolumetricDecay;
            fixed4 _DepthMistColor;
            float _DepthMistStrength;
            fixed4 _SideLightColor;
            float _SideLightGlowStrength;

            float SampleEyeDepth(float2 uv)
            {
                float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(saturate(uv), 0, 0));
                return LinearEyeDepth(raw);
            }

            float3 GatherDofSample(float2 uv, float centerDepth, float centerCoc)
            {
                float3 centerCol = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
                if (_DofMaxBlurPixels <= 0.05) return centerCol;

                // 10 Golden-Angle Poisson taps for soft foreground bokeh blur
                static const float2 kPoisson[10] = {
                    float2( 0.28,  0.00),
                    float2(-0.29,  0.34),
                    float2( 0.05, -0.54),
                    float2( 0.56,  0.32),
                    float2(-0.68, -0.18),
                    float2( 0.36, -0.68),
                    float2(-0.24,  0.79),
                    float2(-0.82,  0.42),
                    float2( 0.88, -0.28),
                    float2( 0.14,  0.96)
                };

                float scale = max(1.0, _ScreenParams.y / 1080.0);
                float2 blurStep = _MainTex_TexelSize.xy * (_DofMaxBlurPixels * scale);

                float3 accum = centerCol * (0.25 + centerCoc);
                float totalWeight = 0.25 + centerCoc;

                for (int k = 0; k < 10; k++)
                {
                    float2 tapUv = saturate(uv + kPoisson[k] * blurStep * max(0.35, centerCoc));
                    float tapDepth = SampleEyeDepth(tapUv);
                    float tapNear = 1.0 - smoothstep(_NearFocusFull, _NearFocusStart, tapDepth);
                    float tapFar = smoothstep(_FocusDistance + 3.0, _FocusDistance + 18.0, tapDepth) * _FarBlurStrength;
                    float tapCoc = max(tapNear, tapFar);

                    // Foreground out-of-focus fruits bleed softly across sharp background silhouette edges
                    float w = max(centerCoc * 0.85, tapNear * 1.15);
                    if (w > 0.01)
                    {
                        float3 tapCol = tex2Dlod(_MainTex, float4(tapUv, 0, 0)).rgb;
                        accum += tapCol * w;
                        totalWeight += w;
                    }
                }

                float3 blurred = accum / max(totalWeight, 1e-4);
                return lerp(centerCol, blurred, saturate(max(centerCoc, totalWeight * 0.42)));
            }

            void EvalQuadrant(float2 uv, float2 stepUv, int startX, int startY, out float3 meanCol, out float lumVar)
            {
                float3 sum = float3(0.0, 0.0, 0.0);
                float3 sumSq = float3(0.0, 0.0, 0.0);

                for (int y = 0; y < 3; y++)
                {
                    for (int x = 0; x < 3; x++)
                    {
                        float2 offset = float2((float)(startX + x), (float)(startY + y)) * stepUv;
                        float3 s = tex2Dlod(_MainTex, float4(saturate(uv + offset), 0, 0)).rgb;
                        sum += s;
                        sumSq += s * s;
                    }
                }

                const float invN = 1.0 / 9.0;
                meanCol = sum * invN;
                float3 varRgb = abs(sumSq * invN - meanCol * meanCol);
                lumVar = dot(varRgb, float3(0.299, 0.587, 0.114));
            }

            float ComputeVolumetricGodRays(float2 uv)
            {
                if (_VolumetricRayStrength <= 0.001) return 0.0;

                float2 lightUv = _VolumetricSourceUV.xy;
                float2 delta = (uv - lightUv) * (1.0 / 10.0) * 0.82;
                float2 sampleUv = uv;
                float illuminationDecay = 1.0;
                float rays = 0.0;

                for (int s = 0; s < 10; s++)
                {
                    sampleUv -= delta;
                    float d = SampleEyeDepth(sampleUv);
                    // Background sky/wall lies beyond playfield fruits (depth > FocusDistance + 1.5)
                    float bgMask = smoothstep(_FocusDistance + 1.2, _FocusDistance + 4.2, d);
                    float3 skyLum = tex2Dlod(_MainTex, float4(saturate(sampleUv), 0, 0)).rgb;
                    float lum = dot(skyLum, float3(0.299, 0.587, 0.114));
                    rays += bgMask * (0.35 + lum * 0.65) * illuminationDecay;
                    illuminationDecay *= _VolumetricDecay;
                }

                float distFromLight = length((uv - lightUv) * float2(_ScreenParams.x / max(1.0, _ScreenParams.y), 1.0));
                float radialMask = exp(-distFromLight * 1.45);
                return (rays / 10.0) * radialMask;
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float eyeDepth = SampleEyeDepth(uv);

                float nearCoc = 1.0 - smoothstep(_NearFocusFull, _NearFocusStart, eyeDepth);
                float farCoc = smoothstep(_FocusDistance + 3.0, _FocusDistance + 18.0, eyeDepth) * _FarBlurStrength;
                float centerCoc = saturate(max(nearCoc, farCoc));

                // 1. Depth-of-Field foreground bokeh blur + Kuwahara painterly brush strokes
                float3 dofCol = GatherDofSample(uv, eyeDepth, centerCoc);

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

                // Keep blurred foreground falling pieces velvety smooth without re-sharpening edges
                float effectivePaint = _PaintStrength * (1.0 - saturate(nearCoc * 0.85));
                float3 col = lerp(dofCol, paintCol, effectivePaint);

                // 2. Depth Mist & Occluded Volumetric God Rays + Side Light Bloom
                float bgDepthMask = smoothstep(_FocusDistance - 1.5, _FocusDistance + 9.0, eyeDepth);
                col = lerp(col, _DepthMistColor.rgb, saturate(bgDepthMask * _DepthMistStrength));

                float rays = ComputeVolumetricGodRays(uv);
                col += _VolumetricColor.rgb * (rays * _VolumetricRayStrength);

                if (_SideLightGlowStrength > 0.001)
                {
                    float edgeX = pow(saturate(abs(uv.x - 0.5) * 2.0), 2.1);
                    float bandY = exp(-pow((uv.y - 0.40) * 1.9, 2.0));
                    float depthWrap = lerp(0.45, 1.0, bgDepthMask);
                    col += _SideLightColor.rgb * (edgeX * bandY * depthWrap * _SideLightGlowStrength);
                }

                // 3. Subtle canvas / paper tooth weave
                float2 px = uv * _ScreenParams.xy;
                float weave = sin(px.x * 0.85) * cos(px.y * 0.85) * 0.5
                            + (frac(sin(dot(floor(px * 0.5), float2(12.9898, 78.233))) * 43758.5453) - 0.5);
                col += col * (weave * _CanvasGrain * (1.0 - saturate(nearCoc * 0.6)));

                // 4. Painterly split-tone shadow / highlight grading & contrast
                float lum = dot(col, float3(0.299, 0.587, 0.114));
                float3 grade = lerp(_ShadowTint.rgb, _HighlightTint.rgb, smoothstep(0.12, 0.88, lum));
                col *= grade;

                float gradedLum = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(float3(gradedLum, gradedLum, gradedLum), col, _Saturation);
                col = saturate((col - 0.5) * _Contrast + 0.5);

                // 5. Soft edge vignette
                float2 centered = (uv - 0.5) * float2(1.15, 1.0);
                float vig = smoothstep(0.38, 0.88, dot(centered, centered));
                col = lerp(col, _VignetteColor.rgb, saturate(vig * _VignetteStrength));

                return fixed4(saturate(col), 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}
