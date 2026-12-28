using UnityEngine;

namespace Wickwild
{
    /// <summary>
    /// The clock of the world. Moves the sun and the moon, and colours the sky, the light, the shadows and the mist.
    /// Late morning looks exactly the way the scene was made; every other hour is a change from that.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class DayNight : MonoBehaviour
    {
        [SerializeField] Light sun;
        [Tooltip("The hour of the day. Can be moved while playing.")]
        [SerializeField, Range(0f, 24f)] float hour = 8f;
        [Tooltip("Real minutes from sunrise to sunset.")]
        [SerializeField, Range(0.5f, 60f)] float dayMinutes = 13f;
        [Tooltip("Real minutes from sunset to sunrise.")]
        [SerializeField, Range(0.5f, 60f)] float nightMinutes = 7f;

        const float Sunrise = 6f, Sunset = 18f;
        const float Tilt = 39.2f;      // how far the path of the sun leans over
        const float LowestLight = 0.25f; // shadows never get longer than about four times the height
        [Tooltip("The shadows turn in steps of this many degrees. The sky itself always moves smoothly.")]
        [SerializeField, Range(0f, 0.5f)] float shadowStep = 0.1f;
        const int MoonDays = 8;

        static readonly int NightId = Shader.PropertyToID("_WickNight"), SunId = Shader.PropertyToID("_SunDir"), AxisId = Shader.PropertyToID("_SkyAxis"),
            GlowId = Shader.PropertyToID("_Glow"), MoonId = Shader.PropertyToID("_Moon"),
            TopId = Shader.PropertyToID("_TopColor"), MidId = Shader.PropertyToID("_MidColor"), HorizonId = Shader.PropertyToID("_HorizonColor"),
            BelowId = Shader.PropertyToID("_BelowColor"), CloudId = Shader.PropertyToID("_CloudColor"), CloudShadeId = Shader.PropertyToID("_CloudShade"),
            LightTintId = Shader.PropertyToID("_LightTint"), ShadowTintId = Shader.PropertyToID("_ShadowTint");

        /// <summary>How the world looks at one hour. Light and Shade are linear; Shade multiplies the colour of the shadows.</summary>
        struct Look
        {
            public float Hour;
            public Color Light, Shade, Top, Mid, Horizon, Below, Cloud, CloudShade, Fog;
            public float Glow, Night;
        }

        /// <summary>The time that goes on while Wick travels between worlds: days, with the hour as a fraction. Below zero before it is known.</summary>
        static double days = -1.0;
        /// <summary>0 by day, 1 at night.</summary>
        public static float Night { get; private set; }
        public static bool Known => days >= 0.0;
        public static double Days => days;

        public float Hour => hour;
        public int Day => (int)days;

        Look[] looks;
        Material sky, madeSky;
        Color dayFog, dayColor;
        float dayIntensity, shownHour;
        Quaternion dayTurn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            days = -1.0;
            Night = 0f;
        }

        static Color Rgb(float r, float g, float b, float strength = 1f)
        {
            Color c = new Color(r, g, b).linear * strength;
            c.a = 1f;
            return c;
        }

        void OnEnable()
        {
            if (sun == null) return;
            dayColor = sun.color;
            dayIntensity = sun.intensity;
            dayTurn = sun.transform.rotation;
            dayFog = RenderSettings.fogColor;
            madeSky = RenderSettings.skybox;
            sky = new Material(madeSky) { hideFlags = HideFlags.HideAndDontSave };
            RenderSettings.skybox = sky;
            MakeLooks();
        }

        void Start()
        {
            if (sun == null) return;
            // Coming through the portal keeps the time; a saved world continues where it was.
            var world = FindAnyObjectByType<BlockWorld>();
            if (!Known) days = world != null && world.SavedDays >= 0.0 ? world.SavedDays : hour / 24.0;
            shownHour = hour = (float)(days % 1.0 * 24.0);
            Show();
        }

        void OnDisable()
        {
            if (sun == null || sky == null) return;
            sun.color = dayColor;
            sun.intensity = dayIntensity;
            sun.transform.rotation = dayTurn;
            if (!WaterView.Under) RenderSettings.fogColor = dayFog;
            RenderSettings.skybox = madeSky;
            Shader.SetGlobalVector(NightId, Vector4.zero);
            Night = 0f;
            Destroy(sky);
        }

        /// <summary>Jumps to an hour of the present day.</summary>
        public void Pass(float hours)
        {
            days += hours / 24.0;
            shownHour = hour = (float)(days % 1.0 * 24.0);
            Show();
        }

        public void SetHour(float h)
        {
            days = System.Math.Floor(System.Math.Max(0.0, days)) + Mathf.Repeat(h, 24f) / 24.0;
            shownHour = hour = Mathf.Repeat(h, 24f);
            Show();
        }

        void Update()
        {
            if (sun == null) return;
            if (!Mathf.Approximately(hour, shownHour)) SetHour(hour); // moved by hand in the inspector
            bool isDay = hour >= Sunrise && hour < Sunset;
            days += Time.deltaTime / 60.0 * 0.5 / (isDay ? dayMinutes : nightMinutes);
            shownHour = hour = (float)(days % 1.0 * 24.0);
            Show();
        }

        // ---------------------------------------------------------------- the looks

        void MakeLooks()
        {
            var day = new Look
            {
                Light = dayColor.linear * dayIntensity, Shade = Color.white, Fog = dayFog,
                Top = sky.GetColor(TopId), Mid = sky.GetColor(MidId), Horizon = sky.GetColor(HorizonId), Below = sky.GetColor(BelowId),
                Cloud = sky.GetColor(CloudId), CloudShade = sky.GetColor(CloudShadeId),
            };
            var gold = new Look
            {
                Light = Rgb(1f, 0.83f, 0.62f, 1.22f), Shade = new Color(0.90f, 0.74f, 0.82f), Fog = new Color(0.93f, 0.68f, 0.68f),
                Top = new Color(0.31f, 0.34f, 0.68f), Mid = new Color(0.78f, 0.58f, 0.76f), Horizon = new Color(1f, 0.66f, 0.46f), Below = new Color(0.62f, 0.45f, 0.68f),
                Cloud = new Color(1f, 0.82f, 0.70f), CloudShade = new Color(0.84f, 0.58f, 0.72f), Glow = 0.7f, Night = 0.05f,
            };
            var edge = new Look
            {
                Shade = new Color(0.46f, 0.36f, 0.58f), Fog = new Color(0.55f, 0.40f, 0.62f),
                Top = new Color(0.17f, 0.18f, 0.45f), Mid = new Color(0.45f, 0.32f, 0.60f), Horizon = new Color(0.95f, 0.48f, 0.44f), Below = new Color(0.36f, 0.27f, 0.52f),
                Cloud = new Color(0.86f, 0.52f, 0.60f), CloudShade = new Color(0.46f, 0.32f, 0.57f), Glow = 1f, Night = 0.5f,
            };
            // While the sun and the moon change places, light and shadow have the same colour, so nobody sees it.
            Material blocks = FindBlocks();
            Color light = blocks.GetColor(LightTintId).linear, shade = blocks.GetColor(ShadowTintId).linear;
            edge.Light = new Color(shade.r * edge.Shade.r / light.r, shade.g * edge.Shade.g / light.g, shade.b * edge.Shade.b / light.b);
            var night = new Look
            {
                Light = Rgb(0.46f, 0.60f, 0.94f, 0.44f), Shade = new Color(0.26f, 0.28f, 0.35f), Fog = new Color(0.17f, 0.18f, 0.37f),
                Top = new Color(0.05f, 0.06f, 0.19f), Mid = new Color(0.11f, 0.13f, 0.33f), Horizon = new Color(0.23f, 0.23f, 0.47f), Below = new Color(0.09f, 0.09f, 0.25f),
                Cloud = new Color(0.27f, 0.29f, 0.52f), CloudShade = new Color(0.17f, 0.17f, 0.37f), Night = 1f,
            };
            looks = new[] { At(night, 0f), At(night, 4.6f), At(edge, Sunrise), At(gold, 6.9f), At(day, 8.6f), At(day, 15.4f), At(gold, 17.1f), At(edge, Sunset), At(night, 19.4f), At(night, 24f) };
        }

        static Look At(Look look, float h)
        {
            look.Hour = h;
            return look;
        }

        static Material FindBlocks()
        {
            var world = FindAnyObjectByType<BlockWorld>();
            return world.BlockMaterial;
        }

        // ---------------------------------------------------------------- showing it

        void Show()
        {
            int i = 1;
            while (i < looks.Length - 1 && hour > looks[i].Hour) i++;
            Look a = looks[i - 1], b = looks[i];
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.Hour, b.Hour, hour));

            Night = Mathf.Lerp(a.Night, b.Night, k);
            Color shade = Color.Lerp(a.Shade, b.Shade, k);
            // What is taken away, so that zero (nothing set) means day.
            Shader.SetGlobalVector(NightId, new Vector4(1f - shade.r, 1f - shade.g, 1f - shade.b, Night));

            // The path of the sun, and of the moon on the other side.
            float angle = (hour - Sunrise) * 15f, lean = Tilt * Mathf.Deg2Rad;
            float still = shadowStep > 0f ? Mathf.Round(angle / shadowStep) * shadowStep : angle;
            Vector3 noon = new Vector3(0f, Mathf.Cos(lean), Mathf.Sin(lean));
            Vector3 PathAt(float degrees) => Vector3.right * Mathf.Cos(degrees * Mathf.Deg2Rad) + noon * Mathf.Sin(degrees * Mathf.Deg2Rad);
            Vector3 toSun = PathAt(angle), toLight = PathAt(still);
            bool up = hour >= Sunrise && hour < Sunset;
            Vector3 from = up ? toLight : -toLight;
            from.y = Mathf.Max(from.y, LowestLight);
            sun.transform.rotation = Quaternion.LookRotation(-from.normalized);
            Color light = Color.Lerp(a.Light, b.Light, k);
            float strength = Mathf.Max(light.maxColorComponent, 0.0001f);
            Color tone = light / strength;
            tone.a = 1f;
            sun.color = tone.gamma;
            sun.intensity = strength;

            if (!WaterView.Under) RenderSettings.fogColor = Color.Lerp(a.Fog, b.Fog, k);
            sky.SetColor(TopId, Color.Lerp(a.Top, b.Top, k));
            sky.SetColor(MidId, Color.Lerp(a.Mid, b.Mid, k));
            sky.SetColor(HorizonId, Color.Lerp(a.Horizon, b.Horizon, k));
            sky.SetColor(BelowId, Color.Lerp(a.Below, b.Below, k));
            sky.SetColor(CloudId, Color.Lerp(a.Cloud, b.Cloud, k));
            sky.SetColor(CloudShadeId, Color.Lerp(a.CloudShade, b.CloudShade, k));
            sky.SetFloat(GlowId, Mathf.Lerp(a.Glow, b.Glow, k));
            sky.SetVector(SunId, new Vector4(toSun.x, toSun.y, toSun.z, 1f));
            sky.SetVector(AxisId, Vector3.Cross(Vector3.right, noon));
            // Changes at noon, when nobody can see the moon. The first night has a full moon.
            float phase = (Mathf.Floor((float)(days + MoonDays - 0.5)) % MoonDays) / MoonDays;
            sky.SetVector(MoonId, new Vector4(phase, 0f, 0f, 0f));
        }
    }
}
