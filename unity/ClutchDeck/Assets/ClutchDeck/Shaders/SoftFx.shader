// Soft procedural effects (URP, transparent, no texture): smoke puffs and flames as camera-facing billboards,
// rings, glows and scorch marks as flat ground quads. One fixed-function blend per material, so nothing is lost to
// shader-variant stripping in the player build.
//   _Shape: 0 smoke puff, 1 flame, 2 ground ring, 3 ground glow / scorch, 4 soft glow billboard
Shader "ClutchDeck/SoftFx"
{
    Properties
    {
        _Color ("Colour", Color) = (1,1,1,1)
        _Shape ("Shape", Float) = 0
        _Billboard ("Billboard", Float) = 1
        _Seed ("Seed", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "SoftFx"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Shape; float _Billboard; float _Seed; float _SrcBlend; float _DstBlend;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; half fog : TEXCOORD2; };

            V vert (A i)
            {
                V o;
                float3 posWS;
                if (_Billboard > 0.5)
                {   // quad faces the camera, size from the object scale
                    float3 c = TransformObjectToWorld(float3(0, 0, 0));
                    float sx = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                    float sy = length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y));
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    posWS = c + right * i.positionOS.x * sx + up * i.positionOS.y * sy;
                }
                else posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }
            float fbm(float2 p) { float s = 0, a = 0.5; for (int k = 0; k < 4; k++) { s += a * noise(p); p *= 2.03; a *= 0.5; } return s; }

            half4 frag (V i) : SV_Target
            {
                float2 p = i.uv * 2 - 1; float r = length(p);
                float t = _Time.y;
                half4 c = _Color; half a = 0;
                if (_Shape < 0.5)
                {   // smoke puff: soft disc broken by slow noise, lit from above
                    float n = fbm(i.uv * 3.1 + _Seed * 7.3 + float2(t * 0.05, -t * 0.08));
                    a = saturate(1 - r * r) * saturate(n * 1.7 - 0.25);
                    a = smoothstep(0.0, 0.75, a);
                    Light l = GetMainLight();
                    half shade = lerp(0.62h, 1.08h, saturate(i.uv.y * 0.9 + n * 0.4));
                    c.rgb *= shade * lerp(half3(1, 1, 1), l.color, 0.25h) + SampleSH(half3(0, 1, 0)) * 0.12h;
                }
                else if (_Shape < 1.5)
                {   // flame tongue: narrow at the top, noise scrolling upwards, hot core
                    float2 q = float2(p.x / max(0.15, 1.05 - i.uv.y * 0.9), i.uv.y);
                    float n = fbm(float2(q.x * 2.2 + _Seed * 3.1, q.y * 2.6 - t * 3.4));
                    float body = saturate(1 - abs(q.x)) * saturate(1.15 - i.uv.y * 1.05) * saturate(i.uv.y * 6);
                    a = saturate(body * (n * 1.9 - 0.15));
                    c.rgb *= lerp(half3(1.0, 0.35, 0.08), half3(1.6, 1.2, 0.55), saturate(a * 1.6 - 0.3));
                }
                else if (_Shape < 2.5)
                {   // ring under a player
                    a = smoothstep(0.62, 0.74, r) * (1 - smoothstep(0.86, 0.98, r)) + 0.12 * saturate(1 - r);
                }
                else if (_Shape < 3.5)
                {   // scorch / glow on the ground: burnt edge, flickering embers
                    float n = fbm(i.uv * 6 + _Seed);
                    a = saturate(1 - r) * saturate(n * 1.4);
                    float ember = saturate(fbm(i.uv * 14 + float2(t * 0.6, _Seed)) * 2.2 - 1.15) * saturate(1 - r * 1.1);
                    c.rgb = lerp(c.rgb, half3(2.4, 0.9, 0.2), ember);
                    a = saturate(a + ember);
                }
                else if (_Shape < 4.5)
                {   // soft glow
                    a = pow(saturate(1 - r), 2.2);
                }
                else
                {   // beam (line renderer: u along the line, v across): bright core, fades towards the target
                    a = pow(saturate(1 - abs(i.uv.y * 2 - 1)), 1.5) * saturate(1.2 - i.uv.x);
                }
                c.a *= a;
                c.rgb = MixFog(c.rgb, i.fog);
                if (_DstBlend < 1.5) c.rgb *= c.a;   // additive: premultiply so alpha fades it out
                return c;
            }
            ENDHLSL
        }
    }
}
