using System; using System.Collections.Generic; using System.Linq; using UnityEditor; using UnityEngine; using Object=UnityEngine.Object;
public static class Retarget {
  // target bone, source bone, target child, source child (children give limb directions)
  static readonly string[][] Map={ new[]{"hips","pelvis"},new[]{"spine","spine_01"},new[]{"chest","spine_03"},new[]{"head","Head"},
    new[]{"upperarm.S","upperarm_S","lowerarm.S","lowerarm_S"},new[]{"lowerarm.S","lowerarm_S","wrist.S","hand_S"},new[]{"wrist.S","hand_S"},
    new[]{"upperleg.S","thigh_S","lowerleg.S","calf_S"},new[]{"lowerleg.S","calf_S","foot.S","foot_S"},new[]{"foot.S","foot_S"} };
  static Transform F(GameObject g,string n)=>g.GetComponentsInChildren<Transform>(true).First(t=>t.name==n);
  static Quaternion Mir(Quaternion q)=>new Quaternion(q.x,-q.y,-q.z,q.w);
  static Vector3 Mir(Vector3 v)=>new Vector3(-v.x,v.y,v.z);
  public static void Run(){ try{ Go(); EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);} }
  public static void Go(){
    const string sp="Assets/TestOnly/UAL/UAL2.fbx", tp="Assets/Wickwild/Characters/Wayfarer/Wayfarer.fbx"; bool mirror=Environment.GetEnvironmentVariable("MIRROR")=="1";
    var imp=(ModelImporter)AssetImporter.GetAtPath(sp); if(imp.animationType!=ModelImporterAnimationType.Generic||imp.clipAnimations.Length>6||imp.clipAnimations.Length==0){ imp.animationType=ModelImporterAnimationType.Generic; imp.animationCompression=ModelImporterAnimationCompression.Off; imp.clipAnimations=imp.defaultClipAnimations.Where(c=>c.name.Contains("Slide")||c.name.ToLower().Contains("tpose")).ToArray(); imp.SaveAndReimport(); }
    var clips=AssetDatabase.LoadAllAssetsAtPath(sp).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__")).ToList(); Debug.Log("RT clips "+string.Join(", ",clips.Select(c=>c.name+" "+c.length)));
    AnimationClip C(string k)=>clips.First(c=>c.name.ToLower().EndsWith(k.ToLower()));
    var s=(GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(sp)); var t=(GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(tp));
    s.transform.rotation=Quaternion.Euler(0,180,0); C("TPose").SampleAnimation(s,0);
    var bones=new List<(Transform t,Transform s,Quaternion tr,Quaternion sr)>();
    foreach(var m in Map) foreach(var side in m[0].Contains(".S")?new[]{"l","r"}:new[]{""}){
      string T(string x)=>x.Replace(".S","."+side); string other=mirror?(side=="l"?"r":"l"):side; string Q(string x)=>x.Replace("_S","_"+other);
      var tb=F(t,T(m[0])); var sb=F(s,Q(m[1])); var sr=mirror?Mir(sb.rotation):sb.rotation; var tr=tb.rotation;
      if(m.Length>2){ var td=F(t,T(m[2])).position-tb.position; var sd=F(s,Q(m[3])).position-sb.position; if(mirror) sd=Mir(sd); Debug.Log($"RT {tb.name} rest {td.normalized:F2} source {sd.normalized:F2}"); tr=Quaternion.FromToRotation(td,sd)*tr; }
      bones.Add((tb,sb,tr,sr)); }
    var hips=F(t,"hips"); var pel=F(s,"pelvis"); Vector3 h0=hips.position,p0=pel.position; float k=h0.y/p0.y; Debug.Log($"RT hip {h0} {p0} scale {k:F2}");
    var skins=t.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>r.name.StartsWith("Rogue_")&&!r.name.Contains("Cape")).ToArray(); var mesh=new Mesh();
    System.IO.Directory.CreateDirectory("Assets/Wickwild/Characters/Wayfarer/Slide");
    float loopLift=0; foreach(var (src,name,loop) in new[]{("Slide_Loop","Slide",true),("Slide_Start","Slide Start",false),("Slide_Exit","Slide Exit",false)}){
      var c=C(src); int n=Mathf.RoundToInt(c.length*30); var rot=bones.ToDictionary(b=>b.t,b=>new List<Quaternion>()); var pos=new List<Vector3>(); var tops=new List<string>(); var lows=new List<float>(); 
      for(int pass=0;pass<2;pass++){ for(int i=0;i<=n;i++){ float time=c.length*i/n; c.SampleAnimation(s,time);
        var pd=(pel.position-p0)*k; if(mirror) pd=Mir(pd); pd.x=pd.z=0; float lift=0;
        if(pass==1){ float a=(float)i/n; lift=loop?loopLift:Mathf.Max(-lows[i], loopLift*(src=="Slide_Start"?Mathf.SmoothStep(0,1,a):Mathf.SmoothStep(1,0,a))); }
        hips.position=h0+pd+Vector3.up*lift;
        float aa=(float)i/n, w=1f*(loop?1:src=="Slide_Start"?Mathf.SmoothStep(0,1,aa*1.6f):Mathf.SmoothStep(1,0,aa*1.3f)); var side=Quaternion.LookRotation(Vector3.left,new Vector3(0,Mathf.Sin(0.42f),-Mathf.Cos(0.42f)));
        Quaternion Dl((Transform t,Transform s,Quaternion tr,Quaternion sr) b)=>(mirror?Mir(b.s.rotation):b.s.rotation)*Quaternion.Inverse(b.sr);
        var ch=bones.First(b=>b.t.name=="chest"); var turn=Quaternion.Slerp(Dl(ch),side,w)*Quaternion.Inverse(Dl(ch));
        foreach(var b in bones){ var d=Dl(b); var bn=b.t.name; if(bn=="hips"||bn=="spine"||bn=="chest") d=Quaternion.Slerp(d,Quaternion.AngleAxis(bn=="hips"?14:22,Vector3.forward)*side,w*(bn=="hips"?0.85f:0.95f)); else if(bn=="head") d=Quaternion.Slerp(d,Quaternion.Euler(-34,-22,24),w); else if(bn.Contains("arm")||bn.Contains("wrist")) d=turn*d; b.t.rotation=d*b.tr; Vector3 want=bn=="upperarm.r"?new Vector3(.9f,.6f,.1f):bn=="lowerarm.r"?new Vector3(.75f,.65f,.35f):bn=="upperarm.l"?new Vector3(-.75f,-.5f,-.35f):bn=="lowerarm.l"?new Vector3(-.35f,-.3f,.9f):bn=="upperleg.r"?new Vector3(.12f,.16f,1):bn=="lowerleg.r"?new Vector3(.05f,-.12f,1):bn=="upperleg.l"?new Vector3(-.35f,.1f,.9f):bn=="lowerleg.l"?new Vector3(.75f,-.1f,.35f):Vector3.zero; if(want!=Vector3.zero){ var child=b.t.GetChild(0); foreach(Transform q0 in b.t) if(q0.name.Contains("lower")||q0.name.StartsWith("wrist")||q0.name.StartsWith("foot")) child=q0; bool leg=bn.Contains("leg"); b.t.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(child.position-b.t.position,want),w*(leg?0.75f:0.9f))*b.t.rotation; } }
        float lo=9,hi=-9; foreach(var sk in skins){ sk.BakeMesh(mesh,true); var mt=sk.transform.localToWorldMatrix; foreach(var v in mesh.vertices){ float y=mt.MultiplyPoint3x4(v).y; lo=Mathf.Min(lo,y); hi=Mathf.Max(hi,y);} }
        if(pass==0) lows.Add(lo); else { if(i%5==0) tops.Add($"{time:F2}:{lo*0.73f:F2}..{hi*0.73f:F2}"); pos.Add(hips.localPosition); foreach(var b in bones){ var q=b.t.localRotation; var L=rot[b.t]; if(L.Count>0&&Quaternion.Dot(L[L.Count-1],q)<0) q=new Quaternion(-q.x,-q.y,-q.z,-q.w); L.Add(q);} } }
        if(pass==0&&loop) loopLift=-lows.Average(); }
      var o=new AnimationClip{frameRate=30,name=name};
      void Set(Transform b,string prop,Func<int,float> f){ var cu=new AnimationCurve(); for(int i=0;i<=n;i++) cu.AddKey(new Keyframe(c.length*i/n,f(i))); for(int i=0;i<=n;i++){ AnimationUtility.SetKeyLeftTangentMode(cu,i,AnimationUtility.TangentMode.ClampedAuto); AnimationUtility.SetKeyRightTangentMode(cu,i,AnimationUtility.TangentMode.ClampedAuto);} o.SetCurve(AnimationUtility.CalculateTransformPath(b,t.transform),typeof(Transform),prop,cu); }
      foreach(var b in bones){ var L=rot[b.t]; Set(b.t,"localRotation.x",i=>L[i].x); Set(b.t,"localRotation.y",i=>L[i].y); Set(b.t,"localRotation.z",i=>L[i].z); Set(b.t,"localRotation.w",i=>L[i].w); }
      Set(hips,"localPosition.x",i=>pos[i].x); Set(hips,"localPosition.y",i=>pos[i].y); Set(hips,"localPosition.z",i=>pos[i].z);
      o.EnsureQuaternionContinuity(); var set=AnimationUtility.GetAnimationClipSettings(o); set.loopTime=loop; AnimationUtility.SetAnimationClipSettings(o,set);
      string path=$"Assets/Wickwild/Characters/Wayfarer/Slide/{name}.anim"; var old=AssetDatabase.LoadAssetAtPath<AnimationClip>(path); if(old){ EditorUtility.CopySerialized(o,old); old.name=name; } else AssetDatabase.CreateAsset(o,path);
      Debug.Log($"RT {name} height low..high "+string.Join(" ",tops)); }
    AssetDatabase.SaveAssets();
    // contact sheet: side, front, top views of baked poses
    foreach(var r in t.GetComponentsInChildren<Renderer>(true)) if(r.transform.parent.name.StartsWith("handslot")) r.gameObject.SetActive(false);
    var cam=new GameObject("c").AddComponent<Camera>(); cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=new Color(.6f,.7f,.8f); cam.orthographic=true; cam.orthographicSize=1.5f; var li=new GameObject("l").AddComponent<Light>(); li.type=LightType.Directional; li.transform.rotation=Quaternion.Euler(50,30,0);
    Object.DestroyImmediate(s); ShaderUtil.allowAsyncCompilation=false; var mat=AssetDatabase.LoadAssetAtPath<Material>("Assets/Wickwild/Materials/Wick Hero.mat"); var sheet=new Texture2D(1500,900,TextureFormat.RGB24,false); var rt=new RenderTexture(300,300,24); cam.targetTexture=rt;
    var fr=new[]{("Slide Start",0.12f),("Slide Start",0.5f),("Slide",0.3f),("Slide",1.2f),("Slide Exit",0.25f)};
    cam.Render(); for(int f=0;f<5;f++){ AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Wickwild/Characters/Wayfarer/Slide/{fr[f].Item1}.anim").SampleAnimation(t,fr[f].Item2); var tmp=new List<GameObject>(); 
      foreach(var r in t.GetComponentsInChildren<SkinnedMeshRenderer>(true)){ if(!r.gameObject.activeInHierarchy) continue; var g=new GameObject("b"); var bm=new Mesh(); r.BakeMesh(bm,true); g.transform.SetPositionAndRotation(r.transform.position,r.transform.rotation); g.transform.localScale=r.transform.lossyScale; g.AddComponent<MeshFilter>().sharedMesh=bm; g.AddComponent<MeshRenderer>().sharedMaterial=mat; r.enabled=false; tmp.Add(g);} 
      for(int v=0;v<3;v++){ var d=v==0?Vector3.right:v==1?Vector3.back:Vector3.up; cam.transform.position=new Vector3(0,0.8f,0)+d*5; cam.transform.LookAt(new Vector3(0,0.8f,0),v==2?Vector3.forward:Vector3.up); cam.Render(); RenderTexture.active=rt; sheet.ReadPixels(new Rect(0,0,300,300),f*300,(2-v)*300);} foreach(var g in tmp) Object.DestroyImmediate(g); }
    sheet.Apply(); System.IO.File.WriteAllBytes("Shots/retarget"+(mirror?"_m":"")+".png",sheet.EncodeToPNG());
  }
}
