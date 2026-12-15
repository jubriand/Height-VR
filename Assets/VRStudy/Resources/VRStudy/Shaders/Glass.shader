// Verre feuilleté épais (plancher et planche de la variante « planche en verre ») :
// presque transparent de face, reflet de la ville (sonde de reflets) qui augmente en incidence rasante
// (Fresnel), reflet du soleil, poussière / traces légères pour qu'on voie qu'il y a une surface,
// et tranche verte bien visible (comme le vrai verre épais). Stéréo instancié (Quest).
Shader "VRStudy/Glass"
{
    Properties
    {
        _Tint ("Teinte (alpha = opacité de face)", Color) = (0.80, 0.92, 0.90, 0.08)
        _EdgeColor ("Tranche", Color) = (0.30, 0.58, 0.50, 0.85)
        _DirtTex ("Poussière / traces", 2D) = "black" {}
        _DirtStrength ("Force des traces", Range(0, 1)) = 0.35
        _Reflect ("Force du reflet", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off
            ZTest LEqual
            Cull Back
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            fixed4 _Tint, _EdgeColor;
            sampler2D _DirtTex;
            float4 _DirtTex_ST;
            float _DirtStrength, _Reflect;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wp : TEXCOORD0;
                float3 wn : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float side : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv, _DirtTex);
                o.side = 1 - abs(v.normal.y);   // 1 sur la tranche (faces latérales du pavé), 0 dessus / dessous
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.wn);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float ndv = saturate(dot(n, v));
                float fres = 0.04 + 0.96 * pow(1 - ndv, 5);
                float3 r = reflect(-v, n);
                half4 envS = UNITY_SAMPLE_TEXCUBE(unity_SpecCube0, r);
                float3 env = DecodeHDR(envS, unity_SpecCube0_HDR);
                float dirt = tex2D(_DirtTex, i.uv).r * _DirtStrength;
                float3 l = normalize(_WorldSpaceLightPos0.xyz);
                float spec = pow(saturate(dot(n, normalize(l + v))), 600) * 6;

                float a = saturate(_Tint.a + fres * 0.9 + dirt * 0.6);
                float3 col = _Tint.rgb * _Tint.a + env * fres * _Reflect + dirt * float3(0.55, 0.55, 0.52) * 0.6
                           + spec * _LightColor0.rgb;
                if (i.side > 0.5)
                {
                    // tranche : verre vu dans l'épaisseur, vert et peu transparent
                    a = _EdgeColor.a;
                    col = _EdgeColor.rgb * _EdgeColor.a + env * 0.15;
                }
                return float4(col, a);
            }
            ENDCG
        }
    }
}
