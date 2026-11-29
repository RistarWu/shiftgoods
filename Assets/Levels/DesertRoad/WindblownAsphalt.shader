Shader "Shiftgoods/Windblown Asphalt"
{
    Properties
    {
        _MainTex ("Asphalt albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Asphalt normal", 2D) = "bump" {}
        _AsphaltTint ("Asphalt tint", Color) = (1, 0.94, 0.84, 1)
        _SandColor ("Local sand", Color) = (0.776, 0.576, 0.394, 1)
        _DustAmount ("Windblown dust", Range(0, 1)) = 0.29
        _CenterDustScale ("Dust at road center", Range(0, 1)) = 0.74
        _NormalStrength ("Asphalt relief", Range(0, 1)) = 0.42
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        LOD 250

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BumpMap_ST;
                float4 _AsphaltTint;
                float4 _SandColor;
                float _DustAmount;
                float _CenterDustScale;
                float _NormalStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 roadUV : TEXCOORD1;
                float2 shoulder : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                float3 normalWS : TEXCOORD4;
                float4 tangentWS : TEXCOORD5;
                float4 shadowCoord : TEXCOORD6;
                float fogFactor : TEXCOORD7;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                o.positionCS = positions.positionCS;
                o.positionWS = positions.positionWS;
                o.normalWS = normals.normalWS;
                o.tangentWS = float4(normals.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                // The mesh UV runs across the road in U and follows the centerline in V.
                o.roadUV = input.uv;
                o.shoulder = input.color.rg;
                o.shadowCoord = GetShadowCoord(positions);
                o.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return o;
            }

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float bottom = lerp(hash(cell), hash(cell + float2(1, 0)), f.x);
                float top = lerp(hash(cell + float2(0, 1)), hash(cell + 1.0), f.x);
                return lerp(bottom, top, f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 road = input.roadUV;
                float drift = (noise(road * float2(2.2, 0.72) + 9.8) - 0.5) * 0.11;
                float streaks = noise(float2((road.x + drift) * 5.3, road.y * 1.05));
                float smudges = noise(road * 2.25 + 7.4);
                float grit = noise(road * 70.0);
                float windCover = _DustAmount * lerp(0.55, 1.65, smoothstep(0.22, 0.79, streaks * 0.77 + smudges * 0.23));
                float awayFromCenter = smoothstep(0.10, 0.84, abs(road.x));
                windCover *= lerp(_CenterDustScale, 1.0, awayFromCenter);
                float ripple = (streaks - 0.50) * 0.23 * (1.0 - abs(2.0 * input.shoulder.x - 1.0));
                float buried = saturate(input.shoulder.x + ripple);
                float dust = saturate(buried + windCover * (1.0 - buried));

                float3 asphalt = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rgb * _AsphaltTint.rgb;
                float3 sand = _SandColor.rgb * (1.0 + (1.0 - input.shoulder.y) * ((grit - 0.5) * 0.10 + (smudges - 0.5) * 0.05));

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = lerp(asphalt, sand, dust);
                surface.metallic = 0;
                surface.smoothness = lerp(0.18, 0.199, dust);
                surface.occlusion = 1;
                surface.alpha = 1;
                surface.normalTS = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv),
                    _NormalStrength * (1.0 - dust));

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS);
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = input.shadowCoord;
                lighting.fogCoord = input.fogFactor;
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(lighting, surface);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
