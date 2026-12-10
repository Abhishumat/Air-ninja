Shader "FruitNinja/StylizedFruit"
{
    Properties
    {
        _Color ("Main Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 0.4

        [Header(Cel Shading)]
        _ShadowColor ("Shadow Tint", Color) = (0.46, 0.38, 0.54, 1)
        _ShadowThreshold ("Shadow Threshold", Range(-0.5, 0.5)) = 0.08
        _ShadowFeather ("Shadow Feather", Range(0.005, 0.25)) = 0.045

        [Header(Stylized Specular and Rim)]
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.30
        _SpecSize ("Specular Crispness", Range(8, 128)) = 48.0
        _RimColor ("Rim Color", Color) = (1.0, 0.94, 0.80, 1)
        _RimThreshold ("Rim Threshold", Range(0.3, 0.95)) = 0.68
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.26

        [Header(Ink Outline)]
        _OutlineColor ("Outline Color", Color) = (0.11, 0.06, 0.05, 1)
        _OutlineWidth ("Outline Width", Range(0, 0.08)) = 0.022
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200

        // Pass 1: Cel-shaded forward base
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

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
                SHADOW_COORDS(5)
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _BumpMap;
            float4 _BumpMap_ST;
            fixed4 _Color;
            float _BumpScale;
            fixed4 _ShadowColor;
            float _ShadowThreshold;
            float _ShadowFeather;
            float _SpecStrength;
            float _SpecSize;
            fixed4 _RimColor;
            float _RimThreshold;
            float _RimStrength;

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
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;

                // Tangent-space normal map
                fixed3 tNormal = UnpackNormal(tex2D(_BumpMap, i.uv * _BumpMap_ST.xy + _BumpMap_ST.zw));
                tNormal.xy *= _BumpScale;
                tNormal = normalize(tNormal);

                float3x3 tbn = float3x3(
                    normalize(i.worldTangent),
                    normalize(i.worldBitangent),
                    normalize(i.worldNormal)
                );
                float3 worldNormal = normalize(mul(tNormal, tbn));

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(lightDir + viewDir);

                float atten = SHADOW_ATTENUATION(i);
                float ndotl = dot(worldNormal, lightDir);

                // Crisp 2-band cel ramp with subtle feather
                float toon = smoothstep(_ShadowThreshold - _ShadowFeather, _ShadowThreshold + _ShadowFeather, ndotl);
                toon *= lerp(0.35, 1.0, atten);

                fixed3 ambient = ShadeSH9(half4(worldNormal, 1.0)) * 0.35;
                fixed3 shadowCol = albedo.rgb * (_ShadowColor.rgb + ambient * 0.4);
                fixed3 litCol = albedo.rgb * (_LightColor0.rgb * 0.95 + ambient);
                fixed3 color = lerp(shadowCol, litCol, toon);

                // Crisp cartoon specular highlight
                float nh = saturate(dot(worldNormal, halfDir));
                float specVal = pow(nh, _SpecSize);
                float spec = smoothstep(0.35, 0.42, specVal) * _SpecStrength * toon;
                color += _LightColor0.rgb * spec;

                // Crisp stylized rim light on the lit silhouette
                float fresnel = 1.0 - saturate(dot(viewDir, worldNormal));
                float rimMask = fresnel * saturate(ndotl * 0.5 + 0.5);
                float rim = smoothstep(_RimThreshold - 0.04, _RimThreshold + 0.04, rimMask) * _RimStrength;
                color += lerp(albedo.rgb, _RimColor.rgb, 0.55) * rim;

                return fixed4(color, albedo.a);
            }
            ENDCG
        }

        // Pass 2: Inverted-hull ink outline
        Pass
        {
            Name "OUTLINE"
            Cull Front
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            fixed4 _OutlineColor;
            float _OutlineWidth;

            v2f vert(appdata v)
            {
                v2f o;
                float3 pos = v.vertex.xyz + normalize(v.normal) * _OutlineWidth;
                o.pos = UnityObjectToClipPos(float4(pos, 1.0));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}
