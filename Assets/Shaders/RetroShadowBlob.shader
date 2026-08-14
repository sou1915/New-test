// Flat shadow blobs under players and the ball.
//
// Real-time shadows are the first thing to go on a low-end phone, and a soft dark ellipse under
// each player is what late-1990s football games used anyway, so this is both faithful and free.
Shader "Dugout/RetroShadowBlob"
{
    Properties
    {
        _Color ("Shadow Colour", Color) = (0,0,0,0.35)
        _Softness ("Edge Softness", Range(0.01, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" }
        LOD 100

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Offset -1, -1

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 2.0

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 local : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float _Softness;

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                // The quad is built centred on the origin, so object space doubles as a radial
                // coordinate and no UVs need to be stored on the mesh.
                o.local = v.vertex.xz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float distance = length(i.local) * 2.0;
                float alpha = 1.0 - smoothstep(1.0 - _Softness, 1.0, distance);
                return fixed4(_Color.rgb, _Color.a * alpha);
            }
            ENDCG
        }
    }

    Fallback Off
}
