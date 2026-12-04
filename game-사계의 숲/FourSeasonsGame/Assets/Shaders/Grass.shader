// 실사풍 잔디 풀잎: GPU 인스턴싱으로 카메라 주변에만 그린다(GrassField).
// 메시 uv.x = 풀잎마다 다른 난수, uv.y = 뿌리(0)~끝(1) 높이.
Shader "FourSeasons/Grass"
{
    Properties
    {
        _BaseColor ("Root", Color) = (0.1, 0.18, 0.05, 1)
        _TipColor ("Tip", Color) = (0.45, 0.64, 0.22, 1)
        _DryColor ("Dry", Color) = (0.68, 0.64, 0.34, 1)
        _DryAmount ("Dry amount", Range(0, 1)) = 0.2
        _Wind ("Wind strength", Float) = 0.1
        _FadeStart ("Fade start", Float) = 30
        _FadeEnd ("Fade end", Float) = 40
        _Translucency ("Translucency", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _TipColor;
            half4 _DryColor;
            half _DryAmount;
            half _Wind;
            half _FadeStart;
            half _FadeEnd;
            half _Translucency;
        CBUFFER_END

        float4 _GrassPusher;   // xyz: 밟는 캐릭터 위치, w: 반경 (전역)

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float GrassHash(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float3 GrassWorldPos(Attributes v, out float h, out float rnd, out float3 rootWS)
        {
            rootWS = TransformObjectToWorld(float3(0, 0, 0));
            float3 ws = TransformObjectToWorld(v.positionOS.xyz);
            h = v.uv.y;
            rnd = GrassHash(rootWS.xz + v.uv.x * 7.13);

            // 멀어질수록 키를 낮춰 바닥 속으로 자연스럽게 사라진다
            float dist = distance(rootWS, _WorldSpaceCameraPos.xyz);
            float fade = 1.0 - smoothstep(_FadeStart, _FadeEnd, dist);
            ws.y = rootWS.y + (ws.y - rootWS.y) * fade;

            // 바람: 큰 돌풍 물결 + 풀잎마다 잔떨림
            float t = _Time.y;
            float2 dir = float2(0.86, 0.5);
            float gust = sin(t * 0.8 + dot(rootWS.xz, float2(0.06, 0.035))) * 0.5 + 0.5;
            float sway = sin(t * 1.9 + dot(rootWS.xz, float2(0.42, 0.27)) + rnd * 6.28) * 0.6 + sin(t * 3.7 + rnd * 12.0) * 0.25;
            float bend = h * h;
            ws.xz += dir * (sway + gust * 1.3) * _Wind * bend;

            // 캐릭터가 지나가면 풀이 옆으로 눕는다
            float2 d = ws.xz - _GrassPusher.xz;
            float pd = length(d);
            float push = saturate(1.0 - pd / max(_GrassPusher.w, 0.001)) * step(abs(rootWS.y - _GrassPusher.y), 1.5);
            ws.xz += (d / max(pd, 0.001)) * push * 0.3 * h;
            ws.y -= push * (ws.y - rootWS.y) * 0.55;
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 data : TEXCOORD2;
                float fog : TEXCOORD3;
                float3 rootWS : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float h, rnd; float3 root;
                float3 ws = GrassWorldPos(v, h, rnd, root);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.data = float2(h, rnd);
                o.rootWS = root;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float h = i.data.x, rnd = i.data.y;
                // 넓은 얼룩: 군데군데 마른 풀·짙은 풀
                float pn = sin(i.rootWS.x * 0.11 + sin(i.rootWS.z * 0.07) * 2.0) * sin(i.rootWS.z * 0.09 + i.rootWS.x * 0.03) * 0.5 + 0.5;
                float pn2 = sin(i.rootWS.x * 0.37 + i.rootWS.z * 0.29) * 0.5 + 0.5;
                half3 tip = lerp(_TipColor.rgb, _DryColor.rgb, saturate(_DryAmount * (0.3 + pn * 1.4) + (rnd - 0.5) * 0.35));
                half3 col = lerp(_BaseColor.rgb, tip, smoothstep(0.0, 0.9, h));
                col *= 0.8 + rnd * 0.3 + (pn2 - 0.5) * 0.12;

                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                n = normalize(lerp(n, float3(0, 1, 0), 0.5));

            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 sc = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
            #else
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
            #endif
                Light L = GetMainLight(sc);
                half shadow = L.shadowAttenuation;
                half ao = lerp(0.3, 1.0, h);
                half ndl = saturate(dot(n, L.direction) * 0.6 + 0.4);
                half3 V = GetWorldSpaceNormalizeViewDir(i.positionWS);
                // 역광에서 풀잎 끝이 빛을 머금는다
                half trans = pow(saturate(dot(V, -L.direction)), 3.0) * _Translucency * h;
                half3 amb = SampleSH(half3(0, 1, 0)) * ao;
            #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor aof = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                amb *= aof.indirectAmbientOcclusion;
                shadow *= aof.directAmbientOcclusion;
            #endif
                half3 Hh = normalize(L.direction + V);
                half spec = pow(saturate(dot(n, Hh)), 24.0) * 0.06 * h;
                half3 c = col * (L.color * shadow * (ndl * ao + trans) + amb) + L.color * shadow * spec;
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vertD
            #pragma fragment fragD
            #pragma multi_compile_instancing

            struct VaryingsD { float4 positionCS : SV_POSITION; };

            VaryingsD vertD(Attributes v)
            {
                VaryingsD o;
                UNITY_SETUP_INSTANCE_ID(v);
                float h, rnd; float3 root;
                o.positionCS = TransformWorldToHClip(GrassWorldPos(v, h, rnd, root));
                return o;
            }

            half fragD(VaryingsD i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vertN
            #pragma fragment fragN
            #pragma multi_compile_instancing

            struct VaryingsN { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            VaryingsN vertN(Attributes v)
            {
                VaryingsN o;
                UNITY_SETUP_INSTANCE_ID(v);
                float h, rnd; float3 root;
                o.positionCS = TransformWorldToHClip(GrassWorldPos(v, h, rnd, root));
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 fragN(VaryingsN i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                n = normalize(lerp(n, float3(0, 1, 0), 0.8));
                return half4(n, 0);
            }
            ENDHLSL
        }
    }
}
