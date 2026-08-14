// Late-1990s console look, reproduced deliberately rather than by accident.
//
// Three things define that era's rendering and all three are here:
//   * vertex snapping — geometry is quantised to a low-resolution grid in clip space, which
//     produces the characteristic wobble as objects move
//   * vertex lighting only — one directional term evaluated per vertex, never per pixel
//   * no texture filtering to speak of — this shader is vertex-coloured, so there is nothing to
//     filter at all, which is also why the whole match needs no textures
//
// It is also, conveniently, about the cheapest thing a mobile GPU can be asked to draw.
Shader "Dugout/RetroVertexLit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _SnapResolution ("Vertex Snap Resolution", Float) = 160
        _AmbientBoost ("Ambient Boost", Range(0,1)) = 0.45
        _LightDir ("Light Direction", Vector) = (0.35, 0.85, 0.4, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 100

        Pass
        {
            Tags { "LightMode" = "Always" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 2.0

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float fog : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float _SnapResolution;
            float _AmbientBoost;
            float4 _LightDir;

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float4 clip = UnityObjectToClipPos(v.vertex);

                // Vertex snapping. Quantising in clip space (after the perspective divide is
                // accounted for by multiplying back through w) is what gives the era's wobble
                // without breaking depth.
                if (_SnapResolution > 0.0)
                {
                    float2 grid = _SnapResolution / max(clip.w, 0.0001);
                    clip.xy = floor(clip.xy * grid + 0.5) / grid;
                }

                o.pos = clip;

                // One directional term, evaluated per vertex. No specular, no shadows.
                float3 worldNormal = UnityObjectToWorldNormal(v.normal);
                float3 lightDir = normalize(_LightDir.xyz);
                float ndotl = saturate(dot(worldNormal, lightDir));
                float lighting = _AmbientBoost + (1.0 - _AmbientBoost) * ndotl;

                o.color = v.color * _Color;
                o.color.rgb *= lighting;

                float viewDistance = length(UnityObjectToViewPos(v.vertex));
                o.fog = saturate((viewDistance - 55.0) / 140.0);

                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed3 fogColour = fixed3(0.16, 0.19, 0.24);
                fixed3 rgb = lerp(i.color.rgb, fogColour, i.fog);
                return fixed4(rgb, i.color.a);
            }
            ENDCG
        }
    }

    Fallback "Unlit/Color"
}
