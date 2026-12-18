using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using TactSuitIntegration;

public class SonarAndScanner : MonoBehaviour
{
    public static SonarAndScanner Instance { get; private set; }

    [Header("Ссылки на ручной сканер")]
    [SerializeField] private XRGrabInteractable scannerGrab;
    [SerializeField] private Transform scannerRayOrigin;
    [SerializeField] private bool invertRayDirection = false;

    [Header("Параметры сонара и сканера")]
    [SerializeField] private float sonarRadius = 80f;
    [SerializeField] private float sonarCooldown = 3f;
    [SerializeField] private float scanDistance = 35f;
    [SerializeField] private float atlantisScanDistance = 25f;
    [SerializeField] private float abyssScanDistance = 100f;
    [SerializeField] private float scanDuration = 2.0f;
    [SerializeField] private float obeliskScanDuration = 3.5f;
    [Tooltip("Если включено — луч появляется только при зажатом Trigger; если выключено — луч прицела виден всегда, пока сканер в руке")]
    [SerializeField] private bool showBeamOnlyOnTrigger = false;
    [Tooltip("Запускать импульс сонара при нажатии Trigger, если луч не наведён на объект сканирования")]
    [SerializeField] private bool pingSonarWhenNoTarget = true;

    [Header("Вибрация контроллера при сканировании")]
    [SerializeField, Range(0f, 1f)] private float controllerHapticMin = 0.35f;
    [SerializeField, Range(0f, 1f)] private float controllerHapticMax = 0.9f;
    [SerializeField] private float controllerHapticInterval = 0.1f;

    [Header("Отклик жилета, TactVisor и FutuRift")]
    [SerializeField] private float suitHapticInterval = 0.3f;
    [SerializeField] private float futuRiftScanShake = 0.8f;
    [SerializeField] private UnityEvent onScanProgressTick;

    [Header("Визуальный луч сканера")]
    [SerializeField] private bool showLaserBeam = true;
    [SerializeField] private Material beamMaterial;
    [SerializeField] private GameObject hitSpotVisual;
    [SerializeField] private float beamStartWidth = 0.015f;
    [SerializeField] private float beamEndWidth = 0.055f;
    [SerializeField] private Color idleBeamColor = new Color(0f, 0.85f, 1f, 0.85f);
    [SerializeField] private Color scanningBeamColor = new Color(1f, 0.82f, 0.25f, 1f);

    public bool IsActivelyScanning { get; private set; }

    private readonly List<InputDevice> _xrDevices = new List<InputDevice>();
    private float _nextSonarTime;
    private float _nextControllerHapticTime;
    private float _nextSuitHapticTime;
    private float _nextHoverHintTime;
    private bool _isTriggerHeld;
    private ScannableTarget _hoveredTarget;
    private AbyssTentacle _hoveredTentacle;
    private ScannableTarget _currentTarget;
    private float _scanProgress;
    private LineRenderer _beamLine;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (showLaserBeam)
            SetupBeamLine();
    }

    private void OnEnable()
    {
        if (scannerGrab != null)
        {
            scannerGrab.activated.AddListener(HandleScannerActivated);
            scannerGrab.deactivated.AddListener(HandleScannerDeactivated);
            scannerGrab.selectExited.AddListener(HandleScannerReleased);
        }
    }

    private void OnDisable()
    {
        if (scannerGrab != null)
        {
            scannerGrab.activated.RemoveListener(HandleScannerActivated);
            scannerGrab.deactivated.RemoveListener(HandleScannerDeactivated);
            scannerGrab.selectExited.RemoveListener(HandleScannerReleased);
        }

        _isTriggerHeld = false;
        _hoveredTarget = null;
        _hoveredTentacle = null;
        ResetScanState();
    }

    private void Update()
    {
        if (scannerGrab == null || !scannerGrab.isSelected)
        {
            _isTriggerHeld = false;
            _hoveredTarget = null;
            _hoveredTentacle = null;
            ResetScanState();
            SetBeamVisible(false);
            return;
        }

        Transform origin = scannerRayOrigin != null ? scannerRayOrigin : scannerGrab.transform;
        Vector3 dir = invertRayDirection ? -origin.forward : origin.forward;

        float currentScanDist = GetCurrentScanDistance();
        RaycastHit[] hits = Physics.RaycastAll(origin.position, dir, currentScanDist, ~0, QueryTriggerInteraction.Collide);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        ScannableTarget hitTarget = null;
        AbyssTentacle hitTentacle = null;
        Vector3 endPoint = origin.position + dir * currentScanDist;
        bool hasHit = false;
        float firstSolidDist = float.MaxValue;

        foreach (var hit in hits)
        {
            if (hit.collider.GetComponentInParent<SubmarineController>() != null)
                continue;
            if (hit.collider.GetComponentInParent<XRGrabInteractable>() == scannerGrab)
                continue;
            if (hitSpotVisual != null && hit.collider.transform.IsChildOf(hitSpotVisual.transform))
                continue;

            // Запас 2.5 м, чтобы коллайдер статуи/кристалла не перекрывал триггер ScanZone или HitZone
         

            if (!hasHit)
            {
                endPoint = hit.point;
                hasHit = true;
            }

            var tentacle = hit.collider.GetComponentInParent<AbyssTentacle>();
            if (tentacle != null && tentacle.IsAttacking)
            {
                hitTentacle = tentacle;
                endPoint = hit.point;
                break;
            }

            var candidate = hit.collider.GetComponentInParent<ScannableTarget>();
            if (candidate != null)
            {
                hitTarget = candidate;
                endPoint = hit.point;
                break;
            }

            if (!hit.collider.isTrigger && firstSolidDist == float.MaxValue)
                firstSolidDist = hit.distance;
        }

        bool triggerActive = _isTriggerHeld || IsHoldingControllerTrigger();
        _hoveredTarget = (hitTarget != null && !hitTarget.IsScanned) ? hitTarget : null;
        _hoveredTentacle = hitTentacle;

        bool isScanning = triggerActive && _hoveredTarget != null;
        bool isRepellingTentacle = triggerActive && _hoveredTentacle != null;
        IsActivelyScanning = isScanning || isRepellingTentacle;

        if (!showBeamOnlyOnTrigger || triggerActive)
            UpdateBeam(origin.position, endPoint, IsActivelyScanning, hasHit);
        else
            SetBeamVisible(false);

        if (isRepellingTentacle)
        {
            _hoveredTentacle.ApplyScannerRepel(Time.deltaTime);
            CockpitDashboardUI.Instance?.SetScanInfo("<color=#FF4C4C><b>ПОДАВЛЕНИЕ ЩУПАЛЬЦА!</b></color>\nУдерживайте луч!");

            if (Time.time >= _nextControllerHapticTime)
            {
                float interval = Mathf.Max(0.05f, controllerHapticInterval);
                _nextControllerHapticTime = Time.time + interval;
                SendControllerVibration(0.75f, interval + 0.02f);
            }

            if (Time.time >= _nextSuitHapticTime)
            {
                _nextSuitHapticTime = Time.time + Mathf.Max(0.15f, suitHapticInterval);
                TriggerSuitAndChairHaptics(0.8f);
            }
            return;
        }

        if (isScanning)
        {
            if (_currentTarget != _hoveredTarget)
            {
                if (_currentTarget != null && !_currentTarget.IsScanned)
                    _currentTarget.GetComponent<ObeliskVisual>()?.SetChargeProgress(0f);

                _currentTarget = _hoveredTarget;
                _scanProgress = 0f;
                _nextControllerHapticTime = 0f;
                _nextSuitHapticTime = 0f;
            }

            float targetDuration = _hoveredTarget.Kind == ScannableKind.Obelisk ? obeliskScanDuration : scanDuration;
            float safeDuration = Mathf.Max(0.2f, targetDuration);
            _scanProgress += Time.deltaTime;
            float progress01 = Mathf.Clamp01(_scanProgress / safeDuration);
            int pct = Mathf.RoundToInt(progress01 * 100f);

            _hoveredTarget.GetComponent<ObeliskVisual>()?.SetChargeProgress(progress01);

            CockpitDashboardUI.Instance?.SetScanInfo(
                $"<color=#FFD166>СКАНИРОВАНИЕ: {pct}%</color>\n{BuildProgressBar(pct)}\n<size=80%>{_hoveredTarget.TargetTitle}</size>"
            );

            if (Time.time >= _nextControllerHapticTime)
            {
                float interval = Mathf.Max(0.05f, controllerHapticInterval);
                _nextControllerHapticTime = Time.time + interval;
                float amp = Mathf.Lerp(controllerHapticMin, controllerHapticMax, progress01);
                SendControllerVibration(amp, interval + 0.02f);
            }

            if (Time.time >= _nextSuitHapticTime)
            {
                _nextSuitHapticTime = Time.time + Mathf.Max(0.15f, suitHapticInterval);
                TriggerSuitAndChairHaptics(progress01);
            }

            if (_scanProgress >= safeDuration)
                CompleteScan(_hoveredTarget);

            return;
        }

        // Подсказка на экране, когда луч уже наведён на цель, но Trigger ещё не зажат
        if (!triggerActive && Time.time >= _nextHoverHintTime)
        {
            if (_hoveredTentacle != null)
            {
                _nextHoverHintTime = Time.time + 0.25f;
                CockpitDashboardUI.Instance?.SetScanInfo(
                    "<color=#FF4C4C><b>ЩУПАЛЬЦЕ В ПРИЦЕЛЕ!</b></color>\nЗажмите TRIGGER, чтобы отогнать!"
                );
            }
            else if (_hoveredTarget != null)
            {
                _nextHoverHintTime = Time.time + 0.25f;
                string actionWord = _hoveredTarget.Kind == ScannableKind.Obelisk ? "зарядки" : "сканирования";
                CockpitDashboardUI.Instance?.SetScanInfo(
                    $"<color=#38E8FF>ЦЕЛЬ В ПРИЦЕЛЕ: {_hoveredTarget.TargetTitle}</color>\nЗажмите TRIGGER для {actionWord}!"
                );
            }
        }

        ResetScanState();
    }

    private float GetCurrentScanDistance()
    {
        if (AbyssBossController.Instance != null)
            return abyssScanDistance;

        if (GameFlowManager.Instance != null)
        {
            if (GameFlowManager.Instance.CurrentPhase == GamePhase.Abyss)
                return abyssScanDistance;
            if (GameFlowManager.Instance.CurrentPhase == GamePhase.Atlantis)
                return atlantisScanDistance;
        }

        return scanDistance;
    }
    private void HandleScannerActivated(ActivateEventArgs args)
    {
        _isTriggerHeld = true;
        _nextControllerHapticTime = 0f;
        _nextSuitHapticTime = 0f;

        if (_hoveredTarget == null && _hoveredTentacle == null && pingSonarWhenNoTarget)
            TriggerSonarPing();
    }

    private void HandleScannerDeactivated(DeactivateEventArgs args)
    {
        _isTriggerHeld = false;
        ResetScanState();
    }

    private void HandleScannerReleased(SelectExitEventArgs args)
    {
        _isTriggerHeld = false;
        _hoveredTarget = null;
        _hoveredTentacle = null;
        ResetScanState();
    }

    private void ResetScanState()
    {
        if (_currentTarget != null && !_currentTarget.IsScanned)
            _currentTarget.GetComponent<ObeliskVisual>()?.SetChargeProgress(0f);

        IsActivelyScanning = false;
        _currentTarget = null;
        _scanProgress = 0f;
        _nextControllerHapticTime = 0f;
        _nextSuitHapticTime = 0f;
    }

    private void TriggerSuitAndChairHaptics(float progress01)
    {
        float t = Mathf.Clamp01(progress01);
        TactSuitHaptics.Instance?.PlayPulse(Mathf.Lerp(0.25f, 0.65f, t), 0.15f, TactSuitHaptics.Side.Front);
        TactSuitHaptics.Instance?.PlayHeadPulse(Mathf.Lerp(0.18f, 0.45f, t), 0.15f);

        if (futuRiftScanShake > 0f)
            FutuRiftBridge.Instance?.TriggerShake(futuRiftScanShake * Mathf.Lerp(0.4f, 1f, t), suitHapticInterval);

        onScanProgressTick?.Invoke();
    }

    private bool IsHoldingControllerTrigger()
    {
        if (scannerGrab == null || !scannerGrab.isSelected) return false;

        var characteristics = GetInteractorHandCharacteristics(scannerGrab.firstInteractorSelecting);
        _xrDevices.Clear();
        InputDevices.GetDevicesWithCharacteristics(characteristics, _xrDevices);

        if (_xrDevices.Count == 0)
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Controller, _xrDevices);

        foreach (var device in _xrDevices)
        {
            if (device.TryGetFeatureValue(CommonUsages.trigger, out float val) && val > 0.35f)
                return true;
            if (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed) && pressed)
                return true;
        }

        return false;
    }

    private void SendControllerVibration(float amplitude, float duration)
    {
        if (scannerGrab == null) return;

        amplitude = Mathf.Clamp01(amplitude);

        if (scannerGrab.firstInteractorSelecting is XRBaseInputInteractor inputInteractor &&
            inputInteractor.SendHapticImpulse(amplitude, duration))
        {
            return;
        }

        var characteristics = GetInteractorHandCharacteristics(scannerGrab.firstInteractorSelecting);
        _xrDevices.Clear();
        InputDevices.GetDevicesWithCharacteristics(characteristics, _xrDevices);

        if (_xrDevices.Count == 0)
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Controller, _xrDevices);

        foreach (var device in _xrDevices)
        {
            if (device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
                device.SendHapticImpulse(0u, amplitude, duration);
        }
    }

    private static InputDeviceCharacteristics GetInteractorHandCharacteristics(IXRSelectInteractor interactor)
    {
        var characteristics = InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Controller;
        if (interactor == null) return characteristics;

        Transform t = interactor.transform;
        for (int i = 0; i < 4 && t != null; i++)
        {
            if (t.name.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0)
                return characteristics | InputDeviceCharacteristics.Left;
            if (t.name.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0)
                return characteristics | InputDeviceCharacteristics.Right;
            t = t.parent;
        }

        return characteristics;
    }

    private static string BuildProgressBar(int pct)
    {
        int filled = Mathf.Clamp(pct / 10, 0, 10);
        return "[" + new string('|', filled) + new string('.', 10 - filled) + "]";
    }

    public void TriggerSonarPing()
    {
        if (Time.time < _nextSonarTime) return;
        _nextSonarTime = Time.time + sonarCooldown;

        HapticsManager.Instance?.PlaySonarPing();
        AudioManager.Instance?.PlaySonarPing();

        Vector3 center = scannerGrab != null ? scannerGrab.transform.position : Vector3.zero;
        Collider[] hits = Physics.OverlapSphere(center, sonarRadius);
        int found = 0;

        foreach (var col in hits)
        {
            var target = col.GetComponentInParent<ScannableTarget>();
            if (target != null && !target.IsScanned)
                found++;
        }

        string msg = found > 0
            ? $"ИМПУЛЬС СОНАРА\nОбнаружено сигналов: {found}"
            : "ИМПУЛЬС СОНАРА\nБлижних сигналов не обнаружено";

        CockpitDashboardUI.Instance?.SetScanInfo(msg);
    }

    private void CompleteScan(ScannableTarget target)
    {
        target.MarkScanned();
        _hoveredTarget = null;
        ResetScanState();

        SendControllerVibration(1f, 0.25f);
        HapticsManager.Instance?.PlayScanComplete();
        AudioManager.Instance?.PlayScanComplete();
        CockpitDashboardUI.Instance?.SetScanInfo($"<color=#4CFF9A>{target.TargetTitle}</color>\n<size=80%>{target.ScanDescription}</size>");

        if (GameFlowManager.Instance == null) return;

        switch (target.Kind)
        {
            case ScannableKind.Crystal:
                GameFlowManager.Instance.AddCrystal();
                break;
            case ScannableKind.Obelisk:
                GameFlowManager.Instance.ChargeObelisk();
                break;
            case ScannableKind.LoreArtifact:
                GameFlowManager.Instance.AddAtlantisProgress(20f);
                break;
        }
    }

    private void SetupBeamLine()
    {
        var beamObj = new GameObject("Scanner_Beam_Line");
        beamObj.transform.SetParent(transform, false);

        _beamLine = beamObj.AddComponent<LineRenderer>();
        _beamLine.positionCount = 2;
        _beamLine.numCapVertices = 4;
        _beamLine.startWidth = beamStartWidth;
        _beamLine.endWidth = beamEndWidth;
        _beamLine.useWorldSpace = true;
        _beamLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _beamLine.receiveShadows = false;

        if (beamMaterial != null)
        {
            _beamLine.material = beamMaterial;
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null)
                _beamLine.material = new Material(shader);
        }

        _beamLine.enabled = false;
        if (hitSpotVisual != null)
            hitSpotVisual.SetActive(false);
    }

    private void UpdateBeam(Vector3 start, Vector3 end, bool isScanning, bool hasHit)
    {
        if (_beamLine == null) return;

        _beamLine.enabled = true;
        _beamLine.SetPosition(0, start);
        _beamLine.SetPosition(1, end);

        float pulse = isScanning ? (1f + 0.28f * Mathf.Sin(Time.time * 18f)) : 1f;
        _beamLine.startWidth = beamStartWidth * pulse;
        _beamLine.endWidth = beamEndWidth * pulse;

        Color c = isScanning ? scanningBeamColor : idleBeamColor;
        _beamLine.startColor = c;
        _beamLine.endColor = new Color(c.r, c.g, c.b, 0.25f);

        if (hitSpotVisual != null)
        {
            hitSpotVisual.SetActive(hasHit);
            if (hasHit)
            {
                hitSpotVisual.transform.position = end;
                float spotScale = isScanning ? (0.18f * pulse) : 0.08f;
                hitSpotVisual.transform.localScale = Vector3.one * spotScale;
            }
        }
    }

    private void SetBeamVisible(bool visible)
    {
        if (_beamLine != null && _beamLine.enabled != visible)
            _beamLine.enabled = visible;

        if (hitSpotVisual != null && !visible && hitSpotVisual.activeSelf)
            hitSpotVisual.SetActive(false);
    }
}