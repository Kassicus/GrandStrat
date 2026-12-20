// City markers: round dots that keep a constant size on screen.
//
// Each city is a quad whose four vertices all sit on the city. UV0.xy is the corner the vertex
// belongs to (-1 or +1 each way), UV0.z the dot's diameter in pixels at 1080p, and UV0.w is 1 for a
// national capital. The vertex colour says which tier the city is in: red for tier 1, green for
// tier 2, blue for tier 3, alpha for tier 4. WorldMapView sets how visible each tier is for the
// camera's zoom, so smaller cities appear as the view closes in.
Shader "GrandStrat/MapPoint"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _CapitalColor ("Capital Color", Color) = (1, 0.85, 0.4, 1)
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlinePx ("Outline Width (pixels at 1080p)", Float) = 1.4
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 corner : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 disc : TEXCOORD0; // xy: offset from the centre in pixels, z: radius, w: outline width
                half2 look : TEXCOORD1;  // x: visibility, y: 1 for a capital
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CapitalColor;
                half4 _OutlineColor;
                float _OutlinePx;
            CBUFFER_END

            // Set per camera by WorldMapView.
            float _MapUnitsPerPixel;
            float _MapLineScale;
            float4 _MapCityTierFade;

            Varyings Vert(Attributes input)
            {
                Varyings output;

                half visibility = saturate(dot(input.color, _MapCityTierFade));
                float scale = max(_MapLineScale, 1.0);
                float radius = 0.5 * input.corner.z * scale;
                float reach = (radius + 1.0) * step(0.004, visibility); // one extra pixel for the anti-aliased edge

                float3 position = input.positionOS.xyz;
                position.xy += input.corner.xy * (reach * _MapUnitsPerPixel);

                output.positionCS = TransformObjectToHClip(position);
                output.disc = float4(input.corner.xy * reach, radius, _OutlinePx * scale);
                output.look = half2(visibility, input.corner.w);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float distance = length(input.disc.xy);
                float radius = input.disc.z;

                half disc = saturate(radius + 0.5 - distance);
                half inside = saturate(radius - input.disc.w + 0.5 - distance);

                // A capital is a ring around a dot; any other city is a plain dot.
                half capital = step(0.5, input.look.y);
                half4 fill = lerp(_Color, _CapitalColor, capital);
                half core = saturate(radius * 0.34 + 0.5 - distance) * capital;

                half4 color = lerp(_OutlineColor, fill, inside);
                color = lerp(color, _OutlineColor, core);
                color.a *= disc * input.look.x;
                return color;
            }
            ENDHLSL
        }
    }
}
