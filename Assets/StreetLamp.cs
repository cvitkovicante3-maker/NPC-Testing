using UnityEngine;

/// <summary>
/// Turns a street lamp on at night and off in the morning, following the time of the day/night cycle (cyclemanager).
/// Put it on the lamp object (or its prefab). It controls every Light in the lamp and its children,
/// and (optionally) makes the lamp glass glow.
/// </summary>
public class StreetLamp : MonoBehaviour
{
    [Header("When the lamp is on")]
    [Tooltip("On: the lamp turns on when the sun goes down and off when the sun rises. Off: it uses the clock times below.")]
    public bool followSun = true;
    [Tooltip("The lamp turns on when the sun is lower than this. 0 = exactly at the horizon, 0.08 = a little before sunset (dusk).")]
    [Range(-0.2f, 0.4f)] public float turnOnSunHeight = 0.03f;
    [Tooltip("The lamp turns off when the sun is higher than this. Keep it a bit above the turn-on value so the lamp doesn't flicker.")]
    [Range(-0.2f, 0.4f)] public float turnOffSunHeight = 0.08f;

    [Header("Clock times (only when Follow Sun is off)")]
    [Range(0f, 24f)] public float turnOnTime = 21f;
    [Range(0f, 24f)] public float turnOffTime = 7f;

    [Header("Look")]
    [Tooltip("How long the lamp takes to fade in or out, in real seconds.")]
    public float fadeSeconds = 2f;
    [Tooltip("Brightness of the lights when fully on. Leave at 0 to use the intensity the Light has in the Inspector.")]
    public float onIntensity = 0f;

    [Header("Glowing glass (optional)")]
    [Tooltip("Drag the lamp's glass / bulb object here to make it glow when on. Its material needs an Emission setting (Lit shader).")]
    public Renderer[] glowingParts;
    [ColorUsage(false, true)] public Color glowColor = new Color(1f, 0.82f, 0.5f) * 2f;

    [Header("Time source")]
    [Tooltip("Filled in automatically. Only drag the manager here if you have several.")]
    public cyclemanager clock;

    private Light[] lights;
    private float[] baseIntensity;
    private Material[] glowMaterials;
    private float amount;   // 0 = off, 1 = on

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        lights = GetComponentsInChildren<Light>(true);
        baseIntensity = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++)
            baseIntensity[i] = onIntensity > 0f ? onIntensity : lights[i].intensity;

        if (glowingParts != null)
        {
            var list = new System.Collections.Generic.List<Material>();
            foreach (Renderer r in glowingParts)
                if (r != null) list.AddRange(r.materials);   // per-lamp copies, so lamps don't affect each other
            glowMaterials = list.ToArray();
            foreach (Material m in glowMaterials) m.EnableKeyword("_EMISSION");
        }
    }

    private void Start()
    {
        if (clock == null) clock = FindFirstObjectByType<cyclemanager>();
        if (clock == null) Debug.LogWarning("StreetLamp: no cyclemanager found in the scene, so the lamp can't follow the time.", this);

        sunState = clock != null && clock.SunHeight < turnOffSunHeight;
        amount = ShouldBeOn() ? 1f : 0f;   // start in the right state
        Apply();
    }

    private void Update()
    {
        float target = ShouldBeOn() ? 1f : 0f;
        amount = fadeSeconds <= 0.01f ? target : Mathf.MoveTowards(amount, target, Time.deltaTime / fadeSeconds);
        Apply();
    }

    private bool sunState;   // remembered, so the lamp has a gap between turning on and off

    private bool ShouldBeOn()
    {
        if (clock == null) return false;

        if (followSun)
        {
            float h = clock.SunHeight;
            if (!sunState && h < turnOnSunHeight) sunState = true;
            else if (sunState && h > turnOffSunHeight) sunState = false;
            return sunState;
        }

        float t = clock.currentTime;
        // works across midnight: 21 -> 7 means "from 21:00 until 07:00"
        return turnOnTime <= turnOffTime ? (t >= turnOnTime && t < turnOffTime) : (t >= turnOnTime || t < turnOffTime);
    }

    private void Apply()
    {
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;
            lights[i].intensity = baseIntensity[i] * amount;
            lights[i].enabled = amount > 0.001f;
        }

        if (glowMaterials != null)
            foreach (Material m in glowMaterials)
                if (m != null) m.SetColor(EmissionColorId, glowColor * amount);
    }
}