using System; using UnityEngine;
[DefaultExecutionOrder(5000)] public class LateShot : MonoBehaviour { public static Action Pending; void LateUpdate(){ var p=Pending; Pending=null; p?.Invoke(); } }
