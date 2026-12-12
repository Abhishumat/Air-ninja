Shader "FruitNinja/StylizedFruit"
{
    Properties
    {
        _Color ("Main Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 0.12
        _EmissionMap ("Emission Map", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Painterly LowPoly Shading)]
        _ShadowColor ("Shadow Tint", Color) = (0.58, 0.38, 0.44, 1)
        _ShadowThreshold ("Shadow Threshold", Range(-0.5, 0.5)) = -0.02
        _ShadowFeather ("Shadow Softness", Range(0.02, 0.45)) = 0.28
        _SubsurfaceColor ("Warm Bounce Tint", Color) = (1.0, 0.62, 0.36, 1)
        _SubsurfaceStrength ("Warm Bounce Strength", Range(0, 1)) = 0.16
        _FacetVariation ("Facet Paint Variation", Range(0, 0.25)) = 0.115
        _BrushScale ("Brush Dab Scale", Range(1, 24)) = 7.5
        _BrushStrength ("Brush Dab Strength", Range(0, 0.15)) = 0.045

        [Header(Matte Velvet and Soft Rim)]
        _SpecStrength ("Velvet Sheen Strength", Range(0, 1.0)) = 0.05
        _SpecSize ("Velvet Broadness", Range(2, 64)) = 8.0
        _GlossSheen ("Soft Highlight Lift", Range(0, 0.5)) = 0.03
        _RimColor ("Rim Bounce Color", Color) = (1.0, 0.90, 0.74, 1)
        _RimThreshold ("Rim Threshold", Range(0.2, 0.95)) = 0.56
        _RimStrength ("Rim Bounce Strength", Range(0, 1)) = 0.12

        [Header(Optional Subtle Edge)]
        _OutlineColor ("Edge Color", Color) = (0.12, 0.07, 0.05, 1)
        _OutlineWidth ("Edge Width", Range(0, 0.08)) = 0.0
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #include "AutoLight.cginc"

    sampler2D _MainTex;
    float4 _MainTex_ST;
    sampler2D _BumpMap;
    float4 _BumpMap_ST;
    sampler2D _EmissionMap;
    float4 _EmissionMap_ST;

    fixed4 _Color;
    float _BumpScale;
    fixed4 _EmissionColor;
    fixed4 _ShadowColor;
    float _ShadowThreshold;
    float _ShadowFeather;
    fixed4 _SubsurfaceColor;
    float _SubsurfaceStrength;
    float _FacetVariation;
    float _BrushScale;
    float _BrushStrength;
    float _SpecStrength;
    float _SpecSize;
    float _GlossSheen;
    fixed4 _RimColor;
    float _RimThreshold;
    float _RimStrength;

    // Hand-painted facet value + temperature shift + object-space painterly brush dabs
    fixed3 ApplyPainterlyPigment(fixed3 baseAlbedo, float3 objNormal, float3 objPos)
    {
        float3 qn = floor(normalize(objNormal + 1e-5) * 48.0 + 0.5);
        float h = frac(sin(dot(qn, float3(12.9898, 78.233, 37.719))) * 43758.5453);
        float delta = (h - 0.5) * 2.0 * _FacetVariation;

        float3 bpos = objPos * _BrushScale;
        float dab1 = sin(bpos.x * 3.1 + sin(bpos.y * 4.7 + bpos.z * 2.3));
        float dab2 = cos(bpos.y * 5.3 - bpos.z * 3.9 + bpos.x * 1.9);
        float brush = (dab1 * 0.6 + dab2 * 0.4) * _BrushStrength;

        float shift = delta + brush;
        // Warm highlights shift slightly golden; shadow facets deepen with richer saturation
        fixed3 pigmentShift = fixed3(1.0 + shift * 0.90, 1.0 + shift * 0.96, 1.0 + shift * 0.65);
        return saturate(baseAlbedo * pigmentShift);
    }

    float3 ComputeWorldNormal(float2 uv, float3 worldNormal, float3 worldTangent, float3 worldBitangent)
    {
        fixed3 tNormal = UnpackNormal(tex2D(_BumpMap, uv * _BumpMap_ST.xy + _BumpMap_ST.zw));
        tNormal.xy *= _BumpScale;
        tNormal = normalize(tNormal);

        float3x3 tbn = float3x3(
            normalize(worldTangent),
            normalize(worldBitangent),
            normalize(worldNormal)
        );
        return normalize(mul(tNormal, tbn));
    }
    ENDCG

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200

        // Pass 1: Matte painterly low-poly forward base
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                float3 objNormal : TEXCOORD6;
                SHADOW_COORDS(5)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldBitangent = cross(o.worldNormal, o.worldTangent) * tangentSign;
                o.objNormal = v.normal;
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 objPos = mul(unity_WorldToObject, float4(i.worldPos, 1.0)).xyz;
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;
                albedo.rgb = ApplyPainterlyPigment(albedo.rgb, i.objNormal, objPos);

                float3 worldNormal = ComputeWorldNormal(i.uv, i.worldNormal, i.worldTangent, i.worldBitangent);
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(lightDir + viewDir);

                float atten = SHADOW_ATTENUATION(i);
                float ndotl = dot(worldNormal, lightDir);

                // Soft painterly diffuse transition (matte gouache ramp, no harsh anime step)
                float litWeight = smoothstep(_ShadowThreshold - _ShadowFeather, _ShadowThreshold + _ShadowFeather, ndotl);
                litWeight *= lerp(0.55, 1.0, atten);

                fixed3 ambient = ShadeSH9(half4(worldNormal, 1.0)) * 0.55;
                fixed3 richShadowTint = lerp(_ShadowColor.rgb, saturate(albedo.rgb * 0.72 + _ShadowColor.rgb * 0.38), 0.58);
                fixed3 shadowCol = albedo.rgb * (richShadowTint + ambient * 0.65);
                fixed3 litCol = albedo.rgb * (_LightColor0.rgb * 0.88 + ambient * 0.70);
                fixed3 color = lerp(shadowCol, litCol, litWeight);

                // Warm painterly bounce along terminator
                float termDist = (ndotl - _ShadowThreshold) * 2.4;
                float bounceBand = exp(-termDist * termDist) * _SubsurfaceStrength * atten;
                color += albedo.rgb * _SubsurfaceColor.rgb * _LightColor0.rgb * bounceBand;

                // Soft matte velvet lift (tinted with pigment, never shiny plastic white)
                float nh = saturate(dot(worldNormal, halfDir));
                float velvet = pow(nh, max(2.0, _SpecSize)) * (_SpecStrength + _GlossSheen) * litWeight;
                color += lerp(albedo.rgb, _LightColor0.rgb, 0.35) * velvet;

                // Subtle ambient rim bounce to separate facets from wood background
                float fresnel = 1.0 - saturate(dot(viewDir, worldNormal));
                float rimMask = fresnel * saturate(ndotl * 0.4 + 0.6);
                float rim = smoothstep(_RimThreshold - 0.12, _RimThreshold + 0.12, rimMask) * _RimStrength;
                color += lerp(albedo.rgb, _RimColor.rgb, 0.55) * rim;

                // Emission (Bomb emblem)
                fixed3 emission = tex2D(_EmissionMap, i.uv * _EmissionMap_ST.xy + _EmissionMap_ST.zw).rgb * _EmissionColor.rgb;
                color += emission;

                return fixed4(saturate(color), albedo.a);
            }
            ENDCG
        }

        // Pass 2: Soft painterly ForwardAdd for Dojo Lantern Light & Rim Fill Light
        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode" = "ForwardAdd" }
            Blend One One
            ZWrite Off

            CGPROGRAM
            #pragma vertex vertAdd
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd_fullshadows

            struct appdataAdd
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct v2fAdd
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                float3 objNormal : TEXCOORD6;
                LIGHTING_COORDS(5, 7)
            };

            v2fAdd vertAdd(appdataAdd v)
            {
                v2fAdd o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
                float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
                o.worldBitangent = cross(o.worldNormal, o.worldTangent) * tangentSign;
                o.objNormal = v.normal;
                TRANSFER_VERTEX_TO_FRAGMENT(o);
                return o;
            }

            fixed4 fragAdd(v2fAdd i) : SV_Target
            {
                float3 objPos = mul(unity_WorldToObject, float4(i.worldPos, 1.0)).xyz;
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;
                albedo.rgb = ApplyPainterlyPigment(albedo.rgb, i.objNormal, objPos);

                float3 worldNormal = ComputeWorldNormal(i.uv, i.worldNormal, i.worldTangent, i.worldBitangent);
                float3 lightVec = _WorldSpaceLightPos0.xyz - i.worldPos * _WorldSpaceLightPos0.w;
                float3 lightDir = normalize(lightVec);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float ndotl = saturate(dot(worldNormal, lightDir) * 0.65 + 0.35);
                fixed3 diff = albedo.rgb * _LightColor0.rgb * (ndotl * atten * 0.24);
                return fixed4(diff, 0);
            }
            ENDCG
        }

        // Pass 3: Optional edge outline (skipped completely when _OutlineWidth <= 0.0005)
        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On

            CGPROGRAM
            #pragma vertex vertOut
            #pragma fragment fragOut

            struct appdataOut
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float3 smoothNormal : TEXCOORD3;
            };

            struct v2fOut
            {
                float4 pos : SV_POSITION;
            };

            fixed4 _OutlineColor;
            float _OutlineWidth;

            v2fOut vertOut(appdataOut v)
            {
                v2fOut o;
                if (_OutlineWidth <= 0.0005)
                {
                    o.pos = float4(0, 0, -2, 1);
                    return o;
                }
                float hasSmooth = step(0.01, dot(v.smoothNormal, v.smoothNormal));
                float3 extDir = normalize(lerp(v.normal, v.smoothNormal, hasSmooth));
                float3 pos = v.vertex.xyz + extDir * _OutlineWidth;
                o.pos = UnityObjectToClipPos(float4(pos, 1.0));
                return o;
            }

            fixed4 fragOut(v2fOut i) : SV_Target
            {
                clip(_OutlineWidth - 0.0005);
                return _OutlineColor;
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}
