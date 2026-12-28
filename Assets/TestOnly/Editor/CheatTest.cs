using System; using System.Linq; using System.Reflection; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class CheatTest {
  const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
  static CheatTest(){ if(SessionState.GetBool("ct",false)) EditorApplication.update+=Tick; }
  public static void Run(){ foreach(var f in System.IO.Directory.GetFiles("Temp","Wickwild World*")) System.IO.File.Delete(f); ShaderUtil.allowAsyncCompilation=false; EditorSceneManager.OpenScene(Wickwild.EditorTools.WickwildSceneBuilder.WorldPath); SessionState.SetBool("ct",true); EditorSettings.enterPlayModeOptionsEnabled=false; EditorApplication.isPlaying=true; }
  static int last=-1,step,fails; static float t0; static Mouse ms; static Keyboard kb; static WickController wc; static CheatPanel p; static Vector3 from; static string was;
  static void Say(bool ok,string s){ if(!ok) fails++; Debug.Log($"CT {(ok?"PASS":"FAIL")} {s}"); }
  static void K(params Key[] k)=>InputSystem.QueueStateEvent(kb,new KeyboardState(k));
  static Vector2 Row(int i,float x=.9f){ var rows=(System.Collections.IList)typeof(CheatPanel).GetField("rows",Any).GetValue(p); var a=(Rect)rows[i].GetType().GetField("Area").GetValue(rows[i]); return ((RectTransform)typeof(CheatPanel).GetField("panel",Any).GetValue(p)).TransformPoint(new Vector2(Mathf.Lerp(a.xMin,a.xMax,x),a.center.y)); }
  static void M(Vector2 at,bool L){ var s=new MouseState{position=at}; if(L) s=s.WithButton(MouseButton.Left); InputSystem.QueueStateEvent(ms,s); }
  static void Next(){ step++; t0=Time.time; }
  static void Shot(string n){ var rt=new RenderTexture(1920,1080,24); var cs=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None); foreach(var c in cs){ c.renderMode=RenderMode.ScreenSpaceCamera; c.worldCamera=Camera.main; c.planeDistance=Camera.main.nearClipPlane+.02f; } Canvas.ForceUpdateCanvases(); Camera.main.targetTexture=rt; Camera.main.Render(); RenderTexture.active=rt; var x=new Texture2D(1920,1080,TextureFormat.RGB24,false); x.ReadPixels(new Rect(0,0,1920,1080),0,0); System.IO.File.WriteAllBytes($"Shots/{n}.png",x.EncodeToPNG()); foreach(var c in cs) c.renderMode=RenderMode.ScreenSpaceOverlay; Camera.main.targetTexture=null; }
  static void Tick(){ if(!EditorApplication.isPlaying||Time.frameCount==last||GameObject.Find("Wick")==null) return; last=Time.frameCount; try{ Step(); }catch(Exception e){ Debug.Log("CT EXC "+e.ToString().Replace("\n"," | ")); EditorApplication.Exit(9);} }
  static bool Click(float s,int row,float x=.9f){ if(s<.1f) M(Row(row,x),false); else if(s<.16f) M(Row(row,x),true); else M(Row(row,x),false); return s>.3f; }
  static void Step(){
    if(ms==null){ Time.captureDeltaTime=1f/60; Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; ms=InputSystem.AddDevice<Mouse>(); ms.MakeCurrent(); kb=InputSystem.AddDevice<Keyboard>(); kb.MakeCurrent(); wc=GameObject.Find("Wick").GetComponent<WickController>(); return; }
    if(Time.time<11) return; p??=UnityEngine.Object.FindAnyObjectByType<CheatPanel>(); float s=Time.time-t0; var v=wc.Vitals;
    switch(step){
      case 0: K(Key.P); Next(); break;
      case 1: if(s<.1f) return; K(); if(s<.6f) return; Say(CheatPanel.Open,"P opens the panel"); Say(v.Harm(10,null,"test",true)&&v.Health<95,$"without god mode it hurts: {v.Health:F0}"); Next(); break;
      case 2: if(!Click(s,0)) return; v.Harm(50,null,"test",true); for(int i=0;i<30;i++) v.Spend(10); Say(CheatPanel.God&&v.Health==100&&v.Stamina==100,$"god mode: health {v.Health:F0}, breath {v.Stamina:F0} after a blow and 30 swings"); Next(); break;
      case 3: if(!Click(s,1)) return; Say(WickController.Flying,"a click turns flying on"); from=wc.transform.position; Next(); break;
      case 4: if(s<1.5f){ K(Key.Space); return; } if(s<1.6f){ K(); Say(wc.transform.position.y-from.y>15,$"Space flies up: {wc.transform.position.y-from.y:F0} blocks in 1.5 s"); from=wc.transform.position; t0-=.1f; return; } if(s<3.2f){ K(Key.W,Key.LeftShift); return; } K(); Say(Vector3.Distance(wc.transform.position,from)>40,$"Shift and W: {Vector3.Distance(wc.transform.position,from):F0} blocks in 1.5 s"); from=wc.transform.position; Next(); break;
      case 5: if(s<1f) return; if(s<1.1f) from=wc.transform.position; if(s<2.5f) return; Say(Vector3.Distance(wc.transform.position,from)<.3f,"and stays in the air"); Shot("cheat"); Next(); break;
      case 6: if(!Click(s,1)) return; Next(); break;
      case 7: case 8: case 9: case 10: { int row=step-4; if(s<.2f){ if(s<.02f) was=""; } if(!Click(s,row)) return; if(s<4.5f) return; string here=Towns.Here(UnityEngine.Object.FindAnyObjectByType<BlockWorld>(),wc.transform.position); Towns.Nearest(UnityEngine.Object.FindAnyObjectByType<BlockWorld>(),wc.transform.position,out var t); Say(here!=null&&t.Kind==row-2&&wc.IsGrounded&&Mathf.Abs(wc.transform.position.y-t.Level)<.3f,$"goes to the {t.Is}: {here}, stands on the ground"); from=wc.transform.position; Next(); break; }
      case 11: if(!Click(s,6)) return; if(s<4) return; Say(Vector3.Distance(wc.transform.position,from)>200,$"clicking city again goes on to the next one, {Vector3.Distance(wc.transform.position,from):F0} away"); K(Key.P); Next(); break;
      case 12: if(s<.1f) return; K(); if(s<.4f) return; Say(!CheatPanel.Open,"P closes it"); Debug.Log("CT done fails "+fails); SessionState.SetBool("ct",false); EditorApplication.Exit(fails); break;
    } }
}
