using System; using System.Linq; using System.Reflection; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel; using Wickwild;
[InitializeOnLoad] public static class BagTest {
  const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
  static BagTest(){ if(SessionState.GetBool("bg",false)) EditorApplication.update+=Tick; }
  public static void Run(){ foreach(var f in System.IO.Directory.GetFiles("Temp","Wickwild World*")) System.IO.File.Delete(f); ShaderUtil.allowAsyncCompilation=false; EditorSceneManager.OpenScene(Wickwild.EditorTools.WickwildSceneBuilder.WorldPath); SessionState.SetBool("bg",true); EditorSettings.enterPlayModeOptionsEnabled=false; EditorApplication.isPlaying=true; }
  static int last=-1,step,sub,fails; static Mouse ms; static Keyboard kb; static BlockTool t; static Hotbar h; static float t0;
  static void Say(bool ok,string s){ if(!ok) fails++; Debug.Log($"BG {(ok?"PASS":"FAIL")} {s}"); }
  static object G(string n)=>typeof(Hotbar).GetField(n,Any).GetValue(h);
  static Vector2 P(int slot){ if(slot<0) return new Vector2(Screen.width*.03f,Screen.height*.5f); if(slot<9){ var b=(HotbarGraphic)G("bar"); return b.rectTransform.TransformPoint(new Vector2((slot-4)*73f,0)); } var g=(BagGraphic)G("bag"); return g.rectTransform.TransformPoint(g.Place(slot-9)); }
  static void M(Vector2 p,bool L,bool R){ var s=new MouseState{position=p}; if(L) s=s.WithButton(MouseButton.Left); if(R) s=s.WithButton(MouseButton.Right); InputSystem.QueueStateEvent(ms,s); }
  static bool Drag(int a,int b,bool right){ switch(sub++){ case 0: M(P(a),false,false); return false; case 3: M(P(a),!right,right); return false; case 6: M(Vector2.Lerp(P(a),P(b),.5f),!right,right); return false; case 9: M(P(b),!right,right); return false; case 12: M(P(b),false,false); return false; case 16: sub=0; return true; } return false; }
  static string All()=>string.Join(" ",Enumerable.Range(0,BlockTool.Slots).Where(i=>t.ItemIn(i)>=0).Select(i=>$"{i}:{BlockTool.ItemNames[t.ItemIn(i)]}x{t.CountIn(i)}"));
  static void Shot(string n){ var rt=new RenderTexture(1920,1080,24); foreach(var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None)){ c.renderMode=RenderMode.ScreenSpaceCamera; c.worldCamera=Camera.main; c.planeDistance=Camera.main.nearClipPlane+.02f; } Canvas.ForceUpdateCanvases(); Camera.main.targetTexture=rt; Camera.main.Render(); RenderTexture.active=rt; var x=new Texture2D(1920,1080,TextureFormat.RGB24,false); x.ReadPixels(new Rect(0,0,1920,1080),0,0); System.IO.File.WriteAllBytes($"Shots/{n}.png",x.EncodeToPNG()); }
  static void Tick(){ if(!EditorApplication.isPlaying||Time.frameCount==last||GameObject.Find("Wick")==null) return; last=Time.frameCount; try{ Step(); }catch(Exception e){ Debug.Log("BG EXC "+e.ToString().Replace("\n"," | ")); EditorApplication.Exit(9);} }
  static void Step(){
    if(ms==null){ Time.captureDeltaTime=1f/60; Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; ms=InputSystem.AddDevice<Mouse>(); ms.MakeCurrent(); kb=InputSystem.AddDevice<Keyboard>(); kb.MakeCurrent(); t=UnityEngine.Object.FindAnyObjectByType<BlockTool>(); h=UnityEngine.Object.FindAnyObjectByType<Hotbar>(); return; }
    if(Time.time<11) return;
    switch(step){
      case 0: Say(All()=="0:Mossx20 1:Trunkx10 2:Wildflowerx5","a new bag: "+All()); t.OpenBag(true); step++; t0=Time.time; break;
      case 1: if(Time.time-t0>.5f) step++; break;
      case 2: if(Drag(0,15,false)){ Say(t.ItemIn(0)<0&&t.CountIn(15)==20,"hotbar to bag: "+All()); step++; } break;
      case 3: if(Drag(15,20,true)){ Say(t.CountIn(15)==10&&t.CountIn(20)==10,"right drag takes half: "+All()); step++; } break;
      case 4: if(Drag(20,15,false)){ Say(t.CountIn(15)==20&&t.ItemIn(20)<0,"and together again: "+All()); step++; } break;
      case 5: if(Drag(15,1,false)){ Say(t.CountIn(1)==20&&t.CountIn(15)==10&&t.ItemIn(1)==0,"two different things change places: "+All()); step++; } break;
      case 6: if(Drag(1,30,true)){ Say(t.CountIn(1)==10&&t.CountIn(30)==10,"half from the hotbar into the bag: "+All()); step++; } break;
      case 7: if(Drag(30,30,true)){ Say(t.CountIn(30)==5&&t.Count(0)==20,"a right click splits: "+All()); step++; } break;
      case 8: if(sub==8){ Shot("bag"); } if(sub==8){ foreach(var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None)) c.renderMode=RenderMode.ScreenSpaceOverlay; Camera.main.targetTexture=null; } if(Drag(1,-1,false)){ var d=UnityEngine.Object.FindAnyObjectByType<DroppedItems>(); Say(t.ItemIn(1)<0&&d.Lying==1&&t.Count(0)==10,"out of the bag it falls into the world: "+All()); step++; t0=Time.time; t.OpenBag(false); } break;
      case 9: if(Time.time-t0<14) return; { var d=UnityEngine.Object.FindAnyObjectByType<DroppedItems>(); var wc=t.GetComponent<WickController>(); var cc=wc.GetComponent<CharacterController>(); cc.enabled=false; wc.transform.position=d.transform.GetChild(0).position+Vector3.up*.2f; cc.enabled=true; step++; t0=Time.time; } break;
      case 10: if(Time.time-t0<1.2f) return; Say(t.Count(0)==20&&UnityEngine.Object.FindAnyObjectByType<DroppedItems>().Lying==0,"walking there picks it up: "+All()); { int room=t.Room(0); t.Collect(Block.Moss,room+7); } step++; t0=Time.time; break;
      case 11: if(Time.time-t0<.3f) return; Say(t.Room(0)==0&&UnityEngine.Object.FindAnyObjectByType<DroppedItems>().Lying==1,"with a full bag the rest lies in the world"); Debug.Log("BG done fails "+fails); SessionState.SetBool("bg",false); EditorApplication.Exit(fails); break;
    } }
}
