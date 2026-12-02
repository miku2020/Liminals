Shader "Liminals/FlySwarm"
{
    Properties
    {
        _Color ("Color", Color) = (0.03, 0.03, 0.03, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "FlySwarmForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 4.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            struct FlyPosition
            {
                float3 Position;
                float3 Direction;
            };

            StructuredBuffer<FlyPosition> _FlyPositions;
            float4x4 _SwarmLocalToWorld;
            float4x4 _MeshLocal;
            float4x4 _MeshNormal;
            float4 _Color;

            Varyings Vertex(Attributes input, uint instanceID : SV_InstanceID)
            {
                FlyPosition fly = _FlyPositions[instanceID];
                float3 meshPosition = mul(_MeshLocal, float4(input.positionOS, 1.0)).xyz;
                float3 meshNormal = normalize(mul((float3x3)_MeshNormal, input.normalOS));

                float3 forward = normalize(fly.Direction);
                float3 reference = abs(forward.y) > 0.999 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
                float3 right = normalize(cross(reference, forward));
                float3 up = cross(forward, right);

                float3 localPosition = fly.Position +
                    right * meshPosition.x +
                    up * meshPosition.y +
                    forward * meshPosition.z;
                float3 localNormal =
                    right * meshNormal.x +
                    up * meshNormal.y +
                    forward * meshNormal.z;

                Varyings output;
                float3 worldPosition = mul(_SwarmLocalToWorld, float4(localPosition, 1.0)).xyz;
                output.positionCS = TransformWorldToHClip(worldPosition);
                output.normalWS = normalize(mul((float3x3)_SwarmLocalToWorld, localNormal));
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                Light light = GetMainLight();
                float diffuse = saturate(dot(normalize(input.normalWS), light.direction));
                float3 lighting = light.color * diffuse + float3(0.15, 0.15, 0.15);
                return half4(_Color.rgb * lighting, _Color.a);
            }
            ENDHLSL
        }
    }
}
