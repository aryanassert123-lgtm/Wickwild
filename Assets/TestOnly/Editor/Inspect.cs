using System.Diagnostics; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using Debug=UnityEngine.Debug;
public static class Inspect { public static void Run(){
 var p="Assets/Wickwild/Characters/Wayfarer/Wayfarer.fbx"; var g=AssetDatabase.LoadAssetAtPath<GameObject>(p);
 foreach(var r in g.GetComponentsInChildren<Renderer>(true)){ var m=r is SkinnedMeshRenderer s?s.sharedMesh:r.GetComponent<MeshFilter>().sharedMesh; Debug.Log($"INS {r.GetType().Name} {r.name} parent {r.transform.parent.name} verts {m.vertexCount} mats {string.Join(",",r.sharedMaterials.Select(x=>x?x.name:"null"))} bounds {r.bounds}"); }
 Debug.Log("INS clips "+string.Join(" ",((ModelImporter)AssetImporter.GetAtPath(p)).defaultClipAnimations.Select(c=>c.name+"["+c.firstFrame+"-"+c.lastFrame+"]")));
 Debug.Log("INS bones "+string.Join(" ",g.GetComponentsInChildren<Transform>(true).Select(t=>t.name)));
 EditorSceneManager.OpenScene("Assets/Wickwild/Scenes/FirstIsland.unity"); Physics.SyncTransforms();
 var mc=Object.FindAnyObjectByType<MeshCollider>(); var me=mc.sharedMesh; Debug.Log("INS collider tris "+me.triangles.Length/3+" verts "+me.vertexCount);
 var sw=Stopwatch.StartNew(); Physics.BakeMesh(me.GetInstanceID(),false); Debug.Log("INS bake ms "+sw.Elapsed.TotalMilliseconds);
 var cc=GameObject.Find("Wick").GetComponent<CharacterController>(); cc.stepOffset=1.05f; cc.Move(Vector3.down); sw.Restart(); for(int i=0;i<1000;i++) cc.Move(new Vector3(i%2==0?0.07f:-0.07f,-0.05f,0)); Debug.Log("INS 1000 moves ms "+sw.Elapsed.TotalMilliseconds);
 sw.Restart(); for(int i=0;i<1000;i++) Physics.SphereCast(cc.transform.position+Vector3.up*1.3f,0.25f,new Vector3(-0.6f,0.35f,-0.7f),out _,7.5f,~4); Debug.Log("INS 1000 camera casts ms "+sw.Elapsed.TotalMilliseconds);
 EditorApplication.Exit(0); } }
