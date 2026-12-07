// Stylized character shader for URP: palette texture x baked vertex-colour AO (red channel), wrapped diffuse, soft spec,
// team-coloured rim (reads at broadcast distance on dark outfits).
Shader "ClutchDeck/CharacterAO"
{
    Properties
    {
        _BaseMap ("Palette", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        _AOStrength ("Vertex AO", Range(0,1)) = 0.85
        _Smoothness ("Smoothness", Range(0,1)) = 0.3
        _Rim ("Rim", Range(0,2)) = 0.25
        _RimColor ("Rim colour (team)", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _BaseColor; half _AOStrength; half _Smoothness; half _Rim; half4 _RimColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; half4 color : COLOR; half fog : TEXCOORD3; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap); o.color = i.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half ao = lerp(1.0h, i.color.r, _AOStrength);
                float3 n = normalize(i.normalWS);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half nl = dot(n, l.direction);
                half wrap = saturate((nl + 0.35h) / 1.35h);
                half atten = l.shadowAttenuation * l.distanceAttenuation;
                half3 diffuse = l.color * wrap * atten;
                half3 ambient = SampleSH(n) * ao;
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 h = normalize(l.direction + v);
                half spec = pow(saturate(dot(n, h)), exp2(10.0h * _Smoothness + 1.0h)) * _Smoothness * saturate(nl) * atten;
                half rim = pow(1.0h - saturate(dot(n, v)), 3.0h) * _Rim;
                half3 c = albedo * (diffuse * lerp(0.75h, 1.0h, ao) + ambient) + spec * l.color + rim * _RimColor.rgb;
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Universal Render Pipeline/Lit"
}
