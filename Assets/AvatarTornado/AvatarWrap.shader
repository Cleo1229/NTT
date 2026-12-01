Shader "AvatarReveal/URP_Wrap"
{
 Properties
 {
  _BaseMap("Text texture",2D)="white"{}
  _BaseColor("Tint",Color)=(1,1,1,1)
  _Progress("Reveal progress",Range(-0.1,1.1))=-0.05
  _Ribbon("Ribbon mode",Float)=0
  _KeepRibbons("Keep wrapped cloth",Float)=0
  _Delay("Body delay",Float)=0.035
  _TailLift("Flying leading edge (metres)",Float)=0.16
  _Cutoff("Texture alpha cutoff",Range(0,1))=0.3
 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Cull Off ZWrite On
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST,_BaseColor;
    float _Progress,_Ribbon,_Delay,_TailLift,_Cutoff,_KeepRibbons;
   CBUFFER_END
   struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;float2 reveal:TEXCOORD1;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct Varyings {float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0;float reveal:TEXCOORD1;float3 normalWS:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
   Varyings vert(Attributes v)
   {
    Varyings o=(Varyings)0;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 n=TransformObjectToWorldNormal(v.normalOS);
    float distanceToTip=_Progress-v.reveal.x;
    float tail=saturate(1-distanceToTip/0.045)*step(0,distanceToTip)*step(_Progress,1.025);
    float3 ws=TransformObjectToWorld(v.positionOS.xyz)+n*tail*tail*_TailLift*_Ribbon;
    o.positionCS=TransformWorldToHClip(ws);o.normalWS=n;o.uv=TRANSFORM_TEX(v.uv,_BaseMap);o.reveal=v.reveal.x;
    return o;
   }
   half4 frag(Varyings i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    clip(_Progress-i.reveal-_Delay*(1-_Ribbon));
    clip(lerp(1, _KeepRibbons+i.reveal+0.18-_Progress, _Ribbon));
    half4 tex=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
    // Texture alpha is not opacity: only the reveal masks cut the surface.
    half3 color=tex.rgb*_BaseColor.rgb;
    Light light=GetMainLight();
    float shade=.40+.60*abs(dot(normalize(i.normalWS),light.direction));
    float weave=1;
    return half4(color*shade*weave,1);
   }
   ENDHLSL
  }
 }
}



