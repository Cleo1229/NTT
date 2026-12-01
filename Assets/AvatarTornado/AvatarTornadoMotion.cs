using UnityEngine;
[RequireComponent(typeof(ParticleSystem))]
public class AvatarTornadoMotion : MonoBehaviour {
 [Min(.1f)] public float height=2.5f;
 public float baseRadius=.34f, topRadius=.72f, turns=2.8f, wind=.10f;
 ParticleSystem ps; ParticleSystem.Particle[] buffer;
 void LateUpdate(){Apply();}
 public void Apply(){
  if(!ps)ps=GetComponent<ParticleSystem>();
  if(buffer==null||buffer.Length<ps.main.maxParticles)buffer=new ParticleSystem.Particle[ps.main.maxParticles];
  int count=ps.GetParticles(buffer);
  for(int i=0;i<count;i++){
   var p=buffer[i];float t=1-p.remainingLifetime/p.startLifetime;
   float seed=(p.randomSeed%10007)/10007f;
   float angle=seed*Mathf.PI*2+t*turns*Mathf.PI*2;
   float radius=Mathf.Lerp(baseRadius,topRadius,Mathf.Pow(t,1.6f))*(.85f+.3f*seed);
   p.position=new Vector3(Mathf.Cos(angle)*radius+wind*t*t, .025f+height*t,Mathf.Sin(angle)*radius);
   p.velocity=Vector3.zero;buffer[i]=p;
  }
  ps.SetParticles(buffer,count);
 }
}

