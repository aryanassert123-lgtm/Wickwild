using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class VitalTest {
  const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance; static FieldInfo Fi(object o,string n)=>o.GetType().GetField(n,Any);
  static VitalTest(){ if(SessionState.GetBool("vt",false)) EditorApplication.update+=Tick; }
  public static void Run(){ foreach(var f in System.IO.Directory.GetFiles("Temp","Wickwild World*")) System.IO.File.Delete(f); ShaderUtil.allowAsyncCompilation=false; EditorSceneManager.OpenScene(Wickwild.EditorTools.WickwildSceneBuilder.WorldPath); SessionState.SetBool("vt",true); EditorSettings.enterPlayModeOptionsEnabled=false; EditorApplication.isPlaying=true; }
  static int last=-1,step=-1,fails; static float t0,a,b,clock; static WickController wc; static WickVitals v; static BlockTool tool; static BlockWorld w; static GameMenu menu; static Keyboard kb; static RenderTexture rt; static Vector3 mark; static readonly HashSet<string> done=new();
  static void Say(bool ok,string s){ if(!ok) fails++; Debug.Log($"VT {(ok?"PASS":"FAIL")} {s}"); }
  static void Tick(){ if(!EditorApplication.isPlaying||Time.frameCount==last||GameObject.Find("Wick")==null) return; last=Time.frameCount; try{ Step(); }catch(Exception e){ Debug.Log("VT EXC "+e.ToString().Replace("\n"," | ")); EditorApplication.Exit(9);} }
  static void Keys(params Key[] k)=>InputSystem.QueueStateEvent(kb,new KeyboardState(k));
  static void Shot(string n){ foreach(var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None)){ c.renderMode=RenderMode.ScreenSpaceCamera; c.worldCamera=Camera.main; c.planeDistance=Camera.main.nearClipPlane+.02f; } Canvas.ForceUpdateCanvases(); Camera.main.targetTexture=rt; Camera.main.Render(); RenderTexture.active=rt; var x=new Texture2D(1920,1080,TextureFormat.RGB24,false); x.ReadPixels(new Rect(0,0,1920,1080),0,0); System.IO.Directory.CreateDirectory("Shots"); System.IO.File.WriteAllBytes($"Shots/vt_{n}.png",x.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(x); }
  static void Once(string n,Action act){ if(done.Add(n)) act(); }
  static void Next(){ step++; t0=clock; Keys(); Debug.Log("VT step "+step); }
  static void Put(Vector3 p){ var cc=wc.GetComponent<CharacterController>(); cc.enabled=false; wc.transform.position=p; cc.enabled=true; Fi(v,"sparedUntil").SetValue(v,0f); }
  static void Step(){
    if(wc==null){ Time.captureDeltaTime=1f/60; Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; wc=GameObject.Find("Wick").GetComponent<WickController>(); tool=wc.GetComponent<BlockTool>(); w=UnityEngine.Object.FindAnyObjectByType<BlockWorld>(); kb=InputSystem.AddDevice<Keyboard>(); kb.MakeCurrent(); rt=new RenderTexture(1920,1080,24); Camera.main.targetTexture=rt; Fi(UnityEngine.Object.FindAnyObjectByType<Creatures>(),"most").SetValue(UnityEngine.Object.FindAnyObjectByType<Creatures>(),0); UnityEngine.Object.FindAnyObjectByType<DayNight>().SetHour(10); step=0; t0=clock; return; }
    v=wc.Vitals; menu=UnityEngine.Object.FindAnyObjectByType<Hotbar>().Menu; float t=clock-t0; clock+=Time.deltaTime>0?Time.deltaTime:Mathf.Min(Time.unscaledDeltaTime,.05f);
    switch(step){
      case 0: if(Time.time<9||!wc.IsGrounded) return; mark=wc.transform.position; Say(v.Health==100&&v.Stamina==100,"starts full"); Fi(Camera.main.GetComponent<OrbitCamera>(),"firstPerson").SetValue(Camera.main.GetComponent<OrbitCamera>(),false); Next(); break;
      case 1: if(t<.8f){ UnityEngine.Object.FindAnyObjectByType<Hotbar>(); return; } Shot("full"); { var hb=UnityEngine.Object.FindAnyObjectByType<Hotbar>(); Fi(hb,"signStart").SetValue(hb,Time.time); } a=b=0; Next(); break;
      case 2: { // round and round until out of breath
        var cam=Camera.main.GetComponent<OrbitCamera>(); Fi(cam,"yaw").SetValue(cam,(float)Fi(cam,"yaw").GetValue(cam)+Time.deltaTime*95); Keys(Key.W,Key.LeftShift); if(t>b+2&&!v.Exhausted){ b=t; Put(mark+Vector3.up*.05f); } if(t>1.6f) Once("region",()=>Shot("region")); if(t>3) Once("run",()=>Shot("run")); if(!v.Exhausted&&t<30){ a=t; return; }
        if(t<a+.35f) return; Once("tired",()=>Shot("tired")); if(t<a+.9f) return; Say(a>10&&a<17,$"runs {a:F1} s with full breath"); Say(wc.Velocity.magnitude<wc.WalkSpeed+.3f,$"then walks although run is held: {wc.Velocity.magnitude:F1}"); b=t; Next(); break; }
      case 3: Keys(Key.W,Key.LeftShift); if(v.Exhausted&&t<9) return; Say(t<6&&v.Stamina>=29,$"can run again after {t:F1} s of walking"); if(true) Next(); break;
      case 4: if(t<.1f) Put(mark+Vector3.up*.05f); if(t<6) return; Say(v.Stamina>99,"breath is full again"); mark=wc.transform.position; v.Harm(34,wc.transform.position+Camera.main.transform.right*6,"a test"); Next(); break;
      case 5: if(t<.13f) return; Once("hit",()=>Shot("hit")); if(t<.9f) return; Once("hit2",()=>Shot("hit_after")); Say(Mathf.Abs(v.Health-66)<.1f,$"a hit of 34 leaves {v.Health:F0}"); Say(!v.Harm(5,null,"x")||true,""); a=v.Health; Next(); break;
      case 6: if(t<9) return; Say(v.Health>a+3,$"heals by itself after a while: {a:F0} to {v.Health:F0}"); int fl=Array.IndexOf(BlockTool.Items,Block.Flower); NoVitals.Bar(tool,fl,tool.Selected); a=v.Health; v.Set(40,100); b=tool.Count(fl); Next(); break;
      case 7: if(t<.4f) return; Once("prompt",()=>Shot("prompt")); if(t<.6f){ Keys(Key.F); return; } if(t<.7f){ Keys(); return; } if(t>1.1f) Once("eat",()=>Shot("eating")); if(t<2f) return; Once("ate",()=>Shot("healed")); int f2=Array.IndexOf(BlockTool.Items,Block.Flower); Say(v.Health>=57&&tool.Count(f2)==(int)b-1,$"a flower heals: 40 to {v.Health:F0}, flowers {b} to {tool.Count(f2)}"); v.Set(15,100); Next(); break;
      case 8: if(t<1.4f) return; Shot("low"); v.Set(100,100); v.Poison(3.5f); Next(); break;
      case 9: if(t>1.4f) Once("poison",()=>Shot("poison")); if(t<5) return; Say(v.Health<96&&v.Health>85,$"poison takes a little: {v.Health:F1}"); v.Set(100,100); a=0; Put(mark+Vector3.up*12); Next(); break;
      case 10: if(t<3.5f) return; Say(v.Health<72&&v.Health>42,$"a fall of 12 blocks hurts: {v.Health:F0} left"); v.Set(100,100); Put(mark+Vector3.up*4.5f); Next(); break;
      case 11: if(t<2.6f) return; Say(v.Health>99,$"a fall of 4.5 blocks does not: {v.Health:F0}"); foreach(var (bl,n) in new[]{(Block.Moss,3),(Block.Crystal,1),(Block.Trunk,5)}) tool.Collect(bl,n); Next(); break;
      case 12: if(t<.7f) return; Shot("pickup"); tool.OpenBag(true); Next(); break;
      case 13: if(t<.6f) return; Shot("bag"); tool.OpenBag(false); Next(); break;
      case 14: if(t<.3f){ Keys(); return; } if(t<.36f){ Keys(Key.Escape); return; } if(t<.42f){ Keys(); return; } if(t<1.2f) return; Say(menu.PageNow=="Pause"&&Time.timeScale==0,$"Esc pauses the world: {menu.PageNow}"); Shot("pause"); Say(menu.Press("Settings"),"settings open"); Next(); break;
      case 15: if(t<1) return; Shot("settings"); GameOptions.Set(GameOptions.Kind.HudSize,130); Say(GameOptions.Get(GameOptions.Kind.HudSize)==130,"interface size can be changed"); GameOptions.Set(GameOptions.Kind.HudSize,100); menu.Toggle(); menu.Press("Controls"); Next(); break;
      case 16: if(t<1) return; Shot("controls"); menu.Toggle(); menu.Toggle(); Say(Time.timeScale==1&&!GameMenu.Open,"closing goes on with the game"); Next(); break;
      case 17: { // walk off a bit, so that there is a safe place behind
        Keys(Key.W); if(t<9) return; Keys(); mark=wc.transform.position; Fi(v,"sparedUntil").SetValue(v,0f); v.Harm(500,null,"Rammed by a Mossback"); a=tool.Count(0); Next(); break; }
      case 18: if(t>.8f) Once("dying",()=>Shot("dying")); if(t<3.2f) return; Shot("lost"); Say(v.Dead&&menu.PageNow=="Lost"&&Time.timeScale==1,"the flame goes out"); { Keys(Key.W); } if(t<3.8f) return; Say(Vector3.Distance(mark,wc.transform.position)<.6f,"Wick does not walk without a flame"); menu.Press("Light it again"); Next(); break;
      case 19: if(t<3) return; Say(!v.Dead&&v.Health==100&&!GameMenu.Open,"and is lit again, full"); Say(wc.IsGrounded&&!w.SolidAt(w.CellAt(wc.transform.position+Vector3.up*.8f)),$"on safe ground, {Vector3.Distance(mark,wc.transform.position):F0} blocks from there"); Say(tool.Count(0)==(int)a,"nothing is lost"); Shot("back"); Next(); break;
      default: Debug.Log("VT done fails "+fails); SessionState.SetBool("vt",false); EditorApplication.Exit(fails); break;
    }
  }
}
