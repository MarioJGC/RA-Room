// Visualización de la malla 3D de la habitación que genera el Quest.
// Para que se lea la forma de cada objeto:
//  - Primero se escribe solo la profundidad: cada píxel muestra únicamente la superficie más cercana
//    (antes se veían a la vez las caras de delante y de detrás, y la malla parecía un lío de líneas).
//  - Las superficies se sombrean según hacia dónde miran (suelo, techo y cada orientación de pared o lateral
//    con un tono distinto) y encima se dibuja una rejilla suave.
// La malla escaneada no tiene coordenadas de textura, así que la rejilla se calcula a partir de la posición
// en el mundo, proyectada en los tres ejes según la orientación de la superficie (triplanar).
Shader "RARoom/RoomMeshGrid"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 0.85, 1, 1)
        _FillAlpha ("Opacidad de las superficies", Range(0, 1)) = 0.3
        _Shading ("Intensidad del sombreado", Range(0, 1)) = 0.75
        _LineAlpha ("Opacidad de la rejilla", Range(0, 1)) = 0.6
        _CellSize ("Tamaño de la celda (m)", Float) = 0.25
        _LineWidth ("Grosor de línea (px)", Range(0.5, 4)) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "DepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex VertDepth
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct AttributesDepth
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct VaryingsDepth
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            VaryingsDepth VertDepth(AttributesDepth input)
            {
                VaryingsDepth output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 FragDepth(VaryingsDepth input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Surface"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FillAlpha;
                half _Shading;
                half _LineAlpha;
                float _CellSize;
                float _LineWidth;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            // Intensidad de línea de una rejilla 2D, con antialiasing según el tamaño del píxel.
            half GridLines(float2 coords)
            {
                float2 cell = coords / _CellSize;
                float2 distanceToLine = abs(frac(cell + 0.5) - 0.5);
                float2 pixelSize = fwidth(cell) * _LineWidth;
                float2 lines = 1.0 - smoothstep(0.0, pixelSize, distanceToLine);
                return max(lines.x, lines.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // La normal se gira hacia quien mira, por si la cara visible es la de detrás.
                float3 normal = normalize(input.normalWS);
                float3 toViewer = GetWorldSpaceNormalizeViewDir(input.positionWS);
                normal = dot(normal, toViewer) < 0.0 ? -normal : normal;

                // Luz fija desde arriba y de lado: cada orientación queda con un tono distinto.
                float3 lightDirection = normalize(float3(0.4, 1.0, 0.25));
                half light = saturate(dot(normal, lightDirection)) * 0.75 + 0.25;
                half3 fill = _Color.rgb * lerp(1.0, light, _Shading);

                float3 weights = pow(abs(normal), 4.0);
                weights /= max(weights.x + weights.y + weights.z, 1e-5);
                half lines = GridLines(input.positionWS.yz) * weights.x
                           + GridLines(input.positionWS.xz) * weights.y
                           + GridLines(input.positionWS.xy) * weights.z;
                lines = saturate(lines) * _LineAlpha;

                half3 color = lerp(fill, _Color.rgb, lines);
                half alpha = saturate(_FillAlpha + lines * (1.0 - _FillAlpha));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
