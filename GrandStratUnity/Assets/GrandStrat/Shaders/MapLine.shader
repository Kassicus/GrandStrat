// Map lines (borders, coasts, outlines) that keep a constant width on screen.
//
// Mesh vertices sit on the line's centre. UV0.xy is the direction to push a vertex sideways and
// UV0.z is the side it is on (+1 or -1); see MapMeshBuilder.BuildLines. The push is measured in
// pixels, using globals that WorldMapView sets for each camera, and the edge is anti-aliased here
// so lines stay crisp without MSAA.
Shader "GrandStrat/MapLine"
{
    Properties
    {
        _Color ("Color", Color) = (0, 0, 0, 1)
        _WidthPx ("Width (pixels at 1080p)", Float) = 1.5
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 edge : TEXCOORD0; // x: signed distance from the centre line in pixels, y: half the line width
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _WidthPx;
            CBUFFER_END

            // Set per camera by WorldMapView.
            float _MapUnitsPerPixel;
            float _MapLineScale;

            Varyings Vert(Attributes input)
            {
                Varyings output;

                float halfWidth = 0.5 * _WidthPx * max(_MapLineScale, 1.0);
                float reach = halfWidth + 1.0; // one extra pixel for the anti-aliased edge

                float3 position = input.positionOS.xyz;
                position.xy += input.extrusion.xy * (reach * _MapUnitsPerPixel);

                output.positionCS = TransformObjectToHClip(position);
                output.edge = float2(input.extrusion.z * reach, halfWidth);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half coverage = saturate(input.edge.y + 0.5 - abs(input.edge.x));
                return half4(_Color.rgb, _Color.a * coverage);
            }
            ENDHLSL
        }
    }
}
