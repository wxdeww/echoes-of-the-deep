using System.Collections;
using UnityEngine;
using Bhaptics.SDK2;
using TactSuitIntegration;

public class HapticsManager : MonoBehaviour
{
    public static HapticsManager Instance { get; private set; }

    public enum HapticsBackend
    {
        DirectTactSuit, // Прямой локальный режим через TactSuitHaptics (жилет + TactVisor, без портала)
        PortalSdk2,     // Режим через bHaptics SDK2 (облачный портал)
        Both            // Оба сразу
    }

    [Header("Режим подключения")]
    [SerializeField] private HapticsBackend backend = HapticsBackend.DirectTactSuit;
    [SerializeField] private bool enableHaptics = true;
    [SerializeField] private bool logTriggeredEvents = true;

    [Header("Имена 7 событий (для режима PortalSdk2 и документации)")]
    [SerializeField] private string eventSonarPing = "sonar_ping";
    [SerializeField] private string eventHullHit = "hull_hit";
    [SerializeField] private string eventHullCritical = "hull_critical";
    [SerializeField] private string eventCthulhuAttack = "cthulhu_attack";
    [SerializeField] private string eventPortalLaunch = "portal_launch";
    [SerializeField] private string eventScanComplete = "scan_complete";
    [SerializeField] private string eventHullDestroyed = "hull_destroyed";

    [Header("Параметры оборудования")]
    [SerializeField] private int vestMotorCount = 16;
    [SerializeField] private float criticalPulseInterval = 1.2f;

    private Coroutine _criticalLoop;
    private Coroutine _patternRoutine;

    private bool UseDirect => backend == HapticsBackend.DirectTactSuit || backend == HapticsBackend.Both;
    private bool UseSdk2 => backend == HapticsBackend.PortalSdk2 || backend == HapticsBackend.Both;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    public void PlaySonarPing()
    {
        if (!enableHaptics) return;
        LogEvent(eventSonarPing);

        if (UseDirect)
        {
            TactSuitHaptics.Instance?.PlayPulse(0.6f, 0.25f, TactSuitHaptics.Side.Front);
            TactSuitHaptics.Instance?.PlayHeadPulse(0.45f, 0.22f);
        }

        if (UseSdk2)
            BhapticsLibrary.Play(eventId: eventSonarPing, startMillis: 0, intensity: 1f, duration: 0.7f, angleX: 0f, offsetY: 0f);
    }

    public void PlayHullHit(float damageSeverity = 0.7f)
    {
        if (!enableHaptics) return;
        LogEvent(eventHullHit);

        if (UseDirect)
        {
            float directIntensity = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(damageSeverity));
            TactSuitHaptics.Instance?.PlayPulse(directIntensity, 0.35f, TactSuitHaptics.Side.Back);
            TactSuitHaptics.Instance?.PlayHeadPulse(Mathf.Lerp(0.35f, 0.8f, Mathf.Clamp01(damageSeverity)), 0.2f);
        }

        if (UseSdk2)
        {
            float intensity = Mathf.Lerp(0.6f, 1.5f, Mathf.Clamp01(damageSeverity));
            BhapticsLibrary.Play(eventId: eventHullHit, startMillis: 0, intensity: intensity, duration: 1f, angleX: 180f, offsetY: 0f);
        }
    }

    public void SetHullCritical(bool isCritical)
    {
        if (!enableHaptics) return;

        if (isCritical && _criticalLoop == null)
        {
            LogEvent(eventHullCritical + " (ON)");
            _criticalLoop = StartCoroutine(CriticalPulseRoutine());
        }
        else if (!isCritical && _criticalLoop != null)
        {
            LogEvent(eventHullCritical + " (OFF)");
            StopCoroutine(_criticalLoop);
            _criticalLoop = null;
        }
    }

    public void PlayCthulhuAttack(float intensity = 1.2f)
    {
        if (!enableHaptics) return;
        LogEvent(eventCthulhuAttack);

        if (UseDirect)
            StartDirectPattern(CthulhuDirectRoutine(Mathf.Clamp01(intensity)));

        if (UseSdk2)
            BhapticsLibrary.Play(eventId: eventCthulhuAttack, startMillis: 0, intensity: intensity, duration: 1f, angleX: 0f, offsetY: 0f);
    }

    public void PlayPortalLaunch()
    {
        if (!enableHaptics) return;
        LogEvent(eventPortalLaunch);

        if (UseDirect)
            StartDirectPattern(PortalDirectRoutine());

        if (UseSdk2)
            BhapticsLibrary.Play(eventId: eventPortalLaunch, startMillis: 0, intensity: 1f, duration: 1f, angleX: 0f, offsetY: 0f);
    }

    /// <summary>Пресет 6: завершение сканирования кристалла, артефакта или обелиска</summary>
    public void PlayScanComplete()
    {
        if (!enableHaptics) return;
        LogEvent(eventScanComplete);

        if (UseDirect)
            StartDirectPattern(ScanCompleteDirectRoutine());

        if (UseSdk2)
            BhapticsLibrary.Play(eventId: eventScanComplete, startMillis: 0, intensity: 1f, duration: 0.8f, angleX: 0f, offsetY: 0f);
    }
    /// <summary>Короткий нарастающий импульс во время удержания луча сканера (0..1)</summary>
    public void PlayScanTick(float progress01 = 0.5f)
    {
        if (!enableHaptics || !UseDirect) return;

        float t = Mathf.Clamp01(progress01);
        TactSuitHaptics.Instance?.PlayPulse(Mathf.Lerp(0.25f, 0.65f, t), 0.15f, TactSuitHaptics.Side.Front);
        TactSuitHaptics.Instance?.PlayHeadPulse(Mathf.Lerp(0.18f, 0.45f, t), 0.15f);
    }

    /// <summary>Пресет 7: разрушение корпуса (Game Over)</summary>
    public void PlayHullDestroyed()
    {
        if (!enableHaptics) return;
        LogEvent(eventHullDestroyed);

        SetHullCritical(false);

        if (UseDirect)
            StartDirectPattern(HullDestroyedDirectRoutine());

        if (UseSdk2)
            BhapticsLibrary.Play(eventId: eventHullDestroyed, startMillis: 0, intensity: 1.3f, duration: 1.4f, angleX: 0f, offsetY: 0f);
    }

    /// <summary>Прямой тест жилета и TactVisor (клавиша 9 в OperatorPanel)</summary>
    public void TestMotorsDirect()
    {
        if (!enableHaptics) return;

        if (UseDirect)
        {
            TactSuitHaptics.Instance?.TestVest();
            TactSuitHaptics.Instance?.TestVisor();
        }

        if (UseSdk2)
        {
            int count = Mathf.Max(16, vestMotorCount);
            int[] vestMotors = new int[count];
            for (int i = 0; i < count; i++) vestMotors[i] = 80;
            BhapticsLibrary.PlayMotors(position: (int)PositionType.Vest, motors: vestMotors, durationMillis: 450);

            int[] headMotors = new int[4] { 90, 90, 90, 90 };
            BhapticsLibrary.PlayMotors(position: (int)PositionType.Head, motors: headMotors, durationMillis: 450);
            Debug.Log("[HapticsManager] SDK2 direct motor test sent to Vest + Head.");
        }
    }

    public void StopAll()
    {
        if (_criticalLoop != null)
        {
            StopCoroutine(_criticalLoop);
            _criticalLoop = null;
        }

        if (_patternRoutine != null)
        {
            StopCoroutine(_patternRoutine);
            _patternRoutine = null;
        }

        if (!enableHaptics) return;

        if (UseDirect)
            TactSuitHaptics.Instance?.StopGameplay();

        if (UseSdk2)
            BhapticsLibrary.StopAll();
    }

    private void StartDirectPattern(IEnumerator routine)
    {
        if (_patternRoutine != null)
            StopCoroutine(_patternRoutine);
        _patternRoutine = StartCoroutine(routine);
    }

    private IEnumerator CthulhuDirectRoutine(float intensity)
    {
        TactSuitHaptics.Instance?.PlayPulse(intensity, 0.4f, TactSuitHaptics.Side.Both);
        TactSuitHaptics.Instance?.PlayHeadPulse(intensity, 0.35f);
        yield return new WaitForSeconds(0.45f);
        TactSuitHaptics.Instance?.PlayPulse(intensity, 0.45f, TactSuitHaptics.Side.Both);
        TactSuitHaptics.Instance?.PlayHeadPulse(intensity, 0.4f);
        _patternRoutine = null;
    }

    private IEnumerator PortalDirectRoutine()
    {
        TactSuitHaptics.Instance?.PlayPulse(0.5f, 0.25f, TactSuitHaptics.Side.Front);
        yield return new WaitForSeconds(0.3f);
        TactSuitHaptics.Instance?.PlayPulse(0.75f, 0.3f, TactSuitHaptics.Side.Both);
        TactSuitHaptics.Instance?.PlayHeadPulse(0.55f, 0.25f);
        yield return new WaitForSeconds(0.35f);
        TactSuitHaptics.Instance?.PlayPulse(1f, 0.45f, TactSuitHaptics.Side.Back);
        TactSuitHaptics.Instance?.PlayHeadPulse(0.75f, 0.35f);
        _patternRoutine = null;
    }

    private IEnumerator ScanCompleteDirectRoutine()
    {
        TactSuitHaptics.Instance?.PlayPulse(0.55f, 0.18f, TactSuitHaptics.Side.Left);
        yield return new WaitForSeconds(0.22f);
        TactSuitHaptics.Instance?.PlayPulse(0.65f, 0.18f, TactSuitHaptics.Side.Right);
        TactSuitHaptics.Instance?.PlayHeadPulse(0.5f, 0.22f);
        _patternRoutine = null;
    }

    private IEnumerator HullDestroyedDirectRoutine()
    {
        TactSuitHaptics.Instance?.PlayPulse(1f, 0.45f, TactSuitHaptics.Side.Both);
        TactSuitHaptics.Instance?.PlayHeadPulse(0.95f, 0.4f);
        yield return new WaitForSeconds(0.5f);
        TactSuitHaptics.Instance?.PlayPulse(0.75f, 0.4f, TactSuitHaptics.Side.Back);
        TactSuitHaptics.Instance?.PlayHeadPulse(0.55f, 0.3f);
        yield return new WaitForSeconds(0.45f);
        TactSuitHaptics.Instance?.PlayPulse(0.4f, 0.35f, TactSuitHaptics.Side.Front);
        _patternRoutine = null;
    }

    private IEnumerator CriticalPulseRoutine()
    {
        var wait = new WaitForSeconds(criticalPulseInterval);
        while (true)
        {
            if (UseDirect)
                TactSuitHaptics.Instance?.PlayPulse(0.75f, 0.2f, TactSuitHaptics.Side.Back);

            if (UseSdk2)
                BhapticsLibrary.Play(eventId: eventHullCritical, startMillis: 0, intensity: 1f, duration: 1f, angleX: 180f, offsetY: 0f);

            yield return wait;
        }
    }

    private void LogEvent(string eventName)
    {
        if (logTriggeredEvents)
            Debug.Log($"[HapticsManager] Triggered preset: {eventName}");
    }

    private void OnDisable() => StopAll();
    private void OnApplicationQuit() => StopAll();
}