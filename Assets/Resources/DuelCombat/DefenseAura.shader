Shader "JujutsuDuel/Defense Aura"
{
    Properties
    {
        [HideInInspector] _HandAura ("Hand Aura", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HandAura;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 surface : TEXCOORD2;
            };

            float Flow(float3 surface, float time)
            {
                return sin(dot(surface, float3(16, 13, -11)) + time)
                    * sin(dot(surface, float3(-17, 9, 24)) - time * 1.37);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.surface = input.normalOS;
                float turbulence = Flow(input.normalOS * .57, _Time.y * 8);
                float3 positionOS = input.positionOS.xyz + input.normalOS * _HandAura * turbulence * .12;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewer = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float rim = 1 - saturate(dot(normalize(input.normalWS), viewer));
                if (_HandAura > .5)
                {
                    float pulse = Flow(input.surface, _Time.y * 10);
                    float streak = sin(input.surface.x * 23 + input.surface.z * 13
                        + input.surface.y * 8 - _Time.y * 12 + pulse * 2);
                    float flare = smoothstep(.35, .92, streak * .7 + pulse * .3);
                    float flame = smoothstep(-.7, .5, pulse + rim * .35);
                    half3 red = lerp(half3(.37, .005, .012), half3(1.65, .035, .07), flare + (1 - flare) * rim);
                    return half4(red, saturate(.045 + flame * .23 + flare * .6 + rim * .21));
                }

                float ripple = sin(input.surface.y * 26 + Flow(input.surface * .6, _Time.y * 1.2) * 1.25 - _Time.y * 3);
                float glint = smoothstep(.91, 1, ripple) * pow(rim, 1.7);
                float edge = pow(rim, 3.6);
                half3 membrane = lerp(half3(.32, .69, .80), half3(.72, .94, 1), saturate(edge + glint));
                return half4(membrane, .018 + edge * .43 + glint * .23);
            }
            ENDHLSL
        }
    }
}
