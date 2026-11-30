using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stars at night and drifting clouds by day. Everything is created by this script when you press Play,
/// no textures or models are needed. Put it on the same object as the cyclemanager (or any object in the scene).
/// </summary>
public class SkyDecor : MonoBehaviour
{
    [Header("Time source")]
    [Tooltip("Filled in automatically.")]
    public cyclemanager clock;

    [Header("Stars")]
    public bool showStars = true;
    [Range(100, 4000)] public int starCount = 1500;
    [Tooltip("How big the stars look. Raise it if they are hard to see.")]
    [Range(0.3f, 6f)] public float starSize = 1.6f;
    [Tooltip("How much of the sky shows stars: they fade in as it gets dark.")]
    [Range(0f, 1f)] public float starBrightness = 1f;
    [Tooltip("The star sky turns during the night.")]
    public bool starsRotate = true;
    [Tooltip("How fast the stars turn. 1 = a full turn per day (fast when days are short), 0.1 = ten times slower, 0 = they stand still.")]
    [Range(0f, 1f)] public float starRotationSpeed = 0.08f;
    public int starSeed = 12345;

    [Header("Clouds")]
    public bool showClouds = true;
    [Tooltip("Cloud amount when 'Weather Changes' is off. 0 = clear sky, 1 = overcast.")]
    [Range(0f, 1f)] public float cloudCoverage = 0.6f;
    [Range(0.1f, 1f)] public float cloudOpacity = 0.85f;
    [Range(5, 80)] public int cloudCount = 45;
    [Tooltip("Height of the clouds above the camera, in metres.")]
    public float cloudHeight = 160f;
    [Tooltip("Size of one cloud in metres (min, max).")]
    public Vector2 cloudSize = new Vector2(120f, 260f);
    [Tooltip("How far around you clouds are spread, in metres.")]
    public float cloudRadius = 700f;
    [Tooltip("Metres per second. Clouds are far away, so use 15 - 30 to see them move clearly.")]
    public float windSpeed = 20f;
    [Range(0f, 360f)] public float windDirection = 45f;
    [Header("Weather (changes between sunny and cloudy)")]
    public bool weatherChanges = true;
    [Tooltip("Cloud amount on a sunny spell.")]
    [Range(0f, 0.4f)] public float sunnyCoverage = 0.05f;
    [Tooltip("Cloud amount on a cloudy spell.")]
    [Range(0.5f, 1f)] public float cloudyCoverage = 1f;
    [Tooltip("How long one kind of weather lasts, in real seconds (min, max).")]
    public Vector2 weatherHoldSeconds = new Vector2(60f, 180f);
    [Tooltip("How long it takes to change from one weather to the next, in real seconds.")]
    public float weatherChangeSeconds = 40f;
    [Tooltip("How much the sunlight is dimmed when it is fully overcast (0 = not at all).")]
    [Range(0f, 0.8f)] public float overcastDimming = 0.4f;
    [Tooltip("Read-only: what the weather is doing now.")]
    [SerializeField] private string weatherNow;

    private float coverageNow;
    private float coverageTarget;
    private float weatherTimer;

    public Color dayCloudColor = Color.white;
    public Color duskCloudColor = new Color(1f, 0.62f, 0.42f);
    public Color nightCloudColor = new Color(0.16f, 0.18f, 0.27f);

    private Camera cam;
    private Transform starDome;
    private float starAngle;
    private float lastHours;
    private Material starMaterial;

    private class Cloud
    {
        public Transform t;
        public Material material;
        public float strength;   // 0..1, decides at which coverage this cloud appears
        public Vector3 offset;   // position relative to the camera, moves with the wind
    }
    private readonly List<Cloud> clouds = new List<Cloud>();
    private Transform cloudRoot;

    private void Start()
    {
        coverageNow = weatherChanges ? Mathf.Lerp(sunnyCoverage, cloudyCoverage, Random.value) : cloudCoverage;
        coverageTarget = coverageNow;
        weatherTimer = Random.Range(weatherHoldSeconds.x, weatherHoldSeconds.y);

        if (clock == null) clock = FindFirstObjectByType<cyclemanager>();
        if (showStars) BuildStars();
        if (showClouds) BuildClouds();
    }

    private void LateUpdate()
    {
        if (cam == null) cam = cyclemanager.FindSkyCamera();
        if (cam == null) return;

        float daylight = clock != null ? clock.Daylight : 1f;
        UpdateWeather();
        UpdateStars(daylight);
        UpdateClouds(daylight);
    }

    // ---------------- Weather ----------------

    private void UpdateWeather()
    {
        if (!weatherChanges)
        {
            coverageNow = Mathf.MoveTowards(coverageNow, cloudCoverage, Time.deltaTime * 0.5f);
        }
        else
        {
            weatherTimer -= Time.deltaTime;
            if (weatherTimer <= 0f)
            {
                // next spell: sunny, partly cloudy or cloudy
                float roll = Random.value;
                coverageTarget = roll < 0.4f ? sunnyCoverage
                               : roll < 0.7f ? Mathf.Lerp(sunnyCoverage, cloudyCoverage, 0.5f)
                               : cloudyCoverage;
                weatherTimer = Random.Range(weatherHoldSeconds.x, weatherHoldSeconds.y) + weatherChangeSeconds;
            }

            float rate = Mathf.Abs(cloudyCoverage - sunnyCoverage) / Mathf.Max(1f, weatherChangeSeconds);
            coverageNow = Mathf.MoveTowards(coverageNow, coverageTarget, rate * Time.deltaTime);
        }

        float cloudiness = Mathf.InverseLerp(0.2f, 0.9f, coverageNow);   // 0 = clear, 1 = overcast
        if (clock != null) clock.weatherDim = cloudiness * overcastDimming;

        weatherNow = coverageNow < 0.25f ? "Sunny" : coverageNow < 0.65f ? "Partly cloudy" : "Cloudy";
    }

    // ---------------- Stars ----------------

    private void BuildStars()
    {
        Camera c = cyclemanager.FindSkyCamera();
        float distance = c != null ? Mathf.Clamp(c.farClipPlane * 0.9f, 60f, 900f) : 500f;

        var verts = new List<Vector3>(starCount * 4);
        var cols = new List<Color>(starCount * 4);
        var tris = new List<int>(starCount * 6);
        var rng = new System.Random(starSeed);

        for (int i = 0; i < starCount; i++)
        {
            // random direction, evenly spread over the sphere
            float z = (float)(rng.NextDouble() * 2.0 - 1.0);
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float r = Mathf.Sqrt(1f - z * z);
            Vector3 dir = new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));

            Vector3 right = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Vector3 up = Vector3.Cross(right, dir);

            // mostly dim small stars, a few bright big ones
            float bright = Mathf.Pow((float)rng.NextDouble(), 2.5f);
            float angularSize = Mathf.Lerp(0.07f, 0.22f, bright) * Mathf.Deg2Rad;
            float half = distance * Mathf.Tan(angularSize * 0.5f) * starSize;

            float tint = (float)rng.NextDouble();   // a little colour: blue-white .. warm
            Color col = Color.Lerp(new Color(0.8f, 0.88f, 1f), new Color(1f, 0.93f, 0.8f), tint);
            col.a = Mathf.Lerp(0.35f, 1f, bright);

            Vector3 centre = dir * distance;
            int v = verts.Count;
            verts.Add(centre - right * half - up * half);
            verts.Add(centre + right * half - up * half);
            verts.Add(centre + right * half + up * half);
            verts.Add(centre - right * half + up * half);
            for (int k = 0; k < 4; k++) cols.Add(col);
            tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2 });
        }

        var mesh = new Mesh { name = "Stars" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetTriangles(tris, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * distance * 3f);

        var go = new GameObject("Stars (auto)");
        starDome = go.transform;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        starMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 1f, 1f, 0f) };
        starMaterial.renderQueue = 2900;   // after the sky, before the clouds
        mr.sharedMaterial = starMaterial;
    }

    private void UpdateStars(float daylight)
    {
        if (starDome == null) return;

        float night = Mathf.Clamp01(1f - daylight * 1.6f);   // stars fade out a little before the sun is fully up
        starMaterial.color = new Color(1f, 1f, 1f, night * starBrightness);
        starDome.gameObject.SetActive(night > 0.01f);

        starDome.position = cam.transform.position;
        // turn by the hours that have passed since the last frame, so nothing jumps when the clock passes midnight
        float hours = clock != null ? clock.currentTime : 0f;
        float passed = Mathf.Repeat(hours - lastHours + 12f, 24f) - 12f;
        lastHours = hours;
        if (starsRotate) starAngle += passed / 24f * 360f * starRotationSpeed;
        starDome.rotation = Quaternion.AngleAxis(starAngle, new Vector3(0.3f, 1f, 0.2f).normalized);
    }

    // ---------------- Clouds ----------------

    private Texture2D MakeCloudTexture(int seed)
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[size * size];
        float ox = seed * 17.3f, oy = seed * 9.1f;

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float nx = (x / (float)(size - 1)) * 2f - 1f;
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float falloff = Mathf.Clamp01(1f - r);
                falloff = falloff * falloff * (3f - 2f * falloff);

                float n = 0.5f * Mathf.PerlinNoise(ox + x * 0.035f, oy + y * 0.035f)
                        + 0.3f * Mathf.PerlinNoise(ox + x * 0.08f, oy + y * 0.08f)
                        + 0.2f * Mathf.PerlinNoise(ox + x * 0.18f, oy + y * 0.18f);
                float alpha = Mathf.Clamp01((n - 0.32f) * 2.2f) * falloff;

                px[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    private void BuildClouds()
    {
        cloudRoot = new GameObject("Clouds (auto)").transform;

        var textures = new[] { MakeCloudTexture(1), MakeCloudTexture(2), MakeCloudTexture(3), MakeCloudTexture(4) };
        Shader shader = Shader.Find("Sprites/Default");
        var rng = new System.Random(777);

        for (int i = 0; i < cloudCount; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Cloud";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(cloudRoot, false);

            float size = Mathf.Lerp(cloudSize.x, cloudSize.y, (float)rng.NextDouble());
            go.transform.localScale = new Vector3(size, size * Mathf.Lerp(0.6f, 1f, (float)rng.NextDouble()), 1f);
            go.transform.rotation = Quaternion.Euler(90f, (float)rng.NextDouble() * 360f, 0f);   // lying flat, seen from below

            var mr = go.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var mat = new Material(shader) { mainTexture = textures[i % textures.Length] };
            mr.sharedMaterial = mat;

            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float d = Mathf.Sqrt((float)rng.NextDouble()) * cloudRadius;
            clouds.Add(new Cloud
            {
                t = go.transform,
                material = mat,
                strength = (float)rng.NextDouble(),
                offset = new Vector3(Mathf.Cos(a) * d, cloudHeight + (float)(rng.NextDouble() * 40.0 - 20.0), Mathf.Sin(a) * d)
            });
        }
    }

    private void UpdateClouds(float daylight)
    {
        if (cloudRoot == null) return;

        // colour: white by day, orange around sunrise / sunset, dark blue at night
        float duskAmount = Mathf.Clamp01(1f - Mathf.Abs(daylight - 0.3f) / 0.3f);
        Color tint = Color.Lerp(nightCloudColor, dayCloudColor, Mathf.SmoothStep(0f, 1f, daylight));
        tint = Color.Lerp(tint, duskCloudColor, duskAmount * 0.7f);
        // overcast clouds are greyer
        tint = Color.Lerp(tint, tint * 0.65f, Mathf.InverseLerp(0.3f, 1f, coverageNow) * daylight);
        tint.a = 1f;
        float opacity = cloudOpacity * Mathf.Lerp(0.45f, 1f, daylight);

        Vector3 wind = Quaternion.Euler(0f, windDirection, 0f) * Vector3.forward * (windSpeed * Time.deltaTime);
        Vector3 camPos = cam.transform.position;

        foreach (Cloud c in clouds)
        {
            // drift with the wind; leaving on one side, re-entering on the other
            c.offset += wind;
            if (c.offset.x > cloudRadius) c.offset.x -= cloudRadius * 2f;
            if (c.offset.x < -cloudRadius) c.offset.x += cloudRadius * 2f;
            if (c.offset.z > cloudRadius) c.offset.z -= cloudRadius * 2f;
            if (c.offset.z < -cloudRadius) c.offset.z += cloudRadius * 2f;

            // the cloud layer travels with the camera (like a sky), and the clouds drift across it with the wind
            Vector3 world = new Vector3(camPos.x + c.offset.x, camPos.y + c.offset.y, camPos.z + c.offset.z);
            c.t.position = world;

            // coverage: with a low value only the clouds with a small "strength" are visible; they fade in and out
            float visible = Mathf.Clamp01((coverageNow - c.strength) * 6f + 0.5f);
            // soft fade near the edge of the cloud field so they never pop in or out
            float edge = Mathf.Clamp01((cloudRadius - Mathf.Max(Mathf.Abs(c.offset.x), Mathf.Abs(c.offset.z))) / (cloudRadius * 0.25f));

            Color col = tint;
            col.a = opacity * visible * edge;
            c.material.color = col;
            c.t.gameObject.SetActive(col.a > 0.01f);
        }
    }
}