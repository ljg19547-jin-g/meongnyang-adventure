// 흐르는 물: 물결(절차적 노이즈 법선)이 물길 방향으로 흘러가고, 가장자리는 얕고 맑게, 가운데는 깊게.
// 하늘 반사(프레넬), 햇빛 반짝임, 물가·물살 거품. 시냇물은 uv.x=가로(0~1), uv.y=물길 방향.
// _EdgeMode 0: 시냇물(uv.x 기준 가장자리), 1: 연못(uv 중심에서 거리 기준).
Shader "FourSeasons/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.32, 0.52, 0.48, 1)
        _DeepColor ("Deep", Color) = (0.04, 0.17, 0.22, 1)
        _FoamColor ("Foam", Color) = (0.92, 0.95, 0.96, 1)
        _UVScale ("UV to meters", Vector) = (4.4, 6, 0, 0)
        _FlowSpeed ("Flow speed (m/s)", Float) = 0.8
        _Bump ("Ripple strength", Float) = 0.6
        _Foam ("Foam amount", Float) = 1
        _EdgeMode ("Edge mode", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float4 _UVScale;
                float _FlowSpeed;
                float _Bump;
                float _Foam;
                float _EdgeMode;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            float2 Hash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453) * 2.0 - 1.0;
            }
            // 그라디언트 노이즈 (-1~1)
            float GNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = dot(Hash22(i), f), b = dot(Hash22(i + float2(1, 0)), f - float2(1, 0));
                float c = dot(Hash22(i + float2(0, 1)), f - float2(0, 1)), d = dot(Hash22(i + float2(1, 1)), f - float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }
            float Waves(float2 p, float t)
            {
                float2 flow = float2(0, t * _FlowSpeed);
                return GNoise(p * 1.1 - flow) * 0.55
                     + GNoise(p * 2.3 - flow * 1.35 + 3.7) * 0.3
                     + GNoise(p * float2(5.0, 3.0) - flow * 1.8 + 9.1) * 0.15;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 p = i.uv * _UVScale.xy;
                // 물결 높이의 기울기로 법선을 만든다
                float e = 0.05;
                float h0 = Waves(p, t);
                float hx = Waves(p + float2(e, 0), t), hz = Waves(p + float2(0, e), t);
                float3 n = normalize(float3(-(hx - h0) / e * _Bump * 0.25, 1.0, -(hz - h0) / e * _Bump * 0.25));

                // 가장자리(0=가운데, 1=물가)
                float edge = _EdgeMode < 0.5 ? abs(i.uv.x - 0.5) * 2.0 : saturate(length(i.uv - 0.5) * 2.4);
                float depth = 1.0 - edge * edge;
                half3 water = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);

                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light L = GetMainLight(sc);
                half shadow = lerp(0.55, 1.0, L.shadowAttenuation);
                half ndl = saturate(dot(n, L.direction)) * 0.5 + 0.5;
                half3 col = water * (L.color * ndl * shadow * 0.6 + SampleSH(n) * 0.7);

                // 하늘 반사
                half fres = 0.04 + 0.96 * pow(1.0 - saturate(dot(n, V)), 5.0);
                half3 refl = GlossyEnvironmentReflection(reflect(-V, n), 0.06h, 1.0h);
                col = lerp(col, refl, saturate(fres * 0.9 + 0.08));

                // 햇빛 반짝임
                float3 H = normalize(L.direction + V);
                col += L.color * shadow * (pow(saturate(dot(n, H)), 280.0) * 6.0 + pow(saturate(dot(n, H)), 40.0) * 0.12);

                // 거품: 물가와, 물살을 따라 길게 늘어진 줄
                float streak = GNoise(p * float2(2.2, 0.35) - float2(0, t * _FlowSpeed * 1.2)) * 0.5 + 0.5;
                float foam = smoothstep(0.78, 0.97, edge + (h0 * 0.18)) + smoothstep(0.72, 0.9, streak) * 0.35 * (1.0 - depth * 0.6);
                foam = saturate(foam * _Foam);
                col = lerp(col, _FoamColor.rgb * (L.color * shadow * 0.7 + SampleSH(float3(0, 1, 0)) * 0.6), foam * 0.75);

                // 가장자리는 얕아서 맑게 비치고, 끝은 부드럽게 사라진다
                half alpha = lerp(0.5, 0.9, depth) + fres * 0.2 + foam * 0.3;
                alpha *= 1.0 - smoothstep(0.93, 1.0, edge);
                col = MixFog(col, i.fog);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
