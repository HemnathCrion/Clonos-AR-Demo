// X-Ray and Blueprint share this: rim-weighted transparency, or an opaque fill with bright silhouettes.
Shader "Clonos/Ghost"
{
    Properties
    {
        _Fill ("Fill", Color) = (0.1,0.5,0.9,0.06)
        _Rim ("Rim", Color) = (0.3,0.85,1,0.45)
        _Power ("Rim power", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 1
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Fill; half4 _Rim; half _Power;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half rim : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(world);
                half3 n = TransformObjectToWorldNormal(i.n);
                half3 v = normalize(GetWorldSpaceViewDir(world));
                o.rim = pow(1.0h - saturate(abs(dot(n, v))), _Power);
                return o;
            }

            half4 frag(V i) : SV_Target { return lerp(_Fill, _Rim, i.rim); }
            ENDHLSL
        }
    }
}
