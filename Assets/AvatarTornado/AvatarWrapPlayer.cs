using UnityEngine;
namespace AvatarReveal {
[DisallowMultipleComponent]
public sealed class AvatarWrapPlayer : MonoBehaviour {
 [Min(.1f)] public float duration = 6;
 [Range(0,1)] public float progress;
 public bool playOnEnable = true;
 public bool keepRibbons = false;
 public Renderer[] targets;
 MaterialPropertyBlock block;
 bool playing; float elapsed;
 static readonly int ProgressId=Shader.PropertyToID("_Progress");
 void OnEnable(){if(playOnEnable) Replay();else Apply();}
 public void Replay(){elapsed=0;progress=0;playing=true;Apply();}
 public void SetProgress(float value){playing=false;progress=Mathf.Clamp01(value);Apply();}
 void Update(){if(!playing)return;elapsed+=Time.deltaTime;progress=Mathf.Clamp01(elapsed/Mathf.Max(.1f,duration));Apply();if(progress>=1)playing=false;}
 void OnValidate(){if(Application.isPlaying)Apply();}
 void Apply(){
  if(targets==null||targets.Length==0)targets=GetComponentsInChildren<Renderer>(true);
  if(block==null)block=new MaterialPropertyBlock();
  foreach(var r in targets){if(!r)continue;
   if(r.name.Contains("Mummy_Ribbons"))r.enabled=keepRibbons||progress<1;
   r.GetPropertyBlock(block);block.SetFloat("_KeepRibbons",keepRibbons?1:0);block.SetFloat(ProgressId,Mathf.Lerp(-.05f,1.25f,progress));r.SetPropertyBlock(block);
  }
 }
}
}


