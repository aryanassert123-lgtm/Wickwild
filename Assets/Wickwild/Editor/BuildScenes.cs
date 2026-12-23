using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace Wickwild.EditorTools
{
    /// <summary>A built game can only travel to scenes in the build list, so both worlds are added when they are missing.</summary>
    static class BuildScenes
    {
        [InitializeOnLoadMethod]
        static void AddMissing()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool added = false;
            foreach (string path in new[] { WickwildSceneBuilder.ScenePath, WickwildSceneBuilder.WorldPath })
            {
                if (!File.Exists(path) || list.Exists(s => s.path == path)) continue;
                list.Add(new EditorBuildSettingsScene(path, true));
                added = true;
            }
            if (added) EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
