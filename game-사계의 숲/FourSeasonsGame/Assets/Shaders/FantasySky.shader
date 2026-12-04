// 동화 속 하늘: 노을빛 지평선 → 깊은 보랏빛 하늘, 흩날리는 별, 큰 달과 고리 행성, 오로라 띠,
// 두 겹으로 흘러가는 구름(아래쪽은 따뜻하게 빛남). 계절마다 SeasonManager가 _SkyTint와 안개색을 바꾼다.
Shader "FourSeasons/FantasySky"
{
    Properties
    {
        _SkyTint ("Sky tint", Color) = (0.5, 0.68, 1, 1)
        _StarAmount ("Stars", Range(0, 1)) = 0.55
        _CloudAmount ("Clouds", Range(0, 1)) = 0.6
        _AuroraAmount ("Aurora", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _SkyTint;
                half _StarAmount;
                half _CloudAmount;
                half _AuroraAmount;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), u.x), u.y);
            }
            float Fbm(float2 p)
            {
                float a = 0.5, s = 0.0;
                for (int k = 0; k < 5; k++) { s += a * VNoise(p); p = p * 2.03 + float2(17.1, 9.2); a *= 0.5; }
                return s;
            }

            half3 Cloud(float3 d, float h, float scale, float speed, float cover, float2 off, half3 lit, half3 shade, half3 sunDir)
            {
                return 0;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float t = _Time.y;
                float up = d.y;
                half3 horizon = unity_FogColor.rgb;
                half3 tint = _SkyTint.rgb;

                // 하늘 바탕: 지평선(안개색) → 중간(계절색) → 꼭대기(짙은 보라 남색)
                half3 zenith = lerp(tint * 0.30, half3(0.06, 0.05, 0.26), 0.6);
                half3 mid = lerp(tint, horizon, 0.2) * 0.85;
                half3 col = lerp(horizon, mid, smoothstep(0.0, 0.16, up));
                col = lerp(col, zenith, smoothstep(0.12, 0.75, up));
                // 노을빛 띠: 지평선 위에 따뜻한 분홍·금빛이 번진다
                half3 glow = half3(1.0, 0.62, 0.55);
                col += glow * exp(-abs(up - 0.02) * 16.0) * 0.30;
                col += half3(1.0, 0.82, 0.5) * exp(-abs(up) * 38.0) * 0.18;

                // 몽환: 중간 하늘에 보라·분홍, 지평선 쪽에 주황빛을 살짝 섞는다
                col = lerp(col, col * half3(1.12, 0.86, 1.18) + half3(0.05, 0.0, 0.07), smoothstep(0.05, 0.3, up) * 0.55);
                col += half3(1.0, 0.55, 0.28) * exp(-abs(up - 0.05) * 9.0) * 0.16;
                col += half3(0.75, 0.4, 0.95) * exp(-abs(up - 0.32) * 5.0) * 0.07;

                // 은은한 반짝임: 하늘 전체에 크고 부드러운 빛 알갱이가 천천히 깜빡인다
                {
                    float2 gu = float2(atan2(d.z, d.x) * 26.0, d.y * 60.0 / max(0.2, 1.0 - d.y * 0.15));
                    float2 gc = floor(gu), gf = frac(gu) - 0.5 + (float2(Hash21(gc + 3.1), Hash21(gc + 8.7)) - 0.5) * 0.5;
                    float gr = Hash21(gc + 1.7);
                    float gm = step(0.80, gr) * smoothstep(0.02, 0.14, up);
                    float gt = pow(0.5 + 0.5 * sin(t * (0.6 + gr * 1.6) + gr * 60.0), 3.0);
                    float gs = smoothstep(0.34, 0.0, length(gf)) * gt * gm;
                    half3 gcol = lerp(half3(1.0, 0.85, 0.95), half3(0.8, 0.9, 1.0), frac(gr * 7.0));
                    col += gcol * gs * 0.55;
                }

                // 별 (위쪽에서 반짝)
                float2 su = float2(atan2(d.z, d.x) * 62.0, d.y * 140.0 / max(0.15, 1.0 - d.y * 0.2));
                float2 sc = floor(su), sf = frac(su) - 0.5;
                float sr = Hash21(sc);
                float starMask = step(0.965, sr) * smoothstep(0.08, 0.35, up);
                float tw = 0.55 + 0.45 * sin(t * (1.0 + sr * 3.0) + sr * 40.0);
                float star = starMask * smoothstep(0.30, 0.0, length(sf)) * tw;
                col += half3(1.0, 0.96, 0.85) * star * _StarAmount * 1.6;

                // 큰 달 + 고리 행성 (고정 방향)
                float3 moonDir = normalize(float3(-0.55, 0.34, 0.77));
                float md = dot(d, moonDir);
                float disk = smoothstep(0.9955, 0.9962, md);
                float3 mp = d - moonDir * md;
                float crater = VNoise(mp * 55.0 + 3.0) * 0.5 + VNoise(mp * 130.0) * 0.5;
                col = lerp(col, half3(1.0, 0.93, 0.78) * (0.62 + crater * 0.34), disk);
                col += half3(1.0, 0.9, 0.7) * (pow(saturate(md), 90.0) * 0.35 + pow(saturate(md), 12.0) * 0.05);

                float3 plDir = normalize(float3(0.72, 0.5, 0.48));
                float pd = dot(d, plDir);
                float pdisk = smoothstep(0.9975, 0.9979, pd);
                float3 pp = d - plDir * pd;
                half3 plCol = lerp(half3(0.55, 0.45, 0.85), half3(0.95, 0.6, 0.75), saturate(pp.y * 40.0 + 0.5));
                col = lerp(col, plCol, pdisk);
                // 행성 고리
                float3 ringN = normalize(float3(0.25, 0.9, -0.2));
                float3 rp = d * (dot(plDir, ringN) / max(0.0001, dot(d, ringN)));
                float rr = length(rp - plDir);
                float ring = smoothstep(0.075, 0.07, abs(rr - 0.1)) * smoothstep(0.985, 0.992, dot(d, plDir));
                col = lerp(col, half3(1.0, 0.85, 0.95), saturate(ring) * 0.7 * smoothstep(0.0, 0.2, up));

                // 오로라: 하늘 가운데쯤을 가로지르는 일렁이는 초록·보라 띠
                float az = atan2(d.z, d.x);
                float band = smoothstep(0.08, 0.0, abs(up - (0.36 + 0.07 * sin(az * 3.0 + t * 0.15) + 0.03 * sin(az * 7.0 - t * 0.3)))) ;
                float curtain = 0.5 + 0.5 * sin(az * 21.0 + t * 0.5 + VNoise(float2(az * 4.0, t * 0.1)) * 6.0);
                half3 aur = lerp(half3(0.3, 1.0, 0.7), half3(0.8, 0.45, 1.0), saturate(up * 2.2 - 0.4));
                col += aur * band * (0.35 + 0.65 * curtain) * 0.22 * _AuroraAmount;

                // 구름 두 겹: 하늘 평면에 투영해 천천히 흘려보낸다. 위쪽은 밝게, 아래쪽은 노을빛으로 물든다.
                if (up > -0.02)
                {
                    float3 sunD = normalize(float3(-0.5, 0.45, 0.6));
                    for (int L = 0; L < 2; L++)
                    {
                        float h = L == 0 ? 0.28 : 0.55;
                        float2 uv = d.xz / (max(up, 0.0) + h) * (L == 0 ? 1.6 : 2.6) + float2(t * (L == 0 ? 0.004 : 0.009), t * 0.002) + (L == 0 ? 0.0 : 31.7);
                        float n = Fbm(uv);
                        float n2 = Fbm(uv * 1.9 + 7.3);
                        float cov = smoothstep(0.58 - 0.1 * _CloudAmount, 0.86, n * 0.8 + n2 * 0.35);
                        // 지평선 가까이에서는 얇아지고, 꼭대기에서도 옅다
                        cov *= smoothstep(-0.02, 0.10, up) * (1.0 - smoothstep(0.6, 0.95, up) * 0.7);
                        float lit = saturate(Fbm(uv + sunD.xz * 0.12) - n + 0.5);
                        half3 top = lerp(half3(1.0, 0.86, 0.86), half3(1.0, 0.97, 0.92), lit);
                        half3 bot = lerp(half3(0.80, 0.66, 0.86), half3(0.99, 0.72, 0.66), exp(-up * 6.0));
                        half3 cc = lerp(bot, top, saturate(lit * 1.3 + 0.1));
                        col = lerp(col, cc, saturate(cov * (L == 0 ? 0.8 : 0.45)) * _CloudAmount * 1.3);
                    }
                }

                // 지평선 아래: 안개색으로 부드럽게 이어 붙임
                col = lerp(col, horizon, smoothstep(0.0, -0.18, up));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
