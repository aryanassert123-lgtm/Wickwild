using System.Collections.Generic; using System.Diagnostics; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.Rendering; using Debug=UnityEngine.Debug;
public static class Cost {
 public static void Run(){
  ShaderUtil.allowAsyncCompilation=false; EditorSceneManager.OpenScene("Assets/Wickwild/Scenes/FirstIsland.unity");
  var cam=Camera.main; var rt=new RenderTexture(1920,1080,24); cam.targetTexture=rt; var px=new Texture2D(1,1);
  var wick=GameObject.Find("Wick"); var all=wick.GetComponentsInChildren<Renderer>(); var lan=all.Where(r=>r.transform.parent.name=="Lantern").ToArray();
  void Set(IEnumerable<Renderer> rs,bool on){ foreach(var r in rs) r.enabled=on; }
  var modes=new (string,System.Action)[]{ ("all",()=>{}),("no lantern",()=>Set(lan,false)),("no hero",()=>Set(all,false)),("no hero shadows",()=>{foreach(var r in all) r.shadowCastingMode=ShadowCastingMode.Off;}) };
  var res=modes.ToDictionary(m=>m.Item1,m=>new List<double>());
  // interleave so background load hits every variant equally
  for(int round=0;round<14;round++) foreach(var m in modes){ m.Item2(); for(int k=0;k<5;k++){ var s=Stopwatch.StartNew(); cam.Render(); RenderTexture.active=rt; px.ReadPixels(new Rect(0,0,1,1),0,0); RenderTexture.active=null; if(k>1&&round>0) res[m.Item1].Add(s.Elapsed.TotalMilliseconds);} Set(all,true); foreach(var r in all) r.shadowCastingMode=ShadowCastingMode.On; }
  foreach(var r in res){ r.Value.Sort(); Debug.Log($"COST {r.Key,-18} median {r.Value[r.Value.Count/2]:F1} best {r.Value[0]:F1}"); }
  var hero=wick.transform.Find("Visual/Hero").gameObject; 
  foreach(var c in AssetDatabase.LoadAllAssetsAtPath("Assets/Wickwild/Characters/Wayfarer/Wayfarer.fbx").OfType<AnimationClip>().Where(c=>c.name=="Walking_A"||c.name=="Running_A")){
   var p=Object.Instantiate(hero); p.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity); var f=p.GetComponentsInChildren<Transform>().First(t=>t.name=="foot.l"); var toe=p.GetComponentsInChildren<Transform>().First(t=>t.name=="toes.l");
   var sb=""; for(int i=0;i<=16;i++){ c.SampleAnimation(p,c.length*i/16); sb+=$" ({toe.position.y:F2},{toe.position.z:F2})"; } Debug.Log($"COST {c.name} len {c.length:F2} toe y,z:{sb}"); Object.DestroyImmediate(p); }
  EditorApplication.Exit(0); } }
