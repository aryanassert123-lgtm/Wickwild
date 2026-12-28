using UnityEditor;
// The old tests are about other things: Wick does not tire or get hurt in them unless VITALS=1, and build mode is on unless BUILDMODE=0.
[InitializeOnLoad] public static class NoVitals {
  public static void Set(Wickwild.BlockTool t,int slot,int item,int count)=>typeof(Wickwild.BlockTool).GetMethod("Set",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(t,new object[]{slot,item,count});
  public static void Bar(Wickwild.BlockTool t,int item,int slot){ for(int i=0;i<Wickwild.BlockTool.Slots;i++) if(t.ItemIn(i)==item){ t.Move(i,slot,t.CountIn(i)); return; } }
  static Wickwild.BlockTool filled; static void Fill(){ if(!EditorApplication.isPlaying||filled!=null) return; filled=UnityEngine.Object.FindAnyObjectByType<Wickwild.BlockTool>(); if(filled!=null) for(int i=0;i<Wickwild.BlockTool.Slots;i++) Set(filled,i,i,20); }
  static Wickwild.BlockTool known;
  static NoVitals(){ if(System.Environment.GetEnvironmentVariable("STARTER")!="1") EditorApplication.update+=Fill; Wickwild.WickVitals.Tireless = System.Environment.GetEnvironmentVariable("VITALS")!="1"; if(System.Environment.GetEnvironmentVariable("BUILDMODE")!="0") EditorApplication.update+=()=>{ if(!EditorApplication.isPlaying||known!=null) return; known=UnityEngine.Object.FindAnyObjectByType<Wickwild.BlockTool>(); if(known!=null&&SessionState.GetBool("ff",false)) return; if(known!=null&&UnityEngine.Time.frameCount>2) known.Build(true); else known=null; }; }
}
