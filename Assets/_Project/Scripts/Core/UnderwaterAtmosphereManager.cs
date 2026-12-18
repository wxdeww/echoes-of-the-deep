using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class UnderwaterAtmosphereManager : MonoBehaviour
{
    public static UnderwaterAtmosphereManager Instance { get; private set; }

    [System.Serializable]
    public struct AtmosphereProfile
    {
        public Color fogColor;
        public float fogDensity;
        public Color ambientSky;
        public Color ambientEquator;
        public Color ambientGround;
        public Color sunColor;
        public float sunIntensity;
        public bool enableCaustics;
    }

    [Header("Ссылки из сцены 00_Core")]
    [SerializeField] private Light sunLight;
    [SerializeField] private Volume globalVolume;

    [Header("Анимация каустики (Light Cookie)")]
    [SerializeField] private bool useProceduralCaustics = true;
    [SerializeField] private Vector2 causticsScale = new Vector2(18f, 18f);
    [SerializeField] private Vector2 causticsScrollSpeed = new Vector2(0.45f, 0.28f);
    [SerializeField] private float transitionSpeed = 2.5f;

    [Header("Профили 4 фаз")]
    [SerializeField]
    private AtmosphereProfile stationProfile = new AtmosphereProfile
    {
        fogColor = new Color(0.03f, 0.14f, 0.20f),
        fogDensity = 0.025f,
        ambientSky = new Color(0.10f, 0.30f, 0.40f),
        ambientEquator = new Color(0.05f, 0.16f, 0.24f),
        ambientGround = new Color(0.02f, 0.06f, 0.10f),
        sunColor = new Color(0.45f, 0.82f, 0.95f),
        sunIntensity = 0.9f,
        enableCaustics = true
    };

    [SerializeField]
    private AtmosphereProfile diveProfile = new AtmosphereProfile
    {
        fogColor = new Color(0.02f, 0.11f, 0.19f),
        fogDensity = 0.042f,
        ambientSky = new Color(0.07f, 0.24f, 0.36f),
        ambientEquator = new Color(0.03f, 0.11f, 0.18f),
        ambientGround = new Color(0.01f, 0.04f, 0.08f),
        sunColor = new Color(0.32f, 0.72f, 0.90f),
        sunIntensity = 0.65f,
        enableCaustics = true
    };

    [SerializeField]
    private AtmosphereProfile atlantisProfile = new AtmosphereProfile
    {
        fogColor = new Color(0.02f, 0.17f, 0.22f),
        fogDensity = 0.022f,
        ambientSky = new Color(0.08f, 0.36f, 0.42f),
        ambientEquator = new Color(0.04f, 0.20f, 0.26f),
        ambientGround = new Color(0.02f, 0.08f, 0.12f),
        sunColor = new Color(0.38f, 0.92f, 0.88f),
        sunIntensity = 0.85f,
        enableCaustics = true
    };

    [SerializeField]
    private AtmosphereProfile abyssProfile = new AtmosphereProfile
    {
        fogColor = new Color(0.01f, 0.02f, 0.04f),
        fogDensity = 0.055f,
        ambientSky = new Color(0.02f, 0.04f, 0.07f),
        ambientEquator = new Color(0.01f, 0.02f, 0.04f),
        ambientGround = new Color(0.005f, 0.008f, 0.015f),
        sunColor = new Color(0.12f, 0.20f, 0.32f),
        sunIntensity = 0.18f,
        enableCaustics = false
    };

    private UniversalAdditionalLightData _urpLightData;
    private Texture2D _causticsTexture;
    private ChromaticAberration _chromatic;
    private AtmosphereProfile _current;
    private float _psionicAmount;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;

        if (sunLight == null)
            sunLight = FindFirstObjectByType<Light>();

        if (sunLight != null)
            _urpLightData = sunLight.GetComponent<UniversalAdditionalLightData>();

        if (globalVolume != null && globalVolume.profile != null)
            globalVolume.profile.TryGet(out _chromatic);

        if (useProceduralCaustics && sunLight != null)
        {
            _causticsTexture = GenerateSeamlessCausticsTexture(256);
            sunLight.cookie = _causticsTexture;
            if (_urpLightData != null)
                _urpLightData.lightCookieSize = causticsScale;
        }

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.ambientMode = AmbientMode.Trilight;

        _current = stationProfile;
        ApplyProfile(_current);
    }

    private void Update()
    {
        GamePhase phase = GameFlowManager.Instance != null ? GameFlowManager.Instance.CurrentPhase : GamePhase.Menu;
        AtmosphereProfile target = GetProfileForPhase(phase);

        float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);
        _current.fogColor = Color.Lerp(_current.fogColor, target.fogColor, t);
        _current.fogDensity = Mathf.Lerp(_current.fogDensity, target.fogDensity, t);
        _current.ambientSky = Color.Lerp(_current.ambientSky, target.ambientSky, t);
        _current.ambientEquator = Color.Lerp(_current.ambientEquator, target.ambientEquator, t);
        _current.ambientGround = Color.Lerp(_current.ambientGround, target.ambientGround, t);
        _current.sunColor = Color.Lerp(_current.sunColor, target.sunColor, t);
        _current.sunIntensity = Mathf.Lerp(_current.sunIntensity, target.sunIntensity, t);
        _current.enableCaustics = target.enableCaustics;

        ApplyProfile(_current);

        // Плавная анимация каустики на Directional Light
        if (_urpLightData != null && sunLight != null && sunLight.cookie != null)
        {
            _urpLightData.lightCookieOffset += causticsScrollSpeed * Time.deltaTime;
        }
    }

    /// <summary>Вызывается в Фазе 4 при псионической атаке или коллапсе (0..1 -> кроваво-красная вода)</summary>
    public void SetPsionicCollapse(float amount)
    {
        _psionicAmount = Mathf.Clamp01(amount);
        if (_chromatic != null)
            _chromatic.intensity.value = Mathf.Lerp(0f, 0.85f, _psionicAmount);
    }

    private void ApplyProfile(AtmosphereProfile p)
    {
        Color bloodRed = new Color(0.28f, 0.02f, 0.02f);
        Color finalFog = Color.Lerp(p.fogColor, bloodRed, _psionicAmount);

        RenderSettings.fogColor = finalFog;
        RenderSettings.fogDensity = Mathf.Lerp(p.fogDensity, 0.075f, _psionicAmount);
        RenderSettings.ambientSkyColor = Color.Lerp(p.ambientSky, bloodRed * 1.4f, _psionicAmount);
        RenderSettings.ambientEquatorColor = Color.Lerp(p.ambientEquator, bloodRed, _psionicAmount);
        RenderSettings.ambientGroundColor = p.ambientGround;

        if (sunLight != null)
        {
            sunLight.color = Color.Lerp(p.sunColor, new Color(0.85f, 0.12f, 0.12f), _psionicAmount);
            sunLight.intensity = p.sunIntensity;

            if (useProceduralCaustics && _causticsTexture != null)
                sunLight.cookie = (p.enableCaustics && _psionicAmount < 0.3f) ? _causticsTexture : null;
        }
    }

    private AtmosphereProfile GetProfileForPhase(GamePhase phase) => phase switch
    {
        GamePhase.Dive => diveProfile,
        GamePhase.Atlantis => atlantisProfile,
        GamePhase.Abyss => abyssProfile,
        _ => stationProfile
    };

    private static Texture2D GenerateSeamlessCausticsTexture(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Bilinear;

        var pixels = new Color[size * size];
        float twoPi = Mathf.PI * 2f;

        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;

                float w1 = Mathf.Sin((u * 3f + v * 2f) * twoPi + Mathf.Sin(v * 2f * twoPi) * 1.1f);
                float w2 = Mathf.Sin((u * 2f - v * 4f) * twoPi + Mathf.Cos(u * 3f * twoPi) * 1.1f);
                float w3 = Mathf.Cos((u * 5f + v * 3f) * twoPi);

                // Резкие яркие линии каустики поверх мягкого базового света (0.55..1.0), чтобы не затемнять сцену
                float ridge = 1f - Mathf.Abs((w1 + w2) * 0.5f);
                float caustic = Mathf.Pow(Mathf.Clamp01(ridge), 3.2f) * 0.75f + Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(w3)), 4f) * 0.25f;
                float brightness = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(caustic));

                pixels[y * size + x] = new Color(brightness, brightness, brightness, 1f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(true, false);
        return tex;
    }

    private void OnDestroy()
    {
        if (_causticsTexture != null)
            Destroy(_causticsTexture);
    }
}