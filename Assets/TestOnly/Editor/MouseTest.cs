using System; using System.Reflection; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class MouseTest {
  const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
  static MouseTest(){ if(SessionState.GetBool("mt",false)) EditorApplication.update+=Tick; }
  public static void Run(){ foreach(var f in System.IO.Directory.GetFiles("Temp","Wickwild World*")) System.IO.File.Delete(f); EditorSceneManager.OpenScene(Wickwild.EditorTools.WickwildSceneBuilder.WorldPath); SessionState.SetBool("mt",true); EditorSettings.enterPlayModeOptionsEnabled=false; EditorApplication.isPlaying=true; }
  static int last=-1,step,wait,fails; static Mouse ms; static Keyboard kb; static GameMenu m;
  static void Say(bool ok,string s){ if(!ok) fails++; Debug.Log($"MT {(ok?"PASS":"FAIL")} {s}"); }
  static Vector2 At(string name,float share=-1){ var lines=(System.Collections.IList)typeof(GameMenu).GetField("lines",Any).GetValue(m); var g=(MenuGraphic)typeof(GameMenu).GetField("back",Any).GetValue(m); foreach(var l in lines) if((string)l.GetType().GetField("Name").GetValue(l)==name){ var a=(Rect)l.GetType().GetField("Area").GetValue(l); var s=GameMenu.Slider(a); var p=share<0?a.center:new Vector2(Mathf.Lerp(s.xMin,s.xMax,share),a.center.y); return g.rectTransform.TransformPoint(p); } Debug.Log("MT no line "+name); return default; }
  static void M(Vector2 p,bool down){ var s=new MouseState{position=p}; if(down) s=s.WithButton(MouseButton.Left); InputSystem.QueueStateEvent(ms,s); }
  static void Tick(){ if(!EditorApplication.isPlaying||Time.frameCount==last||GameObject.Find("Wick")==null) return; last=Time.frameCount; try{ Step(); }catch(Exception e){ Debug.Log("MT EXC "+e.ToString().Replace("\n"," | ")); EditorApplication.Exit(9);} }
  static void Step(){ if(ms==null){ Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; ms=InputSystem.AddDevice<Mouse>(); ms.MakeCurrent(); kb=InputSystem.AddDevice<Keyboard>(); kb.MakeCurrent(); return; }
    if(Time.realtimeSinceStartup<0||Time.time<5) return; if(wait-->0) return; m??=UnityEngine.Object.FindAnyObjectByType<Hotbar>().Menu;
    switch(step++){
      case 0: m.Toggle(); wait=40; break;
      case 1: Say(m.PageNow=="Pause","open, screen "+Screen.width+"x"+Screen.height); M(At("Settings"),false); wait=4; break;
      case 2: M(At("Settings"),true); wait=3; break;
      case 3: M(At("Back"),false); wait=40; Say(m.PageNow=="Settings","a click opens the settings"); break;
      case 4: M(At("Interface size",.5f),false); wait=3; break;
      case 5: M(At("Interface size",.5f),true); wait=3; break;
      case 6: M(At("Interface size",.95f),true); wait=3; break;
      case 7: Say(GameOptions.Get(GameOptions.Kind.HudSize)>=130,$"dragging a slider: interface size {GameOptions.Get(GameOptions.Kind.HudSize)}"); M(At("Interface size",.95f),false); wait=4; break;
      case 8: M(At("Danger",0f),false); wait=3; break;
      case 9: M(At("Danger",0f),true); wait=3; break;
      case 10: Say(GameOptions.Say(GameOptions.Kind.Danger)=="Peaceful"&&GameOptions.Harm==0,$"danger: {GameOptions.Say(GameOptions.Kind.Danger)}"); M(At("Danger",0f),false); wait=4; break;
      case 11: M(At("Back"),false); wait=4; break;
      case 12: M(At("Back"),true); wait=3; break;
      case 13: M(At("Continue"),false); wait=40; Say(m.PageNow=="Pause","back to the first page"); break;
      case 14: M(At("Continue"),true); wait=3; break;
      case 15: M(default,false); Say(m.PageNow=="None"&&Time.timeScale==1,"continue goes on"); Debug.Log("MT done fails "+fails); SessionState.SetBool("mt",false); EditorApplication.Exit(fails); break; } }
}
