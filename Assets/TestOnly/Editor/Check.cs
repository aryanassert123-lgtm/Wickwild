using System.IO; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.InputSystem; using UnityEngine.InputSystem.LowLevel;
[InitializeOnLoad] public static class Check {
  static int frame; static double t0; static int step; static Vector3 start; static Keyboard kb; static float maxY; static int gf, tf;
  static Check(){ if(SessionState.GetBool("chk",false)) EditorApplication.update += Tick; }
  public static void Run(){
    ShaderUtil.allowAsyncCompilation=false;
    Wickwild.EditorTools.WickwildSceneBuilder.Build();
    foreach(var n in new[]{"Toon World","Toon Water","Toon Sky"}){ var s=Shader.Find("Wickwild/"+n); foreach(var m in ShaderUtil.GetShaderMessages(s)) Debug.Log("CHK shader "+n+" "+m.severity+" "+m.message+" line "+m.line); }
    Traps();
    var w=GameObject.Find("Wick").transform.position; var c=Camera.main;
    Shot("follow");
    View(c,w+new Vector3(-26,24,-30),new Vector3(36,14,34)); Shot("wide");
    View(c,w+new Vector3(4,3.5f,-4),new Vector3(41,14,29)); Shot("lake");
    var f=GameObject.Find("Wick").transform; View(c,f.position+new Vector3(1.6f,1.5f,2.8f),f.position+Vector3.up*0.8f); Shot("wick");
    EditorSceneManager.OpenScene("Assets/Wickwild/Scenes/FirstIsland.unity");
    SessionState.SetBool("chk",true); EditorApplication.EnterPlaymode();
  }
  // Stand spots linked by: up at most 1 block, down any distance, 2 blocks of headroom.
  static void Traps(){
    var b=Object.FindAnyObjectByType<Wickwild.BlockWorld>(); bool S(int x,int y,int z){ var k=b.Get(x,y,z); return k!=Wickwild.Block.Air&&k!=Wickwild.Block.Water; }
    bool Wet(Vector3Int c)=>b.Get(c.x,c.y,c.z)==Wickwild.Block.Water; bool Spot(Vector3Int c)=>Wet(c)&&!S(c.x,c.y+1,c.z)||S(c.x,c.y-1,c.z)&&!S(c.x,c.y,c.z)&&!S(c.x,c.y+1,c.z);
    System.Collections.Generic.IEnumerable<Vector3Int> Out(Vector3Int c){ if(Wet(c)){ var a=c+Vector3Int.up; if(Wet(a)) yield return a; } foreach(var d in new[]{Vector3Int.right,Vector3Int.left,Vector3Int.forward,Vector3Int.back}){ var u=c+d+Vector3Int.up; if(Spot(u)&&!S(c.x,c.y+2,c.z)){ yield return u; continue; } var n=c+d; if(S(n.x,n.y,n.z)||S(n.x,n.y+1,n.z)) continue; while(n.y>0&&!S(n.x,n.y-1,n.z)) n.y--; if(n.y>0) yield return n; } }
    var start=Vector3Int.FloorToInt(b.SpawnPoint); var seen=new System.Collections.Generic.HashSet<Vector3Int>{start}; var q=new System.Collections.Generic.Queue<Vector3Int>(seen); var back=new System.Collections.Generic.Dictionary<Vector3Int,System.Collections.Generic.List<Vector3Int>>();
    while(q.Count>0){ var c=q.Dequeue(); foreach(var n in Out(c)){ if(!back.TryGetValue(n,out var l)) back[n]=l=new System.Collections.Generic.List<Vector3Int>(); l.Add(c); if(seen.Add(n)) q.Enqueue(n); } }
    var ok=new System.Collections.Generic.HashSet<Vector3Int>{start}; q.Enqueue(start); while(q.Count>0){ var c=q.Dequeue(); if(back.TryGetValue(c,out var l)) foreach(var n in l) if(ok.Add(n)) q.Enqueue(n); }
    seen.ExceptWith(ok); Debug.Log("CHK trapped off the small lower island: "+System.Linq.Enumerable.Count(seen,v=>Vector2.Distance(new Vector2(v.x,v.z),new Vector2(64,14))>9)); Debug.Log("CHK reachable "+(seen.Count+ok.Count)+" trapped "+seen.Count+" "+string.Join(" ",System.Linq.Enumerable.Take(seen,25)));
  }
  static void View(Camera c,Vector3 p,Vector3 at){ c.transform.position=p; c.transform.LookAt(at); }
  static void Shot(string n){ var c=Camera.main; var rt=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB); c.targetTexture=rt; c.Render(); c.Render(); RenderTexture.active=rt; var t=new Texture2D(1280,720,TextureFormat.RGB24,false); t.ReadPixels(new Rect(0,0,1280,720),0,0); t.Apply(); c.targetTexture=null; RenderTexture.active=null; File.WriteAllBytes("Shots/"+n+".png",t.EncodeToPNG()); }
  static void Close(string n,Vector3 off){ var c=Camera.main; var p=c.transform.position; var q=c.transform.rotation; var w=GameObject.Find("Wick").transform; View(c,w.position+w.TransformDirection(off),w.position+Vector3.up*0.85f); Shot(n); c.transform.SetPositionAndRotation(p,q); }
  static bool air;
  static void Keys(params Key[] k){ InputSystem.QueueStateEvent(kb,new KeyboardState(k)); }
  static void Tick(){
    if(!EditorApplication.isPlaying) return;
    var w=GameObject.Find("Wick"); if(w==null) return; var p=w.transform.position; float t=Time.time;
    if(step==1&&t>0.7f){ tf++; if(w.GetComponent<CharacterController>().isGrounded) gf++; } if(step==0){ ShaderUtil.allowAsyncCompilation=false; Application.runInBackground=true; InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus; InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView; kb=InputSystem.AddDevice<Keyboard>(); step=1; }
    else if(step==1&&t>1.5f){ start=p; Debug.Log("CHK idle grounded frames "+gf+"/"+tf); Close("p_idle",new Vector3(0.9f,1.3f,2.6f)); Keys(Key.W); step=2; t0=t; }
    else if(step==2&&t>t0+1){ Shot("walking"); Close("p_walk",new Vector3(2.7f,1.0f,0.6f)); Debug.Log("CHK walked "+(p-start)+" dist "+Vector3.Distance(p,start)); Keys(Key.W,Key.LeftShift); start=p; step=3; t0=t; }
    else if(step==3&&t>t0+1){ Close("p_run",new Vector3(2.5f,1.1f,1.3f)); Debug.Log("CHK ran "+Vector3.Distance(p,start)); Keys(); step=4; t0=t; }
    else if(step==4&&t>t0+1){ start=p; maxY=p.y; Keys(Key.Space); step=5; t0=t; }
    else if(step==5){ maxY=Mathf.Max(maxY,p.y); if(!air&&t>t0+0.3f){ air=true; Keys(); Close("p_jump",new Vector3(1.5f,1.0f,2.5f)); } if(t>t0+1.5f){ Debug.Log("CHK jump rise "+(maxY-start.y)+" landed "+w.GetComponent<CharacterController>().isGrounded); Keys(); var cc=w.GetComponent<CharacterController>(); cc.enabled=false; w.transform.position=new Vector3(-10,0,-10); cc.enabled=true; step=6; t0=t; } }
    else if(step==6&&t>t0+3){ Debug.Log("CHK after falling off: "+p); Keys(Key.W); step=7; t0=t; } else if(step==7&&t>t0+1){ start=p; Keys(Key.R); step=8; t0=t; } else if(step==8&&t>t0+0.5f){ Debug.Log("CHK R key from "+start+" to "+p); SessionState.SetBool("chk",false); Debug.Log("CHK done"); EditorApplication.Exit(0); }
  }
}
