using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Reflection;
using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.Rendering; using UnityEngine.Rendering.Universal; using Debug=UnityEngine.Debug;
public static class Bench {
  static Camera cam; static RenderTexture rt; static Texture2D px;
  static double Frame(){ var s=Stopwatch.StartNew(); cam.Render(); RenderTexture.active=rt; px.ReadPixels(new Rect(0,0,1,1),0,0); RenderTexture.active=null; return s.Elapsed.TotalMilliseconds; }
  static void Measure(string name){ for(int i=0;i<3;i++) Frame(); var l=new List<double>(); var s=Stopwatch.StartNew(); while(l.Count<8||(l.Count<30&&s.Elapsed.TotalSeconds<3)) l.Add(Frame()); l.Sort(); Debug.Log($"BENCH {name,-28} median {l[l.Count/2]:F1} ms  best {l[0]:F1}  n={l.Count}"); }
  public static void Run(){
    ShaderUtil.allowAsyncCompilation=false;
    if(Environment.GetCommandLineArgs().Contains("-rebuild")) Wickwild.EditorTools.WickwildSceneBuilder.Build();
    EditorSceneManager.OpenScene("Assets/Wickwild/Scenes/FirstIsland.unity");
    cam=Camera.main; rt=new RenderTexture(1920,1080,24); cam.targetTexture=rt; px=new Texture2D(1,1);
    var w=UnityEngine.Object.FindAnyObjectByType<Wickwild.BlockWorld>(); var sw=Stopwatch.StartNew(); w.Rebuild(); Debug.Log($"BENCH rebuild {sw.ElapsedMilliseconds} ms");
    int verts=UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f=>f.sharedMesh).Sum(f=>f.sharedMesh.vertexCount); Debug.Log("BENCH verts "+verts+" gpu "+SystemInfo.graphicsDeviceName);
    var rp=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline; var data=cam.GetUniversalAdditionalCameraData();
    Measure("current"); { var p0=cam.transform.position; var q0=cam.transform.rotation; var f=GameObject.Find("Wick").transform.position+Vector3.up*1.3f; for(int yaw=130;yaw<400;yaw+=90){ var q=Quaternion.Euler(20,yaw,0); cam.transform.SetPositionAndRotation(f+q*Vector3.back*7.5f,q); Measure("yaw "+yaw);} cam.transform.SetPositionAndRotation(p0,q0);}
    if(Environment.GetCommandLineArgs().Contains("-msaa")){ foreach(var a in new[]{2,4}){ rp.msaaSampleCount=a; rt.Release(); rt.antiAliasing=a; Measure("msaa "+a);} }
    if(Environment.GetCommandLineArgs().Contains("-scales")){ foreach(var k in new[]{0.75f}){ rp.renderScale=k; Measure("scale "+k);} var sn=RenderSettings.sun; sn.shadows=LightShadows.None; Measure("0.75 no shadows"); cam.cullingMask=0; Measure("0.75 sky only"); }
    if(Environment.GetCommandLineArgs().Contains("-variants")){
      var rd=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset"); var ao=rd.rendererFeatures[0];
      ao.SetActive(false); Measure("no SSAO"); ao.SetActive(true);
      data.renderPostProcessing=false; data.antialiasing=AntialiasingMode.None; Measure("no post/SMAA"); data.renderPostProcessing=true; data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
      var sun=RenderSettings.sun; sun.shadows=LightShadows.None; Measure("no sun shadows"); sun.shadows=LightShadows.Soft;
      int c=rp.shadowCascadeCount; rp.shadowCascadeCount=1; Measure("1 cascade"); rp.shadowCascadeCount=c;
      var ms=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).SelectMany(r=>r.sharedMaterials).Distinct().ToArray();
      foreach(var m in ms) m.SetShaderPassEnabled("SRPDefaultUnlit",false); Measure("no outline"); foreach(var m in ms) m.SetShaderPassEnabled("SRPDefaultUnlit",true);
      rp.renderScale=0.7f; Measure("70% resolution"); rp.renderScale=1;
      ao.SetActive(false); data.renderPostProcessing=false; data.antialiasing=AntialiasingMode.None; rp.shadowCascadeCount=1; Measure("no AO/post, 1 cascade"); rp.renderScale=0.7f; Measure("  same at 70%");
      cam.cullingMask=0; Measure("  sky only at 70%");
    }
    EditorApplication.Exit(0);
  }
}
