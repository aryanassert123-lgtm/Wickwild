using UnityEditor; using UnityEngine; using Wickwild.EditorTools;
public static class BuildScenes { public static void Run(){ try{ ShaderUtil.allowAsyncCompilation=false; WickwildSceneBuilder.Build(); WickwildSceneBuilder.BuildWorld(); Debug.Log("BS done"); EditorApplication.Exit(0); }catch(System.Exception e){ Debug.Log("BS EXC "+e); EditorApplication.Exit(9);} } }
