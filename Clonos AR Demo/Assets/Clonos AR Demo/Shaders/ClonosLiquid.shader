// Liquid in a tank: a unit cylinder (radius 1, height 1) whose top follows _FillAmount with a small wave.
// Everything is computed in the tank's own space, so rotating or zooming the plant cannot misalign it.
Shader "Clonos/Liquid"
{
    Properties
    {
        _FillAmount ("Fill", Range(0,1)) = 0.5
        _LiquidColor ("Liquid", Color) = (0.93,0.57,0.06,1)
        _SurfaceColor ("Surface", Color) = (1,0.78,0.22,1)
        _WaveAmplitude ("Wave amplitude (fraction of height)", Float) = 0.012
        _WaveSpeed ("Wave speed", Float) = 2
        _WaveFrequency ("Wave frequency", Float) = 7
        _Opacity ("Opacity", Range(0,1)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half _WaveAmplitude; half _WaveSpeed; half _WaveFrequency; half _Opacity;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Tank)
                UNITY_DEFINE_INSTANCED_PROP(float, _FillAmount)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LiquidColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _SurfaceColor)
            UNITY_INSTANCING_BUFFER_END(Tank)

            // uv.x = 1: vertex rides the liquid surface; uv.y = 1: vertex belongs to the top cap.
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half4 color : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float fill = saturate(UNITY_ACCESS_INSTANCED_PROP(Tank, _FillAmount));
                float t = _Time.y * _WaveSpeed;
                float wave = sin(i.pos.x * _WaveFrequency + t) * cos(i.pos.z * _WaveFrequency * 0.8 + t * 1.3);
                float3 p = i.pos.xyz;
                p.y = i.uv.x * saturate(fill + wave * _WaveAmplitude * saturate(fill * 20.0));
                o.pos = TransformObjectToHClip(p);

                half3 n = TransformObjectToWorldNormal(i.n);
                half light = 0.55h + 0.45h * saturate(dot(n, half3(0.41h, 0.82h, -0.40h)));
                half3 side = UNITY_ACCESS_INSTANCED_PROP(Tank, _LiquidColor).rgb * light;
                half3 top = UNITY_ACCESS_INSTANCED_PROP(Tank, _SurfaceColor).rgb * (0.9h + 0.2h * wave);
                o.color = half4(lerp(side, top, i.uv.y), _Opacity * step(0.001, fill));
                return o;
            }

            half4 frag(V i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
