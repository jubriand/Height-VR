// Ombre portée « peinte » au sol : assombrit (multiplie) ce qui est déjà dessiné, une seule fois même
// quand plusieurs ombres se recouvrent (stencil). Compatible instancing et rendu stéréo du Quest.
Shader "VRStudy/GroundShadow"
{
    Properties
    {
        _Color ("Teinte de l'ombre (multiplie)", Color) = (0.50, 0.54, 0.64, 1)
        _MainTex ("Masque (alpha, optionnel)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Cull Off
            Blend DstColor Zero
            Stencil { Ref 77 Comp NotEqual Pass Replace }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                fixed4 c = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed a = tex2D(_MainTex, i.uv).a;
                clip(a - 0.02);
                fixed4 col = lerp(fixed4(1,1,1,1), c, a);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, fixed4(1,1,1,1));   // l'ombre s'estompe dans la brume
                return col;
            }
            ENDCG
        }
    }
}
