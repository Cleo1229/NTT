Shader "AvatarReveal/WordParticles" {
 Properties {_BaseMap("Words",2D)="white"{} }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
 Pass {
 Blend SrcAlpha OneMinusSrcAlpha
 ZWrite Off Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
 struct A {float4 vertex:POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;};
 struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half4 color:COLOR;};
 V vert(A v){V o;o.pos=TransformObjectToHClip(v.vertex.xyz);o.uv=v.uv;o.color=v.color;return o;}
 half4 frag(V i):SV_Target {half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv)*i.color;clip(c.a-.01);c.rgb*=2.2;return c;}
 ENDHLSL
 }
 }
}

