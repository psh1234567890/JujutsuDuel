Shader "JujutsuDuel/Remote Purple Burst"
{
    Properties
    {
        _Tint ("Tint", Color) = (1,1,1,1)
        _Age ("Age", Float) = 0
        _Seed ("Seed", Float) = 0
        _Shape ("Shape", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Age, _Seed, _Shape;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2 - 1;
                return output;
            }

            float Hash(float2 coordinates)
            {
                return frac(sin(dot(coordinates, float2(143.13, 269.57))) * 43758.54);
            }

            float Noise(float2 coordinates)
            {
                float2 cell = floor(coordinates);
                float2 weight = frac(coordinates);
                weight = weight * weight * (3 - 2 * weight);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), weight.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), weight.x), weight.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float radius = length(input.uv);
                float2 coordinates = input.uv * 3 + float2(_Seed, _Seed * 0.41 - _Age * 0.7);
                float turbulence = (Noise(coordinates) + 0.5 * Noise(coordinates * 2.07)
                    + 0.25 * Noise(coordinates * 4.15)) / 1.75;
                if (_Shape > 1.5)
                {
                    float glow = saturate(1 - radius);
                    float flame = smoothstep(0.34, 0.69, glow + turbulence * 0.42);
                    half3 light = lerp(_Tint.rgb, half3(2.8, 2.1, 3.6), flame);
                    return half4(light, (glow * glow + flame * 0.46) * _Tint.a);
                }
                if (_Shape > 0.5)
                {
                    float band = 1 - smoothstep(0.008, 0.062, abs(radius - 0.91 + 0.02 * turbulence));
                    float wake = smoothstep(0.62, 0.9, radius) * (1 - smoothstep(0.9, 1, radius));
                    return half4(lerp(_Tint.rgb, half3(1.7, 1.15, 2.7), band),
                        (band * 0.7 + wake * turbulence * 0.38) * _Tint.a);
                }
                float edge = 1 - smoothstep(0.30, 0.98, radius + (turbulence - 0.5) * 0.58);
                float rim = smoothstep(0.2, 0.55, turbulence) * smoothstep(0.3, 0.9, radius);
                half3 color = lerp(_Tint.rgb * 0.16, _Tint.rgb * 1.45, rim);
                return half4(color, edge * (0.48 + turbulence * 0.52) * _Tint.a);
            }
            ENDHLSL
        }
    }
}
