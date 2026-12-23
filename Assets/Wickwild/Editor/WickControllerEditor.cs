using UnityEditor;
using UnityEngine;

namespace Wickwild.EditorTools
{
    /// <summary>Shows what the current size and jump numbers mean in blocks, right in the Inspector.</summary>
    [CustomEditor(typeof(WickController))]
    public class WickControllerEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var wick = (WickController)target;
            float jump = serializedObject.FindProperty("jumpHeight").floatValue;
            float step = serializedObject.FindProperty("stepHeight").floatValue;
            float height = serializedObject.FindProperty("playerHeight").floatValue;
            EditorGUILayout.HelpBox(
                $"Fits under a ceiling {Mathf.CeilToInt(height)} blocks high\n" +
                $"Walks up {step:F2} blocks, jumps up {Mathf.FloorToInt(jump - 0.05f)} full block(s)\n" +
                $"Jump lasts {wick.JumpTime:F2} s and carries {wick.WalkJumpDistance:F1} blocks walking, {wick.RunJumpDistance:F1} running\n" +
                $"Climbs walls up to {Mathf.FloorToInt(jump + serializedObject.FindProperty("grabReach").floatValue - 0.1f)} blocks\n" +
                $"Glides {wick.GlideRatio:F1} blocks forward for every block of height\n" +
                $"Swims by itself in water deeper than 1 block\n" +
                "F pours a spring in front of Wick, or scoops one up\n" +
                "Left mouse breaks, right mouse places, V changes the view",
                MessageType.Info);
        }
    }
}
