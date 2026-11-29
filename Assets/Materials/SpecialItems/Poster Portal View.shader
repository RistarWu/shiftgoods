Shader "ShiftGoods/Poster Portal View"
{
    Properties
    {
        _BaseColor ("Portal Color", Color) = (0.06, 0.88, 0.73, 1)
        [HideInInspector] _PortalView ("Exit Camera", 2D) = "black" {}
        [HideInInspector] _HasPortalView ("Link Active", Float) = 0
        [HideInInspector] _PortalFlash ("Transfer Flash", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+10" }
        Cull Back
        ZWrite On

        Pass
        {
            Name "Portal View"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _HasPortalView;
                half _PortalFlash;
            CBUFFER_END

            TEXTURE2D(_PortalView);
            SAMPLER(sampler_PortalView);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 centered = input.uv * 2.0 - 1.0;
                float edge = max(abs(centered.x), abs(centered.y));
                half3 view = SAMPLE_TEXTURE2D(_PortalView, sampler_PortalView, input.uv).rgb;
                half3 image = lerp(_BaseColor.rgb * 0.22h, view, _HasPortalView);
                half rim = smoothstep(0.83, 0.985, edge);
                image = lerp(image, _BaseColor.rgb, rim);

                // A bright ring expands toward the frame every time a product passes.
                float radius = length(centered);
                float ring = 1.0 - smoothstep(0.025, 0.12, abs(radius - (1.0 - _PortalFlash) * 1.45));
                half flash = saturate(_PortalFlash * (0.20h + ring * 1.4h + rim * 0.45h));
                return half4(lerp(image, lerp(_BaseColor.rgb, 1.0h, 0.8h), flash), 1.0h);
            }
            ENDHLSL
        }
    }
}
