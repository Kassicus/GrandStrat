// Map lines (borders, coasts, outlines) that keep a constant width on screen.
//
// Mesh vertices sit on the line's centre. UV0.xy is the direction to push a vertex sideways and
// UV0.z is the side it is on (+1 or -1); see MapMeshBuilder. The push is measured in pixels, using
// globals that WorldMapView sets for each camera, and the edge is anti-aliased here so lines stay
// crisp without MSAA.
//
// A line can be drawn in one of two styles, chosen per vertex by the red channel of the vertex
// colour: 1 for the main style, 0 for the secondary one. The border mesh uses this to draw country
// borders and province borders from one mesh, and to switch a border between the two when a
// province changes hands. The secondary style fades with the camera's zoom. Meshes without vertex
// colours draw in the main style.
Shader "GrandStrat/MapLine"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0, 0, 1)
        _WidthPx ("Width (pixels at 1080p)", Float) = 1.5
        _SecondaryColor ("Secondary Color", Color) = (0, 0, 0, 0.4)
        _SecondaryWidthPx ("Secondary Width (pixels at 1080p)", Float) = 1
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
                float3 extrusion : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 edge : TEXCOORD0; // x: signed distance from the centre line in pixels, y: half the line width
                half4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _WidthPx;
                half4 _SecondaryColor;
                float _SecondaryWidthPx;
            CBUFFER_END

            // Set per camera by WorldMapView.
            float _MapUnitsPerPixel;
            float _MapLineScale;
            float _MapProvinceFade;

            Varyings Vert(Attributes input)
            {
                Varyings output;

                half main = step(0.5, input.color.r);
                half4 color = lerp(_SecondaryColor, _Color, main);
                color.a *= lerp(saturate(_MapProvinceFade), 1.0, main);

                float halfWidth = 0.5 * lerp(_SecondaryWidthPx, _WidthPx, main) * max(_MapLineScale, 1.0);
                float reach = halfWidth + 1.0; // one extra pixel for the anti-aliased edge

                // A line that can't be seen is left with no width, so it costs nothing to draw.
                reach *= step(0.004, color.a);

                float3 position = input.positionOS.xyz;
                position.xy += input.extrusion.xy * (reach * _MapUnitsPerPixel);

                output.positionCS = TransformObjectToHClip(position);
                output.edge = float2(input.extrusion.z * reach, halfWidth);
                output.color = color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half coverage = saturate(input.edge.y + 0.5 - abs(input.edge.x));
                return half4(input.color.rgb, input.color.a * coverage);
            }
            ENDHLSL
        }
    }
}
