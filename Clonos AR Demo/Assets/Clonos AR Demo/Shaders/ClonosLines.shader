// Feature edges baked into line meshes: structural outlines without wireframe clutter or geometry shaders.
Shader "Clonos/Lines"
{
    Properties
    {
        _Color ("Colour", Color) = (0.2,0.85,1,0.7)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest [_ZTest]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            CBUFFER_END

            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // Pull the line slightly towards the camera so it is not lost inside its own surface.
                float3 world = TransformObjectToWorld(i.pos.xyz);
                world = lerp(world, _WorldSpaceCameraPos, 0.002);
                o.pos = TransformWorldToHClip(world);
                return o;
            }

            half4 frag(V i) : SV_Target { return _Color; }
            ENDHLSL
        }
    }
}
