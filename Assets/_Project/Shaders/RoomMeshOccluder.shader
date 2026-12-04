// Oclusión con la malla 3D de la habitación.
// La malla escaneada se dibuja invisible (solo profundidad) ANTES que los muebles virtuales: donde un objeto real
// (una mesa, una silla, una pared) queda más cerca del usuario que el mueble, la prueba de profundidad descarta los
// píxeles del mueble y se sigue viendo el passthrough, es decir, el objeto real tapa al virtual.
// La malla se empuja unos centímetros hacia el fondo (en la dirección de la vista) para que los muebles apoyados en
// el suelo, en una mesa o en la pared no se recorten por las imprecisiones del escaneo.
Shader "RARoom/RoomMeshOccluder"
{
    Properties
    {
        _DepthOffset ("Empuje hacia el fondo (m)", Float) = 0.04
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-1" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Occluder"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DepthOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // Alejar el punto del ojo que mira (en estéreo, cada ojo usa su posición).
                float3 fromEye = positionWS - GetCameraPositionWS();
                positionWS += normalize(fromEye) * _DepthOffset;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
