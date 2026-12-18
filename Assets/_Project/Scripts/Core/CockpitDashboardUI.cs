using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum EndingScreenType
{
    Victory,
    HullDestroyed,
    StalagmiteCrash,
    PsionicCollapse
}

public class CockpitDashboardUI : MonoBehaviour
{
    public static CockpitDashboardUI Instance { get; private set; }

    public enum Axis { X, Y, Z }

    [Header("Тексты 3 экранов кабины")]
    [SerializeField] private TMP_Text statusScreenText;  // Левый экран
    [SerializeField] private TMP_Text radarScreenText;   // Центральный экран
    [SerializeField] private TMP_Text locatorScreenText; // Правый экран

    [Header("VR-затемнение (VR_Fader)")]
    [SerializeField] private CanvasGroup faderCanvasGroup;
    [SerializeField] private Image faderImage;

    [Header("Стрелка глубиномера (Depth_Gauge_Needle)")]
    [SerializeField] private Transform depthNeedle;
    [SerializeField] private Axis needleSpinAxis = Axis.Z;
    [SerializeField] private float maxDepthMeters = 1000f;
    [SerializeField] private float gaugeSweepDegrees = 270f;

    [Header("Освещение кабины и фары (необязательно для теста)")]
    [SerializeField] private Light[] headlights;
    [SerializeField] private Light emergencyLight;
    [SerializeField] private Light[] cabinWorkLights;
    [SerializeField, Range(0.05f, 1f)] private float menuEmergencyDimFactor = 0.35f;

    private Quaternion _needleInitialRot;
    private float _emergencyBaseIntensity = 1f;
    private bool _alarmActive;
    private bool _menuDimLightActive;
    private bool _endingScreenLocked;
    private bool _psionicGlitchActive;
    private float _abyssSecondsLeft = -1f;
    private float _nextGlitchTick;

    private string _lastScanInfo = "ОЖИДАНИЕ ДАННЫХ...";
    private string _currentPhaseLabel = "МЕНЮ / СТАРТ";
    private Coroutine _flashRoutine;

    private static readonly string[] GlitchLines =
    {
        "<color=#FF3B3B>#ERR_MIND_LOST</color>\nR'LYEH... PH'NGLUI...",
        "<color=#FF3B3B>СИГНАЛ ИСКАЖЁН</color>\nПСИ-ИНДЕКС: 999%",
        "<color=#FF3B3B>НЕЙРОСВЯЗЬ: СБОЙ</color>\n[### ПОМЕХИ ###]"
    };

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (depthNeedle != null)
            _needleInitialRot = depthNeedle.localRotation;

        if (emergencyLight != null)
            _emergencyBaseIntensity = emergencyLight.intensity;

        if (faderCanvasGroup != null)
            faderCanvasGroup.alpha = 0f;
    }

    private void Update()
    {
        if (_alarmActive && emergencyLight != null)
        {
            emergencyLight.intensity = _emergencyBaseIntensity;
            emergencyLight.enabled = Mathf.PingPong(Time.time * 4f, 1f) > 0.5f;
        }

        if (_psionicGlitchActive && Time.unscaledTime >= _nextGlitchTick)
        {
            _nextGlitchTick = Time.unscaledTime + 0.14f;
            ApplyGlitchFrame();
        }
    }

    public void ShowMenuState(string recordsSummary)
    {
        _currentPhaseLabel = "МЕНЮ / СТАРТ";
        _endingScreenLocked = false;
        _psionicGlitchActive = false;
        _abyssSecondsLeft = -1f;

        SetAlarm(false);
        SetCabinLighting(workingMode: false);

        if (radarScreenText != null)
            radarScreenText.text = "ECHOES OF THE DEEP\n\n<size=75%>Ожидание пилота...\nПотяните левый рычаг</size>";

        if (statusScreenText != null)
        {
            bool hasHeader = !string.IsNullOrEmpty(recordsSummary) && recordsSummary.Contains("АРХИВ");
            statusScreenText.text = hasHeader
                ? recordsSummary
                : $"РЕКОРДЫ ПОГРУЖЕНИЙ\n\n{recordsSummary}";
        }

        if (locatorScreenText != null)
            locatorScreenText.text = "СТАТУС: ДОК-СТАНЦИЯ\nFutuRift: ГОТОВ\nbHaptics: ГОТОВ";
    }

    public void SetCabinLighting(bool workingMode)
    {
        _menuDimLightActive = !workingMode;
        if (workingMode)
        {
            _endingScreenLocked = false;
            _psionicGlitchActive = false;
        }

        if (cabinWorkLights != null)
        {
            foreach (var l in cabinWorkLights)
            {
                if (l != null) l.enabled = workingMode;
            }
        }

        if (emergencyLight != null && !_alarmActive)
        {
            if (_menuDimLightActive)
            {
                emergencyLight.intensity = _emergencyBaseIntensity * menuEmergencyDimFactor;
                emergencyLight.enabled = true;
            }
            else
            {
                emergencyLight.intensity = _emergencyBaseIntensity;
                emergencyLight.enabled = false;
            }
        }
    }

    /// <summary>Передаётся из контроллера Бездны; отрицательное значение скрывает таймер</summary>
    public void SetAbyssTimer(float secondsRemaining)
    {
        _abyssSecondsLeft = secondsRemaining;
    }

    /// <summary>Включает/выключает помехи и символы на экранах при пси-атаке или коллапсе</summary>
    public void SetPsionicGlitch(bool active)
    {
        _psionicGlitchActive = active;
        if (active)
            _nextGlitchTick = 0f;
    }

    /// <summary>Фиксирует экраны для Победы или одного из 3 вариантов Поражения (Рис. 2.11)</summary>
    public void ShowEndingState(EndingScreenType endingType)
    {
        _endingScreenLocked = true;
        _abyssSecondsLeft = -1f;
        _psionicGlitchActive = endingType == EndingScreenType.PsionicCollapse;

        switch (endingType)
        {
            case EndingScreenType.Victory:
                SetScreens(
                    "СЕССИЯ ЗАВЕРШЕНА\n<color=#4CFF9A>РЕКОРД СОХРАНЁН</color>",
                    "<b>ЗАРЯД 100% — ЗАЛП!</b>\n\nОБРАТНЫЙ ПОРТАЛ ОТКРЫТ",
                    "ЭВАКУАЦИЯ...\nСИГНАЛ ЧИСТ"
                );
                break;

            case EndingScreenType.HullDestroyed:
                SetScreens(
                    "КОРПУС: <color=#FF3B3B>0%</color>\nРАЗГЕРМЕТИЗАЦИЯ",
                    "<color=#FF3B3B><b>КРИТИЧЕСКАЯ ПРОБОИНА</b></color>\n\nДАВЛЕНИЕ ПРЕВЫШ... [СБОЙ]",
                    "<color=#FF3B3B>СВЯЗЬ ПОТЕРЯНА</color>\nМОТОРЫ ОТКЛЮЧЕНЫ"
                );
                break;

            case EndingScreenType.StalagmiteCrash:
                SetScreens(
                    "КОРПУС: <color=#FF3B3B>0%</color>\nЛОБОВОЙ УДАР",
                    "<color=#FF3B3B><b>КРИТИЧЕСКОЕ СТОЛКНОВЕНИЕ</b></color>\n\nСИСТЕМЫ ОТКЛЮЧЕНЫ",
                    "<color=#FF3B3B>СВЯЗЬ ПОТЕРЯНА</color>\nАВАРИЙНЫЙ СТОП"
                );
                break;

            case EndingScreenType.PsionicCollapse:
                SetScreens(
                    "<color=#FF3B3B>ПСИ-ИНДЕКС: 999%</color>\n#ERR_MIND_LOST",
                    "<color=#FF3B3B><b>НЕЙРОННАЯ СВЯЗЬ РАЗОРВАНА</b></color>\n\nЭКИПАЖ ПОТЕРЯН",
                    "<color=#FF3B3B>R'LYEH... PH'NGLUI...</color>\n[ПОМЕХИ]"
                );
                break;
        }
    }

    public void UpdateTelemetry(string phaseName, float hullHp, int crystals, int maxCrystals, float depthMeters, float atlantisPercent, int obelisksCharged)
    {
        UpdateDepthNeedle(depthMeters);

        if (_endingScreenLocked || _psionicGlitchActive)
            return;

        _currentPhaseLabel = phaseName;

        if (statusScreenText != null)
        {
            string hpColor = hullHp < 30f ? "#FF3B3B" : "#4CFF9A";
            string warn = hullHp < 30f ? "\n<color=#FF3B3B>АВАРИЯ! КРУТИТЕ ВЕНТИЛЬ!</color>" : "";
            statusScreenText.text =
                $"КОРПУС: <color={hpColor}>{hullHp:0}%</color>\n" +
                $"КРИСТАЛЛЫ: {crystals} / {maxCrystals}\n" +
                $"ГЛУБИНА: {depthMeters:0} м{warn}";
        }

        if (radarScreenText != null)
        {
            radarScreenText.text = $"<b>{phaseName}</b>\n\n{_lastScanInfo}";
        }

        if (locatorScreenText != null)
        {
            if (_abyssSecondsLeft >= 0f)
            {
                int secs = Mathf.Max(0, Mathf.CeilToInt(_abyssSecondsLeft));
                string timerColor = secs <= 15 ? "#FF3B3B" : "#FFD166";
                locatorScreenText.text =
                    $"ОБЕЛИСКИ: {obelisksCharged} / 4\n" +
                    $"ДО КОЛЛАПСА:\n<size=125%><color={timerColor}>{secs / 60:00}:{secs % 60:00}</color></size>";
            }
            else
            {
                float p = FutuRiftBridge.Instance != null ? FutuRiftBridge.Instance.CurrentPitch : 0f;
                float r = FutuRiftBridge.Instance != null ? FutuRiftBridge.Instance.CurrentRoll : 0f;
                locatorScreenText.text =
                    $"АТЛАНТИДА: {atlantisPercent:0}%\n" +
                    $"ОБЕЛИСКИ: {obelisksCharged} / 4\n\n" +
                    $"<size=80%>Pitch: {p:+0.0;-0.0;0.0}°\nRoll: {r:+0.0;-0.0;0.0}°</size>";
            }
        }
    }

    public void SetScanInfo(string message)
    {
        _lastScanInfo = message;
        if (!_endingScreenLocked && !_psionicGlitchActive && radarScreenText != null)
            radarScreenText.text = $"<b>{_currentPhaseLabel}</b>\n\n{_lastScanInfo}";
    }

    public void SetAlarm(bool active)
    {
        _alarmActive = active;
        if (emergencyLight == null) return;

        if (!active)
        {
            if (_menuDimLightActive)
            {
                emergencyLight.intensity = _emergencyBaseIntensity * menuEmergencyDimFactor;
                emergencyLight.enabled = true;
            }
            else
            {
                emergencyLight.intensity = _emergencyBaseIntensity;
                emergencyLight.enabled = false;
            }
        }
    }

    public void SetHeadlights(bool on)
    {
        if (headlights == null) return;
        foreach (var l in headlights)
        {
            if (l != null) l.enabled = on;
        }
    }

    public void StopActiveFlash()
    {
        if (_flashRoutine != null)
        {
            StopCoroutine(_flashRoutine);
            _flashRoutine = null;
        }
    }

    public void ResetFadeImmediate()
    {
        StopActiveFlash();
        if (faderCanvasGroup != null)
            faderCanvasGroup.alpha = 0f;
    }

    public IEnumerator FadeRoutine(Color color, float targetAlpha, float duration)
    {
        if (faderCanvasGroup == null || faderImage == null) yield break;

        faderImage.color = color;
        float startAlpha = faderCanvasGroup.alpha;
        float safeDuration = Mathf.Max(0.01f, duration);
        float elapsed = 0f;

        while (elapsed < safeDuration)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            faderCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / safeDuration);
            yield return null;
        }

        faderCanvasGroup.alpha = targetAlpha;
    }

    public void FlashDamageRed()
    {
        StopActiveFlash();
        _flashRoutine = StartCoroutine(QuickFlashRoutine(new Color(0.85f, 0.05f, 0.05f, 1f), 0.45f, 0.35f));
    }

    private IEnumerator QuickFlashRoutine(Color color, float peakAlpha, float duration)
    {
        yield return FadeRoutine(color, peakAlpha, duration * 0.3f);
        yield return FadeRoutine(color, 0f, duration * 0.7f);
        _flashRoutine = null;
    }

    private void SetScreens(string status, string radar, string locator)
    {
        if (statusScreenText != null) statusScreenText.text = status;
        if (radarScreenText != null) radarScreenText.text = radar;
        if (locatorScreenText != null) locatorScreenText.text = locator;
    }

    private void ApplyGlitchFrame()
    {
        int idx = Random.Range(0, GlitchLines.Length);
        if (locatorScreenText != null)
            locatorScreenText.text = GlitchLines[idx];

        if (_endingScreenLocked && statusScreenText != null)
            statusScreenText.text = GlitchLines[(idx + 1) % GlitchLines.Length];
    }

    private void UpdateDepthNeedle(float depthMeters)
    {
        if (depthNeedle == null) return;
        float norm = Mathf.Clamp01(depthMeters / Mathf.Max(1f, maxDepthMeters));
        Vector3 axis = needleSpinAxis switch
        {
            Axis.X => Vector3.right,
            Axis.Y => Vector3.up,
            _ => Vector3.forward
        };
        depthNeedle.localRotation = _needleInitialRot * Quaternion.AngleAxis(norm * gaugeSweepDegrees, axis);
    }
}