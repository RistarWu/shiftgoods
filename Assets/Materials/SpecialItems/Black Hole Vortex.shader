Shader "ShiftGoods/Black Hole Vortex"
{
    Properties
    {
        _CoreColor ("黑洞核心", Color) = (0.025, 0.010, 0.07, 1)
        _RibbonColor ("旋涡色", Color) = (0.58, 0.15, 0.91, 1)
        _RimColor ("边缘高光", Color) = (0.85, 0.49, 1, 1)
        _SparkColor ("吸入光点", Color) = (0.37, 1, 0.94, 1)
        _CoreRadius ("核心半径", Range(0.2, 0.6)) = 0.33
        _Detail ("旋涡细节", Range(0, 1)) = 1
        _SpinSpeed ("旋转速度", Range(0.2, 3)) = 1
        [HideInInspector] _EffectAge ("消散进度", Float) = -1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+5" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Black Hole"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _RibbonColor;
                half4 _RimColor;
                half4 _SparkColor;
                float _CoreRadius;
                float _Detail;
                float _SpinSpeed;
                float _EffectAge;
            CBUFFER_END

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
                float3 center = TransformWorldToView(TransformObjectToWorld(float3(0, 0, 0)));
                float2 size = float2(length(TransformObjectToWorldDir(float3(1, 0, 0), false)),
                    length(TransformObjectToWorldDir(float3(0, 1, 0), false)));

                // Each camera sees the effect facing it, including the portal capture cameras.
                center.xy += input.positionOS.xy * size;
                output.positionCS = mul(GetViewToHClipMatrix(), float4(center, 1));
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            float Line(float value, float center, float width, float feather)
            {
                return 1.0 - smoothstep(width, width + feather, abs(value - center));
            }

            void Paint(inout float4 pixel, float3 color, float opacity)
            {
                opacity = saturate(opacity);
                pixel.rgb = lerp(pixel.rgb, color, opacity);
                pixel.a = opacity + pixel.a * (1.0 - opacity);
            }

            float InfallingSparks(float2 p, float time)
            {
                float glow = 0.0;
                [unroll] for (int index = 0; index < 7; index++)
                {
                    float trip = frac(time * 0.36 + index * 0.173);
                    float angle = index * 2.39996 + time * 0.7 + trip * 2.5;
                    float sine;
                    float cosine;
                    sincos(angle, sine, cosine);
                    float radius = lerp(0.96, _CoreRadius + 0.025, trip);
                    float2 outward = float2(cosine, sine);
                    float2 delta = p - outward * radius;
                    float2 axes = float2(dot(delta, outward), dot(delta, float2(-sine, cosine)));
                    float diamond = abs(axes.x) * 1.5 + abs(axes.y) * 0.78;
                    float spark = 1.0 - smoothstep(0.012, 0.030, diamond);
                    glow += spark * smoothstep(0.02, 0.16, trip) * (1.0 - smoothstep(0.63, 1.0, trip));
                }
                return glow;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float time = _Time.y * _SpinSpeed;
                float age = _EffectAge;
                float fade = 1.0;
                float size = 1.0;
                if (age >= 0.0)
                {
                    fade = smoothstep(0.0, 0.045, age) * (1.0 - smoothstep(0.86, 1.0, age));
                    size = lerp(0.55, 1.0, smoothstep(0.0, 0.065, age)) *
                        lerp(1.0, 0.64, smoothstep(0.86, 1.0, age));
                }

                float2 p = input.uv / size;
                float radius = length(p);
                float angle = atan2(p.y, p.x);
                float feather = max(fwidth(radius) * 0.75, 0.007);
                float4 pixel = 0.0;

                // Keep the silhouette graphic, with a soft accent outside the sharp orbit lines.
                float halo = Line(radius, _CoreRadius + 0.13, 0.08, 0.34);
                Paint(pixel, _RibbonColor.rgb, halo * 0.3);
                float ripple = Line(length(input.uv), lerp(0.28, 1.0, saturate(age * 6.0)), 0.012, 0.035);
                if (age >= 0.0)
                    Paint(pixel, _RimColor.rgb, ripple * (1.0 - smoothstep(0.04, 0.18, age)) * _Detail);

                float phase = angle * 3.0 + radius * 20.0 + time * 4.8;
                float spiral = smoothstep(0.25, 0.64, sin(phase));
                float inward = smoothstep(_CoreRadius - 0.02, _CoreRadius + 0.08, radius);
                float taper = inward * (1.0 - smoothstep(0.69, 0.99, radius));
                float sweep = smoothstep(0.08, 0.90, sin(angle * 2.0 - time * 1.2));
                float3 streamColor = lerp(_RibbonColor.rgb, _RimColor.rgb, sweep);
                Paint(pixel, streamColor, spiral * taper * _Detail * 0.82);
                float thread = smoothstep(0.88, 0.98, sin(phase - 0.3));
                Paint(pixel, lerp(_RimColor.rgb, _SparkColor.rgb, sweep), thread * taper * _Detail * 0.76);

                float wobble = radius + sin(angle * 3.0 - time * 2.2) * 0.015;
                float rim = Line(wobble, _CoreRadius + 0.035, 0.025, feather);
                Paint(pixel, lerp(_RibbonColor.rgb, _RimColor.rgb, 0.38 + 0.5 * sweep), rim);
                Paint(pixel, _SparkColor.rgb, rim * smoothstep(0.70, 0.98, sin(angle * 2.0 + time * 3.0)) * 0.9);
                Paint(pixel, _CoreColor.rgb + _RibbonColor.rgb * (0.085 * sweep * saturate(radius / _CoreRadius)),
                    1.0 - smoothstep(_CoreRadius - feather, _CoreRadius + feather, radius));

                // The tilted accretion ring has a far edge behind the core and a bright near edge.
                float2 orbit = float2(0.91 * p.x - 0.415 * p.y, 0.415 * p.x + 0.91 * p.y);
                float ellipse = length(orbit / float2(_CoreRadius + 0.42, _CoreRadius * 0.8));
                float foreground = max(1.0 - smoothstep(-0.03, 0.03, orbit.y), smoothstep(_CoreRadius, _CoreRadius + 0.08, radius));
                float orbitSweep = smoothstep(-0.65, 0.75, sin(atan2(orbit.y, orbit.x) * 3.0 + time * 3.8));
                Paint(pixel, _RibbonColor.rgb, Line(ellipse, 1.0, 0.039, 0.045) * foreground * _Detail * 0.9);
                Paint(pixel, lerp(_RimColor.rgb, _SparkColor.rgb, orbitSweep),
                    Line(ellipse, 1.0, 0.016, 0.028) * foreground * (0.30 + 0.65 * orbitSweep) * _Detail);

                if (_Detail > 0.15)
                    Paint(pixel, lerp(_SparkColor.rgb, 1.0, 0.55), InfallingSparks(p, time) * _Detail);
                return pixel * fade;
            }
            ENDHLSL
        }
    }
}
