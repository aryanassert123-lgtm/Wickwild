using System.Collections.Generic;
using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The camera's side of water: thick blue-green distance, light patterns and muffled sound below the surface,
    /// and spray and a soft roar near waterfalls.
    /// </summary>
    [DefaultExecutionOrder(100)] // after OrbitCamera has moved
    [RequireComponent(typeof(Camera), typeof(AudioListener))]
    public class WaterView : MonoBehaviour
    {
        [SerializeField] ParticleSystem spray;
        [SerializeField] Color deepColor = new Color(0.06f, 0.38f, 0.54f);
        [Tooltip("How far one can see under water, in blocks.")]
        [SerializeField] float sight = 17f;
        [SerializeField, Range(0f, 1f)] float volume = 0.35f;

        const float SprayRange = 26f, HearRange = 18f;
        static readonly int WaterId = Shader.PropertyToID("_WickWater");

        Camera lens;
        BlockWorld world;
        AudioSource roar, hum;
        AudioLowPassFilter muffle;
        readonly List<Vector3> near = new List<Vector3>();
        float nextSearch, nextSpray, nearest = float.MaxValue;
        bool under;
        Color dryFog;
        float dryStart, dryEnd;
        CameraClearFlags dryFlags;

        public bool IsUnder => under;

        void Awake()
        {
            lens = GetComponent<Camera>();
            world = FindAnyObjectByType<BlockWorld>();
            muffle = gameObject.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 650f;
            muffle.enabled = false;
            roar = Loop(FeelSounds.Loop("Waterfall", 3f, 0.30f));
            hum = Loop(FeelSounds.Loop("Under Water", 4f, 0.03f));
        }

        AudioSource Loop(AudioClip clip)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
            return source;
        }

        void OnDisable()
        {
            if (under) Surface();
        }

        void LateUpdate()
        {
            Vector3 eye = transform.position;
            float depth = world.WaterDepthAt(eye);
            if (depth > 0.02f && !under) Submerge();
            else if (depth <= 0.02f && under) Surface();
            if (under)
            {
                Shader.SetGlobalVector(WaterId, new Vector4(eye.y + depth, 1f, 0f, 0f));
                RenderSettings.fogColor = lens.backgroundColor = Color.Lerp(deepColor, new Color(deepColor.r * 0.4f, deepColor.g * 0.4f, deepColor.b * 0.55f), DayNight.Night);
            }

            FindFalls(eye);
            float dt = Time.deltaTime;
            float loud = Mathf.Clamp01(1f - nearest / HearRange);
            roar.volume = Mathf.MoveTowards(roar.volume, loud * loud * volume, dt * 0.8f);
            hum.volume = Mathf.MoveTowards(hum.volume, under ? volume : 0f, dt * 1.5f);
        }

        /// <summary>The camera is under water, where the mist belongs to the water.</summary>
        public static bool Under { get; private set; }

        void Submerge()
        {
            under = Under = true;
            dryFog = RenderSettings.fogColor;
            dryStart = RenderSettings.fogStartDistance;
            dryEnd = RenderSettings.fogEndDistance;
            dryFlags = lens.clearFlags;
            RenderSettings.fogStartDistance = -4f; // a little blue even right in front of the eyes
            RenderSettings.fogEndDistance = sight;
            lens.clearFlags = CameraClearFlags.SolidColor;
            muffle.enabled = true;
        }

        void Surface()
        {
            under = Under = false;
            RenderSettings.fogColor = dryFog;
            RenderSettings.fogStartDistance = dryStart;
            RenderSettings.fogEndDistance = dryEnd;
            lens.clearFlags = dryFlags;
            muffle.enabled = false;
            Shader.SetGlobalVector(WaterId, Vector4.zero);
        }

        void FindFalls(Vector3 eye)
        {
            if (Time.time >= nextSearch)
            {
                nextSearch = Time.time + 0.3f;
                near.Clear();
                nearest = float.MaxValue;
                foreach (Vector3 p in world.FallBases)
                {
                    float d = Vector3.Distance(p, eye);
                    nearest = Mathf.Min(nearest, d);
                    if (d < SprayRange) near.Add(p);
                }
            }
            if (near.Count == 0 || Time.time < nextSpray) return;
            nextSpray = Time.time + 0.05f;
            for (int i = 0; i < 2; i++)
            {
                Vector2 around = Random.insideUnitCircle;
                spray.Emit(new ParticleSystem.EmitParams
                {
                    position = near[Random.Range(0, near.Count)] + new Vector3(around.x * 0.6f, 0.1f, around.y * 0.6f),
                    velocity = new Vector3(around.x * 0.9f, Random.Range(0.6f, 1.5f), around.y * 0.9f),
                    startSize = Random.Range(0.1f, 0.24f),
                    startLifetime = Random.Range(0.5f, 0.9f),
                    startColor = new Color(0.9f, 1f, 0.98f),
                }, 1);
            }
        }
    }
}
