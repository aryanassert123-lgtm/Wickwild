using System.Collections.Generic; using System.Reflection; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class Fly {
  static Fly(){ if(SessionState.GetBool("fly",false)) EditorApplication.update+=Tick; }
  public static void Run(){ Wickwild.EditorTools.WickwildSceneBuilder.Build(); EditorSceneManager.OpenScene("Assets/Wickwild/Scenes/FirstIsland.unity"); SessionState.SetBool("fly",true); EditorApplication.EnterPlaymode(); }
  static Keyboard kb; static int trip=-1,frames,fails,shots; static float t0,maxY,nextShot; static bool lifted; static float lastG; static List<Updraft> ups; static Vector3 start; static WickController wc; static CharacterController cc; static OrbitCamera cam;
  // start column, updraft index, destination column, lowest acceptable height there
  static readonly (string n,Vector2 s,int u,Vector2 d,float y)[] Trips={ ("low island to main",new Vector2(-1,-1),0,new Vector2(50,26),14.5f),("small island to main",new Vector2(-1,-1),1,new Vector2(24,46),14.5f),("main to high island",new Vector2(49,46),2,new Vector2(63,58),19.5f),("main to low island",new Vector2(54,22),-1,new Vector2(64,14),8f) };
  static float GroundY(float x,float z){ return Physics.Raycast(new Vector3(x+.5f,60,z+.5f),Vector3.down,out var h,100,~4)?h.point.y:-99; }
  static void Next(){ trip++; if(trip>=Trips.Length){ Debug.Log("FLY done fails "+fails); SessionState.SetBool("fly",false); EditorApplication.Exit(fails); return; } var T=Trips[trip]; var u=T.u>=0?ups[T.u].transform.position:Vector3.zero; start=T.s.x<0?u+Vector3.up*0.05f:new Vector3(T.s.x+.5f,GroundY(T.s.x,T.s.y)+0.05f,T.s.y+.5f); cc.enabled=false; wc.transform.position=start; cc.enabled=true; t0=Time.time; lifted=T.u<0; maxY=-99; shots=0; nextShot=0; InputSystem.QueueStateEvent(kb,new KeyboardState()); }
  static void Tick(){ if(!EditorApplication.isPlaying||GameObject.Find("Wick")==null||Time.frameCount==frames) return; frames=Time.frameCount;
    if(kb==null){ wc=GameObject.Find("Wick").GetComponent<WickController>(); cc=wc.GetComponent<CharacterController>(); cam=Object.FindAnyObjectByType<OrbitCamera>(); kb=InputSystem.AddDevice<Keyboard>(); Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; new GameObject("late").AddComponent<LateShot>(); Time.captureDeltaTime=1f/60; ShaderUtil.allowAsyncCompilation=false; ups=new List<Updraft>(Object.FindObjectsByType<Updraft>(FindObjectsSortMode.None)); ups.Sort((a,b)=>Order(a).CompareTo(Order(b))); foreach(var u in ups) Debug.Log($"FLY updraft {u.transform.position} top {u.Top}"); Next(); return; }
    var T=Trips[trip]; var p=wc.transform.position; float t=Time.time-t0; maxY=Mathf.Max(maxY,p.y); var up=T.u>=0?ups[T.u]:null; if(up&&p.y>up.Top-2f) lifted=true;
    var goal=lifted?new Vector3(T.d.x+.5f,0,T.d.y+.5f):up.transform.position; var to=goal-p; to.y=0; float yaw=Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg; typeof(OrbitCamera).GetField("yaw",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(cam,yaw);
    var k=new List<Key>(); bool go=T.s.x>=0; if(t>0.5f&&(go||lifted)&&to.magnitude>1.2f){ k.Add(Key.W); if(!wc.IsGliding) k.Add(Key.LeftShift);} 
    // run off the edge or hop, then press again and hold
    if(cc.isGrounded) lastG=Time.time; bool air=Time.time-lastG>0.25f; bool overVoid=!Physics.Raycast(p+Vector3.up*.2f,Vector3.down,4f,~4);
    if(!go){ if(t>0.5f&&t<0.58f) k.Add(Key.Space); if(t>0.75f) k.Add(Key.Space);} else if(air&&(overVoid||wc.IsGliding)) k.Add(Key.Space);
    if(go&&cc.isGrounded&&t>1f&&wc.Velocity.magnitude<1f) k.Add(Key.Space);
    if(t>nextShot&&wc.IsGliding&&shots<4){ string n=$"fly{trip}_{shots}"; LateShot.Pending=()=>Shot(n); shots++; nextShot=t+0.9f; }
    bool there=lifted&&cc.isGrounded&&t>1.5f&&p.y>=T.y&&new Vector2(p.x-T.d.x,p.z-T.d.y).magnitude<(trip<2?26:8)&&new Vector2(p.x-start.x,p.z-start.z).magnitude>6;
    if(there||t>22||p.y<-5){ if(!there) fails++; Debug.Log($"FLY {(there?"PASS":"FAIL")} {T.n} from {start:F1} to {p:F1} peak {maxY:F1} in {t:F1}s"); Next(); return; }
    InputSystem.QueueStateEvent(kb,new KeyboardState(k.ToArray())); }
  static int Order(Updraft u)=>u.transform.position.x>50&&u.transform.position.z<30?0:u.transform.position.x<30?1:2;
  static void Shot(string n){ var c=Camera.main; var rt=new RenderTexture(960,540,24); c.targetTexture=rt; c.Render(); RenderTexture.active=rt; var x=new Texture2D(960,540,TextureFormat.RGB24,false); x.ReadPixels(new Rect(0,0,960,540),0,0); x.Apply(); c.targetTexture=null; RenderTexture.active=null; System.IO.File.WriteAllBytes("Shots/"+n+".png",x.EncodeToPNG()); }
}
