using UnityEngine;

// Day / night cycle for URP or the built-in pipeline (no HDRP types needed).
public class cyclemanager : MonoBehaviour
{
    [Header("⏱️ Time Progression")]
    [Tooltip("Current time of day in 24-hour format.")]
    [Range(0f, 24f)] public float currentTime;

    [Tooltip("Game hours that pass per real second. 1 = one hour per second (a full day in 24 s). Try 0.01 - 0.05 for a calmer day.")]
    public float timeSpeed = 1f;

    [Space]
    [Header("🕒 Current Time Display")]
    public string currentTimeString;

    [Space]
    [Header("☀️ Sun Configuration")]
    public Light sunLight;
    [Tooltip("Lower = the sun climbs higher at noon (0 = straight overhead, 90 = stays on the horizon).")]
    [Range(0f, 90f)] public float sunLatitude = 15f;
    [Range(-180f, 180f)] public float sunLongitude = -90f;
    [Tooltip("Base intensity of the sun. For URP / built-in use about 1 - 2.")]
    public float sunIntensity = 1f;
    public AnimationCurve sunIntensityMultiplier = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    [Tooltip("Value x 10000 = temperature in Kelvin (0.55 = 5500 K).")]
    public AnimationCurve sunTemperatureCurve = AnimationCurve.Linear(0f, 0.55f, 1f, 0.55f);

    [Space]
    [Header("☀️ Sun Disc (the sun you see in the sky)")]
    [Tooltip("Draws a sun in the sky that can have a texture. To avoid two suns, set 'Sun' to None in your Skybox material (the one in Lighting > Environment).")]
    public bool showSunDisc = true;
    [Tooltip("Leave empty and a simple glowing sun is created. Or drag in an object from the scene (not from the Project window).")]
    public Transform sunModel;
    [Tooltip("How big the sun looks. 1 = its real size in the sky; 6 is easier to see.")]
    [Range(1f, 25f)] public float sunSize = 6f;
    public Color sunColor = new Color(1f, 0.93f, 0.7f);
    [Tooltip("Drag a sun picture (texture) here. A seamless, round-looking 'sun surface' or an equirectangular map works best. Leave empty for a plain coloured sun.")]
    public Texture sunTexture;
    [Tooltip("How fast the sun slowly turns, in degrees per second. 0 = still.")]
    [Range(0f, 30f)] public float sunSpin = 3f;

    [Space]
    [Header("🌙 Moon Configuration")]
    public Light moonLight;
    [Tooltip("Lower = the moon climbs higher at night.")]
    [Range(0f, 90f)] public float moonLatitude = 20f;
    [Range(-180f, 180f)] public float moonLongitude = 90f;
    [Tooltip("Base intensity of the moon. For URP / built-in use about 0.1 - 0.4.")]
    public float moonIntensity = 0.3f;
    public AnimationCurve moonIntensityMultiplier = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    public AnimationCurve moonTemperatureCurve = AnimationCurve.Linear(0f, 0.75f, 1f, 0.75f);

    [Space]
    [Header("🌕 Lunar Cycle Settings")]
    [Range(1, 30)] public int lunarDay = 1;
    [Tooltip("The moon looks smaller around new moon and biggest at full moon. Turn off to keep it the same size all the time.")]
    public bool moonSizeFollowsPhase = true;
    public float lunarCycleSpeed = 1f;
    [Tooltip("The moon you see in the sky. Leave empty and a simple glowing moon is created for you. Or drag in your own sphere / model (no collider needed).")]
    public Transform moonModel;
    [Tooltip("How big the moon looks in the sky. 1 = about the size of the real moon seen from Earth, ~2.5 times is easier to notice.")]
    [Range(0.5f, 8f)] public float moonSize = 3f;
    public Color moonColor = new Color(0.95f, 0.95f, 0.85f);
    [Tooltip("Drag a moon picture (texture) here. Best is an equirectangular moon map (a wide 2:1 image). Leave empty for a plain coloured moon.")]
    public Texture moonTexture;
    [Tooltip("Turns the moon around so a different side faces you (degrees).")]
    [Range(0f, 360f)] public float moonTurn = 0f;

    [Space]
    [Header("🔁 Status Flags (Read-Only)")]
    public bool isDay = true;
    public bool sunActive = true;
    public bool moonActive = true;

    [Header("Moon status (read-only, for troubleshooting)")]
    [SerializeField] private string moonStatus;

    [Header("Shadows")]
    public LightShadows shadowType = LightShadows.Soft;
    [Tooltip("How dark shadows are. 1 = fully dark, lower = softer shadows that let some light through.")]
    [Range(0f, 1f)] public float shadowStrength = 0.6f;

    [Header("Fill light (keeps shadows from going black)")]
    [Tooltip("Lights shadowed areas with an even ambient colour that follows the time of day.")]
    public bool controlAmbient = true;
    public Color dayAmbient = new Color(0.70f, 0.76f, 0.88f);
    public Color nightAmbient = new Color(0.12f, 0.14f, 0.24f);
    [Tooltip("Multiplier for the ambient light. Raise it if shadows are still too dark.")]
    [Range(0f, 3f)] public float ambientIntensity = 1.2f;

    [Header("Fill light (lights the sides the sun/moon don't reach)")]
    [Tooltip("A soft light that shines from the opposite side of the sun / moon, without shadows. This is what stops the far sides of objects from going black.")]
    public bool useFillLight = true;
    [Range(0f, 1.5f)] public float fillIntensityDay = 0.45f;
    [Range(0f, 1f)] public float fillIntensityNight = 0.08f;
    [Tooltip("How steeply the fill light points down (0 = sideways, 60 = mostly from above).")]
    [Range(0f, 80f)] public float fillAngle = 30f;

    void Start()
    {
        EnableTemperature(sunLight);
        EnableTemperature(moonLight);
        CreateFillLight();
        Refresh();
    }

    void Update()
    {
        currentTime += Time.deltaTime * timeSpeed;

        if (currentTime >= 24f)
        {
            currentTime -= 24f;
            lunarDay = (lunarDay % 30) + 1;
        }

        Refresh();
    }

    void OnValidate()
    {
        Refresh();
    }

    void Refresh()
    {
        UpdateTimeText();
        UpdateLight();
        CheckShadowStatus();
        UpdateMoonPhase();
        UpdateSunDisc();
        UpdateAmbient();
    }

    private Texture appliedSunTexture;
    private Color appliedSunColor;
    private float sunSpinAngle;

    // Puts a sun far away in the sky, in the direction the sunlight comes from, with an optional texture
    void UpdateSunDisc()
    {
        if (!Application.isPlaying) return;

        if (!showSunDisc)
        {
            if (sunModel != null) sunModel.gameObject.SetActive(false);
            return;
        }
        if (sunLight == null) return;

        if (sunModel != null && !sunModel.gameObject.scene.IsValid())
        {
            Debug.LogWarning("cyclemanager: 'Sun Model' points to a prefab in the Project window, not to an object in the scene. Ignoring it and creating a sun instead.", this);
            sunModel = null;
        }

        if (sunModel == null)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Sun (auto)";
            Destroy(sphere.GetComponent<Collider>());

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var r = sphere.GetComponent<Renderer>();
            r.material = new Material(shader) { color = sunColor };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            sunModel = sphere.transform;
            appliedSunTexture = null;
            appliedSunColor = Color.clear;
        }

        if (skyCamera == null) skyCamera = FindSkyCamera();
        if (skyCamera == null) return;

        Vector3 towardSun = -sunLight.transform.forward;   // the light shines FROM the sun
        bool show = sunActive && towardSun.y > -0.02f;
        if (sunModel.gameObject.activeSelf != show) sunModel.gameObject.SetActive(show);
        if (!show) return;

        float distance = Mathf.Clamp(skyCamera.farClipPlane * 0.85f, 50f, 850f);
        sunModel.position = skyCamera.transform.position + towardSun.normalized * distance;
        sunSpinAngle += sunSpin * Time.deltaTime;
        sunModel.rotation = Quaternion.LookRotation(sunModel.position - skyCamera.transform.position) * Quaternion.Euler(0f, sunSpinAngle, 0f);

        float diameter = 2f * distance * Mathf.Tan(0.265f * Mathf.Deg2Rad) * sunSize;   // the real sun is about 0.53 degrees wide
        Vector3 parentScale = sunModel.parent != null ? sunModel.parent.lossyScale : Vector3.one;
        sunModel.localScale = new Vector3(diameter / Mathf.Max(0.0001f, parentScale.x),
                                          diameter / Mathf.Max(0.0001f, parentScale.y),
                                          diameter / Mathf.Max(0.0001f, parentScale.z));

        // texture and colour, only when they change
        if (sunTexture != appliedSunTexture || sunColor != appliedSunColor)
        {
            var rend = sunModel.GetComponent<Renderer>();
            if (rend != null)
            {
                Material m = rend.material;
                m.mainTexture = sunTexture;
                m.color = sunTexture != null ? Color.white : sunColor;
            }
            appliedSunTexture = sunTexture;
            appliedSunColor = sunColor;
        }
    }

    private Light fillLight;
    private Vector3 lastAway = Vector3.forward;
    private float daylight;   // 0 = night, 1 = full day
    /// <summary>0 = night, 1 = full day (smooth through dusk and dawn). Used by SkyDecor.</summary>
    public float Daylight => daylight;

    /// <summary>How high the sun is: 0 = on the horizon (or below), 1 = straight overhead. Used by StreetLamp.</summary>
    public float SunHeight { get; private set; }

    /// <summary>0 = clear sky, 1 = heavy overcast. Set by SkyDecor; dims the sunlight a little when it is cloudy.</summary>
    [HideInInspector] public float weatherDim;

    void CreateFillLight()
    {
        if (!useFillLight || fillLight != null) return;
        var go = new GameObject("Fill Light (auto)");
        go.transform.SetParent(transform, false);
        fillLight = go.AddComponent<Light>();
        fillLight.type = LightType.Directional;
        fillLight.shadows = LightShadows.None;
    }

    // Soft light everywhere (also in shadow, also on the sides facing away from the sun).
    void UpdateAmbient()
    {
        // how high the sun is: 0 = at or below the horizon, 1 = straight overhead
        float height = sunLight != null ? Mathf.Clamp01(-sunLight.transform.forward.y) : (isDay ? 1f : 0f);
        daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.35f, height));
        SunHeight = sunLight != null ? -sunLight.transform.forward.y : (isDay ? 1f : -1f);   // negative = below the horizon

        if (controlAmbient)
        {
            // sky, horizon and ground each get their own tone, so sides and undersides are lit too
            Color baseColor = Color.Lerp(nightAmbient, dayAmbient, daylight) * ambientIntensity;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = baseColor;
            RenderSettings.ambientEquatorColor = baseColor * 0.85f;
            RenderSettings.ambientGroundColor = baseColor * 0.65f;
        }

        UpdateFillLight();
    }

    void UpdateFillLight()
    {
        if (fillLight == null)
        {
            if (useFillLight && Application.isPlaying) CreateFillLight();
            if (fillLight == null) return;
        }

        fillLight.enabled = useFillLight;
        if (!useFillLight) return;

        // shines from the side opposite the sun (by day) or the moon (by night)
        Light source = (daylight > 0.05f || moonLight == null) ? sunLight : moonLight;
        Vector3 away = source != null ? source.transform.forward : Vector3.forward;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = lastAway;   // sun straight overhead: keep the previous side
        away.Normalize();
        lastAway = away;

        // the sun's light travels along 'away', so the fill travels the opposite way
        Vector3 dir = (-away) * Mathf.Cos(fillAngle * Mathf.Deg2Rad) + Vector3.down * Mathf.Sin(fillAngle * Mathf.Deg2Rad);
        fillLight.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

        fillLight.intensity = Mathf.Lerp(fillIntensityNight, fillIntensityDay, daylight);
        fillLight.color = Color.Lerp(nightAmbient * 3f, dayAmbient, daylight);
    }

    // Light temperature only has an effect when this is switched on
    static void EnableTemperature(Light l)
    {
        if (l != null) l.useColorTemperature = true;
    }

    void UpdateTimeText()
    {
        int hours = Mathf.FloorToInt(currentTime);
        int minutes = Mathf.FloorToInt((currentTime - hours) * 60f);
        currentTimeString = hours.ToString("00") + ":" + minutes.ToString("00");
    }

    void UpdateLight()
    {
        float normalizedTime = currentTime / 24f;

        if (sunLight != null)
        {
            float sunRotation = normalizedTime * 360f;
            sunLight.transform.localRotation = Quaternion.Euler(sunLatitude - 90f, sunLongitude, 0f) * Quaternion.Euler(0f, sunRotation, 0f);
            sunLight.intensity = sunIntensityMultiplier.Evaluate(normalizedTime) * sunIntensity * (1f - weatherDim);
            sunLight.shadowStrength = shadowStrength;
            sunLight.useColorTemperature = true;
            sunLight.colorTemperature = Mathf.Clamp(sunTemperatureCurve.Evaluate(normalizedTime) * 10000f, 1500f, 20000f);
        }

        if (moonLight != null)
        {
            float moonRotation = (currentTime + 12f) / 24f * 360f;
            moonLight.transform.localRotation = Quaternion.Euler(moonLatitude - 90f, moonLongitude, 0f) * Quaternion.Euler(0f, moonRotation, 0f);
            float phaseMultiplier = Mathf.Sin(LunarPhase() * Mathf.PI);
            moonLight.intensity = moonIntensityMultiplier.Evaluate(normalizedTime) * moonIntensity * phaseMultiplier;
            moonLight.shadowStrength = shadowStrength;
            moonLight.useColorTemperature = true;
            moonLight.colorTemperature = Mathf.Clamp(moonTemperatureCurve.Evaluate(normalizedTime) * 10000f, 1500f, 20000f);
        }
    }

    void CheckShadowStatus()
    {
        float t = currentTime;
        isDay = t >= 6f && t <= 18f;

        if (sunLight != null)
        {
            sunLight.shadows = isDay ? shadowType : LightShadows.None;
            sunActive = t >= 5.7f && t <= 18.3f;
            sunLight.gameObject.SetActive(sunActive);
        }

        if (moonLight != null)
        {
            moonLight.shadows = !isDay ? shadowType : LightShadows.None;
            moonActive = !(t >= 6.3f && t <= 17.7f);
            moonLight.gameObject.SetActive(moonActive);
        }
    }

    private Camera skyCamera;
    private bool warnedNoCamera;

    // The camera that looks at the world: the one tagged MainCamera, or the one the follow camera script is on, or any enabled one
    public static Camera FindSkyCamera()
    {
        if (Camera.main != null) return Camera.main;
        var follow = FindFirstObjectByType<GTAFollowCamera>();
        if (follow != null && follow.GetComponent<Camera>() != null) return follow.GetComponent<Camera>();
        foreach (Camera c in Camera.allCameras) if (c.enabled && c.targetTexture == null) return c;
        return null;
    }
    private bool createdMoon;

    void CreateMoonIfMissing()
    {
        if (!Application.isPlaying) return;

        // A prefab ASSET dragged into the field (from the Project window) is not an object in the scene, so it can never be seen
        if (moonModel != null && !moonModel.gameObject.scene.IsValid())
        {
            Debug.LogWarning("cyclemanager: 'Moon Model' points to a prefab in the Project window, not to an object in the scene. Ignoring it and creating a moon instead.", this);
            moonModel = null;
        }
        if (moonModel != null) return;

        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "Moon (auto)";
        Destroy(sphere.GetComponent<Collider>());
        // not a child of this object: a scaled parent would change the moon's size

        // an unlit material, so the moon glows by itself and does not need light to be seen
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var renderer = sphere.GetComponent<Renderer>();
        renderer.material = new Material(shader) { color = moonColor };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        moonModel = sphere.transform;
        createdMoon = true;
        Debug.Log("cyclemanager: created the moon object 'Moon (auto)'. It shows at night.", this);
    }

    // 0 = start of the lunar month, 1 = end. Moves smoothly through the day, so nothing jumps at midnight.
    float LunarPhase()
    {
        return Mathf.Clamp01(((lunarDay - 1) + currentTime / 24f) / 30f);
    }

    private Texture appliedTexture;
    private Color appliedColor;

    // Puts the moon picture (and colour) on the moon's material whenever they change
    void ApplyMoonTexture()
    {
        if (moonModel == null) return;
        if (moonTexture == appliedTexture && moonColor == appliedColor) return;

        var renderer = moonModel.GetComponent<Renderer>();
        if (renderer == null) return;

        Material m = renderer.material;
        m.mainTexture = moonTexture;                          // empty = plain colour
        m.color = moonTexture != null ? Color.white : moonColor;   // white so the picture keeps its own colours

        appliedTexture = moonTexture;
        appliedColor = moonColor;
    }

    // Puts the moon far away in the sky in the direction the moon light comes from, and fades it with the lunar day
    void UpdateMoonPhase()
    {
        if (!Application.isPlaying) return;

        CreateMoonIfMissing();
        if (moonModel == null || moonLight == null) return;

        if (skyCamera == null) skyCamera = FindSkyCamera();
        if (skyCamera == null)
        {
            if (!warnedNoCamera) { warnedNoCamera = true; Debug.LogWarning("cyclemanager: no camera found, so the moon can't be placed in the sky.", this); }
            return;
        }

        Vector3 towardMoon = -moonLight.transform.forward;                 // the light shines FROM the moon
        bool aboveHorizon = towardMoon.y > -0.02f;
        bool show = moonActive && aboveHorizon;
        moonStatus = show ? "Visible. Look up (Up arrow) towards the moon." : (!moonActive ? "Hidden: daytime (the moon only shows about 18:00 - 06:00)" : "Hidden: moon is below the horizon");
        if (moonModel.gameObject.activeSelf != show) moonModel.gameObject.SetActive(show);
        if (!show) return;

        float distance = Mathf.Clamp(skyCamera.farClipPlane * 0.8f, 50f, 800f);
        moonModel.position = skyCamera.transform.position + towardMoon.normalized * distance;
        moonModel.rotation = Quaternion.LookRotation(moonModel.position - skyCamera.transform.position) * Quaternion.Euler(0f, moonTurn, 0f);
        ApplyMoonTexture();

        float phaseScale = moonSizeFollowsPhase ? Mathf.Max(Mathf.Sin(LunarPhase() * Mathf.PI), 0.25f) : 1f;   // smaller around new moon
        float diameter = 2f * distance * Mathf.Tan(1.25f * Mathf.Deg2Rad) * moonSize * phaseScale;
        Vector3 parentScale = moonModel.parent != null ? moonModel.parent.lossyScale : Vector3.one;
        moonModel.localScale = new Vector3(diameter / Mathf.Max(0.0001f, parentScale.x),
                                           diameter / Mathf.Max(0.0001f, parentScale.y),
                                           diameter / Mathf.Max(0.0001f, parentScale.z));
    }
}