using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Wickwild
{
    /// <summary>Covers the picture, changes the scene behind it, and uncovers the new world once it is ready.</summary>
    public class Journey : MonoBehaviour
    {
        const float CloseTime = 0.75f, OpenTime = 0.9f, LongestWait = 8f;
        static readonly int CoverId = Shader.PropertyToID("_Cover");
        static Journey current;

        Material cover;

        public static bool Travelling => current != null;
        /// <summary>True until the new world starts to show. Arrival effects wait for it.</summary>
        public static bool Covered { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            current = null;
            Covered = false;
        }

        public static void Begin(string scenePath, Material look, WickController wick)
        {
            if (current != null) return;
            current = new GameObject("Journey").AddComponent<Journey>();
            DontDestroyOnLoad(current.gameObject);
            wick.GetComponent<WickFeel>().PlayWarp();
            current.StartCoroutine(current.Travel(scenePath, look));
        }

        IEnumerator Travel(string scenePath, Material look)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100; // over the hotbar
            var image = new GameObject("Cover", typeof(RectTransform)).AddComponent<RawImage>();
            image.transform.SetParent(transform, false);
            image.raycastTarget = false;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.sizeDelta = Vector2.zero;
            cover = new Material(look);
            image.material = cover;

            for (float t = 0f; t < CloseTime; t += Time.unscaledDeltaTime)
            {
                cover.SetFloat(CoverId, t / CloseTime);
                yield return null;
            }
            cover.SetFloat(CoverId, 1f);
            Covered = true;
            yield return null;

            AsyncOperation loading = Load(scenePath);
            if (loading != null)
            {
                while (!loading.isDone) yield return null;
                // Wait for firm ground, and let the first slow frames pass unseen.
                var wick = FindAnyObjectByType<WickController>();
                var world = FindAnyObjectByType<BlockWorld>();
                float until = Time.unscaledTime + LongestWait;
                for (int calm = 0; calm < 6 && Time.unscaledTime < until;)
                {
                    calm = world.ReadyAt(wick.transform.position) && Time.unscaledDeltaTime < 0.1f ? calm + 1 : 0;
                    yield return null;
                }
            }

            Covered = false;
            for (float t = 0f; t < OpenTime; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
            {
                cover.SetFloat(CoverId, 1f - t / OpenTime);
                yield return null;
            }
            Destroy(gameObject);
        }

        static AsyncOperation Load(string path)
        {
            #if UNITY_EDITOR
            // Works in the editor even when the scene is missing from the build list.
            return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            #else
            return SceneManager.LoadSceneAsync(path);
            #endif
        }

        void OnDestroy()
        {
            if (cover != null) Destroy(cover);
            if (current != this) return;
            current = null;
            Covered = false;
        }
    }
}
