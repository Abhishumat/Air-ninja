Shader "FruitNinja/JuiceSplatter"
{
    Properties
    {
        _MainTex ("Splatter Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (1, 0.2, 0.2, 0.85)
        _WetSpecular ("Wet Specular Strength", Range(0, 1.5)) = 0.45
        _Glossiness ("Wet Glossiness", Range(8, 128)) = 56.0
        _WoodNormalBlend ("Wood Normal Influence", Range(0, 1.5)) = 0.95
    }
    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "LightMode" = "ForwardBase"
        }
        LOD 100
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                float3 worldPos : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _WetSpecular;
            float _Glossiness;
            float _WoodNormalBlend;

            // Dynamically synced from the active Background material by DojoAtmosphere
            sampler2D _WoodNormalMap;
            float4 _WoodNormalMap_ST;
            float _WoodBumpScale;
            float _WoodHasNormal;
            float4x4 _WoodWorldToLocal;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                fixed4 col = tex * i.color;
                if (col.a <= 0.002) discard;

                // Project fragment world position onto the Background plane's UV space
                float3 bgLocal = mul(_WoodWorldToLocal, float4(i.worldPos, 1.0)).xyz;
                float2 bgUV = float2(0.5 - bgLocal.x * 0.1, 0.5 - bgLocal.z * 0.1);
                float2 woodUV = bgUV * _WoodNormalMap_ST.xy + _WoodNormalMap_ST.zw;

                float3 tangentNormal = float3(0, 0, 1);
                if (_WoodHasNormal > 0.5)
                {
                    tangentNormal = UnpackNormal(tex2D(_WoodNormalMap, woodUV));
                    tangentNormal.xy *= (_WoodBumpScale * _WoodNormalBlend);
                }

                // Subtle liquid meniscus normal at the splatter rim
                float dx = ddx(tex.a);
                float dy = ddy(tex.a);
                tangentNormal.xy += float2(-dx, -dy) * 1.8;
                tangentNormal = normalize(tangentNormal);

                // Background wall faces -Z toward camera: T=(1,0,0), B=(0,1,0), N=(0,0,-1)
                float3 worldNormal = normalize(float3(tangentNormal.x, tangentNormal.y, -tangentNormal.z));

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 halfDir = normalize(lightDir + viewDir);

                float ndotl = saturate(dot(worldNormal, lightDir));
                float wrapDiffuse = saturate(ndotl * 0.72 + 0.28);
                fixed3 ambient = ShadeSH9(half4(worldNormal, 1.0)) * 0.65;
                fixed3 litColor = col.rgb * (_LightColor0.rgb * wrapDiffuse + ambient + 0.22);

                // Glossy wet highlight synced with the wood grain
                float spec = pow(saturate(dot(worldNormal, halfDir)), _Glossiness) * _WetSpecular;
                litColor += _LightColor0.rgb * spec * tex.a;

                // Subtle darker liquid rim for depth against the wood
                float rimDarken = lerp(0.82, 1.0, smoothstep(0.1, 0.55, tex.a));
                litColor *= rimDarken;

                return fixed4(saturate(litColor), col.a);
            }
            ENDCG
        }
    }
}
