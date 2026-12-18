using UnityEngine;

public class UnderwaterParticles : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private SubmarineController submarine;

    [Header("Планктон / морской снег (World Space)")]
    [SerializeField] private bool enablePlankton = true;
    [SerializeField] private int maxPlanktonParticles = 160;
    [SerializeField] private float planktonRadius = 14f;

    [Header("Пузырьки вокруг корпуса")]
    [SerializeField] private bool enableBubbles = true;
    [SerializeField] private Vector3 bubblesLocalOffset = new Vector3(0f, -1.2f, 2.2f);

    [Header("Лёгкие подводные лучи света (God Rays)")]
    [SerializeField] private bool enableGodRays = true;
    [SerializeField] private int godRayCount = 6;

    private ParticleSystem _planktonPs;
    private ParticleSystem _bubblesPs;
    private ParticleSystem.EmissionModule _bubblesEmission;
    private Transform _godRaysRoot;
    private Material _godRayMat;
    private Texture2D _softDotTex;
    private Texture2D _bubbleTex;
    private Texture2D _rayTex;

    private void Start()
    {
        if (submarine == null)
            submarine = GetComponent<SubmarineController>();

        _softDotTex = CreateRadialTexture(32, hollow: false);
        _bubbleTex = CreateRadialTexture(32, hollow: true);

        if (enablePlankton) CreatePlanktonSystem();
        if (enableBubbles) CreateBubblesSystem();
        if (enableGodRays) CreateGodRays();
    }

    private void Update()
    {
        GamePhase phase = GameFlowManager.Instance != null ? GameFlowManager.Instance.CurrentPhase : GamePhase.Menu;

        // Реакция пузырьков на тягу левого рычага
        if (_bubblesPs != null)
        {
            float throttle = submarine != null ? Mathf.Abs(submarine.CurrentThrottle) : 0f;
            float baseRate = phase == GamePhase.Atlantis ? 10f : 4f;
            _bubblesEmission.rateOverTime = baseRate + throttle * 26f;
        }

        // Оттенок планктона под каждую фазу
        if (_planktonPs != null)
        {
            var main = _planktonPs.main;
            Color targetColor = phase switch
            {
                GamePhase.Atlantis => new Color(0.35f, 1f, 0.92f, 0.55f),
                GamePhase.Abyss => new Color(0.35f, 0.45f, 0.60f, 0.22f),
                _ => new Color(0.65f, 0.90f, 1f, 0.40f)
            };
            main.startColor = targetColor;
        }

        // Мягкое покачивание God Rays и выключение в Бездне
        if (_godRaysRoot != null && _godRayMat != null)
        {
            bool showRays = phase != GamePhase.Abyss && phase != GamePhase.GameOver;
            float targetAlpha = showRays ? (phase == GamePhase.Atlantis ? 0.14f : 0.10f) : 0f;
            Color c = _godRayMat.color;
            c.a = Mathf.Lerp(c.a, targetAlpha, Time.deltaTime * 2f);
            _godRayMat.color = c;
            _godRaysRoot.gameObject.SetActive(c.a > 0.005f);

            if (_godRaysRoot.gameObject.activeSelf)
            {
                float sway = Mathf.Sin(Time.time * 0.45f) * 4f;
                _godRaysRoot.localRotation = Quaternion.Euler(14f, 0f, sway);
            }
        }
    }

    private void CreatePlanktonSystem()
    {
        var go = new GameObject("FX_Plankton");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, 5f);

        _planktonPs = go.AddComponent<ParticleSystem>();
        var main = _planktonPs.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxPlanktonParticles;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
        main.startColor = new Color(0.65f, 0.90f, 1f, 0.40f);
        main.prewarm = true;

        var emission = _planktonPs.emission;
        emission.rateOverTime = 28f;

        var shape = _planktonPs.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = planktonRadius;

        var noise = _planktonPs.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.35f;

        var col = _planktonPs.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) }
        );
        col.color = grad;

        ApplyParticleMaterial(go.GetComponent<ParticleSystemRenderer>(), _softDotTex);
    }

    private void CreateBubblesSystem()
    {
        var go = new GameObject("FX_Bubbles");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = bubblesLocalOffset;

        _bubblesPs = go.AddComponent<ParticleSystem>();
        var main = _bubblesPs.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 70;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.11f);
        main.gravityModifier = -0.18f; // Пузырьки мягко всплывают вверх
        main.startColor = new Color(0.75f, 0.95f, 1f, 0.65f);

        _bubblesEmission = _bubblesPs.emission;
        _bubblesEmission.rateOverTime = 6f;

        var shape = _bubblesPs.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.8f, 0.4f, 1.2f);

        var noise = _bubblesPs.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.8f;

        ApplyParticleMaterial(go.GetComponent<ParticleSystemRenderer>(), _bubbleTex);
    }

    private void CreateGodRays()
    {
        _godRaysRoot = new GameObject("FX_GodRays").transform;
        _godRaysRoot.SetParent(transform, false);
        _godRaysRoot.localPosition = new Vector3(0f, 12f, 18f);

        _rayTex = CreateGodRayTexture(64, 128);
        Shader shader = Shader.Find("Sprites/Default");
        _godRayMat = new Material(shader)
        {
            mainTexture = _rayTex,
            color = new Color(0.45f, 0.88f, 1f, 0.10f)
        };

        for (int i = 0; i < godRayCount; i++)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = $"GodRay_{i + 1}";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(_godRaysRoot, false);

            float spreadX = Mathf.Lerp(-16f, 16f, (float)i / Mathf.Max(1, godRayCount - 1));
            float spreadZ = (i % 2 == 0 ? 0f : 7f);
            quad.transform.localPosition = new Vector3(spreadX, 0f, spreadZ);
            quad.transform.localScale = new Vector3(3.2f + (i % 3) * 0.9f, 28f, 1f);
            quad.transform.localRotation = Quaternion.Euler(0f, (i % 2 == 0 ? 12f : -12f), 0f);

            var mr = quad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _godRayMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }

    private static void ApplyParticleMaterial(ParticleSystemRenderer renderer, Texture2D tex)
    {
        if (renderer == null) return;
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            var mat = new Material(shader) { mainTexture = tex };
            renderer.material = mat;
        }
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static Texture2D CreateRadialTexture(int size, bool hollow)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha;

                if (hollow)
                {
                    float ring = 1f - Mathf.Abs(dist - 0.72f) / 0.28f;
                    float fill = Mathf.Clamp01(1f - dist) * 0.22f;
                    alpha = Mathf.Clamp01(Mathf.Max(ring, fill)) * (dist <= 1f ? 1f : 0f);
                }
                else
                {
                    alpha = Mathf.Pow(Mathf.Clamp01(1f - dist), 2f);
                }

                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        return tex;
    }

    private static Texture2D CreateGodRayTexture(int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        for (int y = 0; y < h; y++)
        {
            float v = (float)y / (h - 1);
            float verticalFade = Mathf.Sin(v * Mathf.PI) * Mathf.Pow(v, 0.5f);
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / (w - 1);
                float horizFade = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2.2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, verticalFade * horizFade));
            }
        }

        tex.Apply();
        return tex;
    }

    private void OnDestroy()
    {
        if (_softDotTex != null) Destroy(_softDotTex);
        if (_bubbleTex != null) Destroy(_bubbleTex);
        if (_rayTex != null) Destroy(_rayTex);
        if (_godRayMat != null) Destroy(_godRayMat);
    }
}