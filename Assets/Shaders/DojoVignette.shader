Shader "FruitNinja/DojoVignette"
{
    Properties
    {
        _EdgeColor ("Edge Dark Color", Color) = (0.08, 0.08, 0.1, 0.75)   // Neutral cool-charcoal shadow
        //_WarmColor ("Center Tint", Color) = (1.0, 0.96, 0.9, 0.05)         // Very subtle, universal warmth (or set alpha to 0)
        _Radius ("Inner Clear Radius", Float) = 0.45
        _Softness ("Falloff Softness", Float) = 0.50
    }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            fixed4 _EdgeColor;
            fixed4 _WarmColor;
            float _Radius;
            float _Softness;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 centered = i.uv - float2(0.5, 0.5);
                centered.x *= 1.15;
                float d = length(centered);
                float edgeMask = smoothstep(_Radius, _Radius + _Softness, d);
                float warmMask = 1.0 - smoothstep(0.0, 0.65, d);

                fixed4 col;
                col.rgb = lerp(_WarmColor.rgb, _EdgeColor.rgb, edgeMask);
                col.a = lerp(_WarmColor.a * warmMask, _EdgeColor.a, edgeMask);
                return col;
            }
            ENDCG
        }
    }
}
