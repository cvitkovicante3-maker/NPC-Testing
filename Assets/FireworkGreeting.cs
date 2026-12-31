using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Press G (or gamepad Y / Triangle) to launch a rocket that writes the NEXT line of your message.
/// Put this on an empty GameObject. No prefabs needed.
/// </summary>
public class FireworkGreeting : MonoBehaviour
{
    [Header("Message (one rocket per line, keep lines short)")]
    [SerializeField] private string[] lines = { "Sretna", "Nova godina", "2027 ♥" };
    [SerializeField] private bool loop = true;

    [Header("Placement, relative to the camera")]
    [SerializeField] private float distance = 55f;
    [SerializeField] private float height = 22f;
    [SerializeField] private float maxWidth = 50f;
    [SerializeField] private float textHeight = 7f;
    [SerializeField] private float rowSpacing = 6f;

    [Header("Font")]
    [Tooltip("Drag an imported .ttf here (e.g. Great Vibes). Empty = Georgia from your computer.")]
    [SerializeField] private Font font;
    [Tooltip("Pixels between dots. Lower = smoother letters, more particles.")]
    [Range(2, 5)][SerializeField] private int dotStep = 3;

    [Header("Timing (seconds)")]
    [SerializeField] private float riseTime = 1.3f;
    [SerializeField] private float holdTime = 4f;
    [SerializeField] private float cooldown = 0.5f;

    [Header("Fireworks around the text")]
    [SerializeField] private bool surroundingFireworks = true;
    [Tooltip("Average seconds between side fireworks.")]
    [SerializeField] private float surroundInterval = 0.5f;
    [Tooltip("Gap between the text area and the side fireworks. Raise if they touch the text.")]
    [SerializeField] private float surroundGap = 12f;

    [Header("Optional")]
    [SerializeField] private Material particleMaterial;   // leave empty for Built-in / URP
    [SerializeField] private AudioClip launchSound;
    [SerializeField] private AudioClip bangSound;

    private enum Kind { Letter, Glitter }

    private class Spark
    {
        public Kind kind;
        public Vector3 pos, vel, origin, target;
        public Color color;
        public float age, life, size;
        public float fadeAge = float.MaxValue;   // letters stay until this age
    }

    private class Rocket
    {
        public Vector3 start, end, right;
        public string text;
        public Color color;
        public float age;
        public bool completesSet;
    }

    private const float SpreadTime = 0.8f;
    private const float FadeTime = 1.8f;
    private const int LinesOnScreen = 4;

    private readonly List<Spark> sparks = new List<Spark>();
    private readonly List<Rocket> rockets = new List<Rocket>();
    private ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[2048];
    private ParticleSystem system;
    private AudioSource audioSource;
    private InputAction fireAction;
    private int nextLine;
    private Vector3 anchor, anchorForward;   // where the current set of lines is shown
    private float nextSurround;
    private float lastFire = -100f;

    private void Awake()
    {
        fireAction = new InputAction("Fire", InputActionType.Button);
        fireAction.AddBinding("<Keyboard>/g");
        fireAction.AddBinding("<Gamepad>/buttonNorth");

        if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman" }, FontSize);
        audioSource = gameObject.AddComponent<AudioSource>();
        if (bangSound == null) bangSound = CreateBangSound();
        CreateParticleSystem();
    }

    // A synthesized boom with crackles, used when no Bang Sound is assigned
    private static AudioClip CreateBangSound()
    {
        const int rate = 44100;
        var data = new float[rate * 2];
        var random = new System.Random(7);
        float low = 0f, crackle = 0f;

        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            low += (noise - low) * 0.06f;                                   // muffled noise

            float boom = low * 2.5f * Mathf.Exp(-4f * t)
                       + Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.5f * Mathf.Exp(-7f * t);

            if (t > 0.25f && random.NextDouble() < 0.0015 * Mathf.Exp(-2f * (t - 0.25f)))
                crackle = 0.6f;
            crackle *= 0.985f;

            data[i] = Mathf.Clamp(boom + noise * crackle * Mathf.Clamp01(2f - t), -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("FireworkBang", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void OnEnable() => fireAction.Enable();
    private void OnDisable() => fireAction.Disable();

    private void CreateParticleSystem()
    {
        var go = new GameObject("FireworkParticles");
        go.transform.SetParent(transform, false);
        system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 20000;
        main.startSpeed = 0f;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        Material mat = particleMaterial;
        if (mat == null)
        {
            mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = CreateDotTexture();
        }
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        system.Play();
    }

    private static Texture2D CreateDotTexture()
    {
        const int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < s; x++)
            for (int y = 0; y < s; y++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 31.5f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 2f)));
            }
        tex.Apply();
        return tex;
    }

    private void Update()
    {
        if (fireAction.WasPressedThisFrame()) Fire();

        float dt = Time.deltaTime;
        UpdateSurround();
        UpdateRockets(dt);
        UpdateSparks(dt);
    }

    private void Fire()
    {
        Camera cam = Camera.main;
        if (cam == null || lines.Length == 0 || Time.time - lastFire < cooldown) return;
        if (nextLine >= lines.Length)
        {
            if (!loop) return;
            nextLine = 0;
        }

        // Lines stack downwards in sets of four
        int row = nextLine % LinesOnScreen;
        if (row == 0) FadeLetters(0f);   // clear the previous set
        lastFire = Time.time;

        // All four lines share the position chosen for the first one
        if (row == 0 || anchorForward == Vector3.zero)
        {
            anchor = cam.transform.position;
            anchorForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        }
        Vector3 forward = anchorForward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 end = anchor + forward * distance + Vector3.up * (height - row * rowSpacing);
        Vector3 start = anchor + forward * distance + Vector3.down * 3f;

        rockets.Add(new Rocket
        {
            start = start,
            end = end,
            right = right,
            text = lines[nextLine],
            completesSet = row == LinesOnScreen - 1 || nextLine == lines.Length - 1,
            color = Color.HSVToRGB(Random.value, 0.65f, 1f)
        });
        nextLine++;
        if (launchSound != null) audioSource.PlayOneShot(launchSound);
    }

    // Ordinary fireworks left and right of the text, for as long as the text is in the sky
    private void UpdateSurround()
    {
        if (!surroundingFireworks || Time.time < nextSurround) return;
        bool showRunning = rockets.Exists(r => r.text != null) || sparks.Exists(s => s.kind == Kind.Letter);
        if (!showRunning) return;

        nextSurround = Time.time + surroundInterval * Random.Range(0.5f, 1.5f);

        Vector3 right = Vector3.Cross(Vector3.up, anchorForward);
        float side = Random.value < 0.5f ? -1f : 1f;
        float x = side * (maxWidth * 0.5f + surroundGap + Random.Range(0f, 14f));

        // Slightly behind the text; x is scaled so perspective doesn't pull them inwards
        float depth = distance + Random.Range(5f, 15f);
        Vector3 ground = anchor + anchorForward * depth + right * (x * depth / distance) + Vector3.down * 3f;
        Vector3 top = ground + Vector3.up * (3f + Random.Range(height - 3f * rowSpacing, height + 10f));

        rockets.Add(new Rocket
        {
            start = ground,
            end = top,
            right = right,
            color = Color.HSVToRGB(Random.value, 0.8f, 1f)
        });
    }

    private void UpdateRockets(float dt)
    {
        for (int i = rockets.Count - 1; i >= 0; i--)
        {
            Rocket r = rockets[i];
            r.age += dt;
            float t = Mathf.Clamp01(r.age / riseTime);
            Vector3 pos = Vector3.Lerp(r.start, r.end, 1f - (1f - t) * (1f - t));

            // Glowing trail
            AddGlitter(pos, Random.insideUnitSphere * 1.5f, new Color(1f, 0.75f, 0.3f), 0.5f, 0.5f);

            if (t < 1f) continue;
            Explode(r);
            rockets.RemoveAt(i);
        }
    }

    private void Explode(Rocket r)
    {
        if (bangSound != null) audioSource.PlayOneShot(bangSound, r.text != null ? 1f : 0.35f);

        for (int i = 0; i < 150; i++)
            AddGlitter(r.end, Random.onUnitSphere * Random.Range(8f, 16f), r.color, Random.Range(0.8f, 1.6f), 0.4f);

        if (r.text == null) return;   // an ordinary firework, no letters

        List<Vector2> dots = TextDots(r.text, out float width);
        float scale = Mathf.Min(textHeight / FontSize, maxWidth / Mathf.Max(1f, width));

        foreach (Vector2 p in dots)
        {
            float x = (p.x - width * 0.5f) * scale;
            float y = (p.y - FontSize * 0.35f) * scale;
            sparks.Add(new Spark
            {
                kind = Kind.Letter,
                pos = r.end,
                origin = r.end,
                target = r.end + r.right * x + Vector3.up * y,
                color = r.color,
                size = dotStep * scale * 1.4f,
                life = float.MaxValue
            });
        }

        // The last line of a set starts the countdown for all of them
        if (r.completesSet) FadeLetters(SpreadTime + holdTime);
    }

    // Makes every letter that is still waiting start fading after 'delay' seconds
    private void FadeLetters(float delay)
    {
        foreach (Spark s in sparks)
        {
            if (s.kind != Kind.Letter || s.fadeAge != float.MaxValue) continue;
            s.fadeAge = s.age + delay;
            s.life = s.fadeAge + FadeTime;
        }
    }

    private void AddGlitter(Vector3 pos, Vector3 vel, Color color, float life, float size)
    {
        sparks.Add(new Spark { kind = Kind.Glitter, pos = pos, vel = vel, color = color, life = life, size = size });
    }

    private void UpdateSparks(float dt)
    {
        if (buffer.Length < sparks.Count) buffer = new ParticleSystem.Particle[sparks.Count * 2];
        int count = 0;

        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark s = sparks[i];
            s.age += dt;
            if (s.age >= s.life) { sparks.RemoveAt(i); continue; }

            float alpha;
            if (s.kind == Kind.Glitter)
            {
                s.vel += Vector3.down * 6f * dt;
                s.vel *= Mathf.Exp(-1.5f * dt);
                s.pos += s.vel * dt;
                alpha = 1f - s.age / s.life;
            }
            else
            {
                float fading = s.age - s.fadeAge;
                if (fading <= 0f)
                {
                    float t = Mathf.Clamp01(s.age / SpreadTime);
                    s.pos = Vector3.Lerp(s.origin, s.target, 1f - Mathf.Pow(1f - t, 3f));
                    alpha = Random.Range(0.75f, 1f);                  // twinkle
                }
                else
                {
                    s.vel += (Vector3.down * 3f + Random.insideUnitSphere * 4f) * dt;
                    s.pos += s.vel * dt;
                    alpha = (1f - fading / FadeTime) * Random.Range(0.3f, 1f);
                }
            }

            Color c = s.color;
            c.a = alpha;
            buffer[count++] = new ParticleSystem.Particle
            {
                position = s.pos,
                startColor = c,
                startSize = s.size,
                startLifetime = 100f,
                remainingLifetime = 100f
            };
        }
        system.SetParticles(buffer, count);
    }

    // ---------------------------------------------------------------- Font to dots

    private const int FontSize = 96;

    // Draws the text with the font and returns dot positions in font pixels (y = 0 is the baseline)
    private List<Vector2> TextDots(string text, out float width)
    {
        font.RequestCharactersInTexture(text, FontSize);
        Texture source = font.material.mainTexture;
        int w = source.width, h = source.height;

        // The font texture can't be read directly, so copy it first
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(source, rt);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;
        var copy = new Texture2D(w, h, TextureFormat.ARGB32, false);
        copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        Color32[] pixels = copy.GetPixels32();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        Destroy(copy);

        var dots = new List<Vector2>();
        float pen = 0f;
        foreach (char ch in text)
        {
            if (!font.GetCharacterInfo(ch, out CharacterInfo info, FontSize)) continue;

            for (int y = info.minY; y < info.maxY; y += dotStep)
                for (int x = info.minX; x < info.maxX; x += dotStep)
                {
                    float u = (x - info.minX + 0.5f) / info.glyphWidth;
                    float v = (y - info.minY + 0.5f) / info.glyphHeight;
                    Vector2 uv = info.uvBottomLeft
                               + (info.uvBottomRight - info.uvBottomLeft) * u
                               + (info.uvTopLeft - info.uvBottomLeft) * v;
                    int px = Mathf.Clamp((int)(uv.x * w), 0, w - 1);
                    int py = Mathf.Clamp((int)(uv.y * h), 0, h - 1);
                    if (pixels[py * w + px].a > 100) dots.Add(new Vector2(pen + x, y));
                }
            pen += info.advance;
        }
        width = pen;
        return dots;
    }
}