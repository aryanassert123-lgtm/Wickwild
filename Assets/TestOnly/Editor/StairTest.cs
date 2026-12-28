using System; using System.Linq; using System.Reflection; using System.Collections.Generic; using Unity.Mathematics; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class StairTest { // walks up the stairs of a wall, on the left, in the middle and on the right
  const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
  static StairTest(){ if(SessionState.GetBool("st",false)) EditorApplication.update+=Tick; }
  public static void Run(){ foreach(var f in System.IO.Directory.GetFiles("Temp","Wickwild World*")) System.IO.File.Delete(f); EditorSceneManager.OpenScene(Wickwild.EditorTools.WickwildSceneBuilder.WorldPath); SessionState.SetBool("st",true); EditorSettings.enterPlayModeOptionsEnabled=false; EditorApplication.isPlaying=true; }
  static int last=-1,k,fails,n; static float t0; static WickController wc; static Keyboard kb; static Town c; static Transform stair; static float top; static readonly float[] Aside={-5.0f,-3.7f,-2.4f};
  static void At(Vector3 p){ var cc=wc.GetComponent<CharacterController>(); cc.enabled=false; wc.transform.position=p; cc.enabled=true; }
  static void Tick(){ if(!EditorApplication.isPlaying||Time.frameCount==last||GameObject.Find("Wick")==null) return; last=Time.frameCount; try{ Step(); }catch(Exception e){ Debug.Log("ST EXC "+e.ToString().Replace("\n"," | ")); EditorApplication.Exit(9);} }
  static void Step(){
    if(wc==null){ Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; kb=InputSystem.AddDevice<Keyboard>(); Camera.main.targetTexture=new RenderTexture(640,360,24); wc=GameObject.Find("Wick").GetComponent<WickController>(); var w=UnityEngine.Object.FindAnyObjectByType<BlockWorld>(); var q=w.StartColumn; int2 home=(int2)math.floor(new float2(q.x,q.y)/460f); float best=1e9f; for(int x=-5;x<=5;x++)for(int z=-5;z<=5;z++){ var t=LandProbe.TownIn(home+new int2(x,z),w.Seed); float d=math.distance(t.Middle,new float2(q.x,q.y)); if(t.Kind==3&&d<best){ best=d; c=t; } } t0=6; return; }
    if(k==3){ top=Mathf.Max(top,wc.transform.position.y-c.Level); }
    if(Time.time<t0) return;
    switch(k){
      case 0: At(new Vector3(c.Middle.x+45,c.Level+.2f,c.Middle.y+18)); k++; t0=Time.time+9; break;
      case 1: stair=Resources.FindObjectsOfTypeAll<MeshFilter>().Where(m=>m.name=="wall stairs").Select(m=>m.transform).OrderBy(t=>Vector3.Distance(t.position,wc.transform.position)).First(); k++; break;
      case 2: { var foot=stair.TransformPoint(new Vector3(Aside[n],.15f,-3.6f)); At(foot); var d=stair.forward; var cam=Camera.main.GetComponent<OrbitCamera>(); cam.GetType().GetField("yaw",Any).SetValue(cam,Mathf.Atan2(d.x,d.z)*57.3f); InputSystem.QueueStateEvent(kb,new KeyboardState(Key.W)); top=0; k++; t0=Time.time+3.2f; break; }
      case 3: { InputSystem.QueueStateEvent(kb,new KeyboardState()); bool ok=top>4.4f; if(!ok) fails++; Debug.Log($"ST {(ok?"PASS":"FAIL")} walks up at {Aside[n]} from the wall: {top:F2} high, collider {stair.GetComponent<MeshCollider>()!=null}"); n++; k=n<Aside.Length?2:4; t0=Time.time+.4f; break; }
      default: Debug.Log("ST done fails "+fails); SessionState.SetBool("st",false); EditorApplication.Exit(fails); break;
    } }
}
