using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using TactSuitIntegration;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class SubmarineController : MonoBehaviour
{
    [Header("Органы управления в кабине")]
    [SerializeField] private CockpitLever speedLever;
    [SerializeField] private CockpitJoystick steeringJoystick;
    [SerializeField] private CockpitToggleKnob lightKnob;

    [Header("Скорости движения")]
    [SerializeField] private float maxForwardSpeed = 8f;
    [SerializeField] private float maxReverseSpeed = 3f;
    [SerializeField] private float maxYawSpeed = 40f;
    [SerializeField] private float maxVerticalSpeed = 4f;

    [Header("Амплитуда наклонов для FutuRift V2 (градусы)")]
    [SerializeField] private float maxMotionPitch = 14f;
    [SerializeField] private float maxMotionRoll = 14f;
    [SerializeField] private float throttlePitchInfluence = 4f;

    [Header("Визуальный наклон кабины в VR (синхронно с FutuRift)")]
    [Tooltip("Плавный наклон носа вниз при погружении и крен при поворотах")]
    [SerializeField] private bool enableVisualTilt = true;
    [SerializeField, Range(0f, 20f)] private float maxVisualPitch = 8f;
    [SerializeField, Range(0f, 15f)] private float maxVisualRoll = 6f;
    [SerializeField] private float visualTiltSmooth = 4f;

    [Header("Защита от прохождения сквозь террейн и скалы")]
    [SerializeField] private bool enableHullCollision = true;
    [Tooltip("Радиус защитной сферы вокруг кабины (жёлтая сфера видна при выделении Submarine_Root)")]
    [SerializeField] private float hullCollisionRadius = 2.2f;
    [SerializeField] private Vector3 hullCenterOffset = Vector3.zero;
    [SerializeField] private float collisionSkinWidth = 0.25f;
    [SerializeField] private LayerMask collisionLayers = ~0;
    [Tooltip("Минимальный зазор над поверхностью Terrain")]
    [SerializeField] private float minTerrainClearance = 2.2f;
    [SerializeField] private float wallBumpChairShake = 2.5f;
    [SerializeField, Range(0f, 1f)] private float wallBumpSuitIntensity = 0.6f;
    [SerializeField, Range(0f, 1f)] private float wallBumpHeadIntensity = 0.4f;

    [Header("Урон корпусу при столкновении (для вентиля починки)")]
    [SerializeField] private bool enableCollisionDamage = true;
    [Tooltip("Сколько прочности отнимается за одно столкновение с колонной/скалой")]
    [SerializeField] private float collisionDamage = 12f;
    [Tooltip("Пауза в секундах между ударами, чтобы скольжение по стене не убивало мгновенно")]
    [SerializeField] private float collisionDamageCooldown = 1.5f;
    [Tooltip("Минимальная скорость (м/с), при которой касание считается ударом")]
    [SerializeField] private float minDamageSpeed = 1.5f;

    [Header("Глубина (метры)")]
    [SerializeField] private float startDepthMeters = 15f;
    [SerializeField] private float minDepthMeters = 0f;
    [SerializeField] private float maxDepthMeters = 1000f;

    [Header("Тест без VR-шлема (W/S, A/D, Q/E)")]
    [SerializeField] private bool enableKeyboardFallback = true;

    public float CurrentDepthMeters { get; private set; }
    public float CurrentThrottle { get; private set; }
    public Vector2 CurrentSteering { get; private set; }

    private float _startWorldY;
    private bool _controlsLocked;

    // Отслеживание углов для плавного визуального наклона
    private float _currentYaw;
    private float _currentVisualPitch;
    private float _currentVisualRoll;
    private Quaternion _lastAppliedRotation;
    private float _nextWallBumpFxTime;
    private float _nextCollisionDamageTime;

    // Режим «только поворот» для сцены 04_Abyss
    private bool _yawOnlyMode;
    private float _yawClampAngle;
    private float _yawCenterAngle;
    private float _abyssSwayAmplitude = 2.5f;
    private float _abyssSwaySpeed = 0.65f;
    private float _externalTiltUntil;
    private float _externalPitch;
    private float _externalRoll;
    private readonly List<XRBaseInteractable> _disabledSpeedInteractables = new List<XRBaseInteractable>();

    private void Start()
    {
        _startWorldY = transform.position.y;
        CurrentDepthMeters = startDepthMeters;
        SyncRotationStateFromTransform();

        if (lightKnob != null)
        {
            lightKnob.onToggled.AddListener(HandleHeadlightsToggled);
            HandleHeadlightsToggled(lightKnob.IsOn);
        }
    }

    private void OnDestroy()
    {
        if (lightKnob != null)
            lightKnob.onToggled.RemoveListener(HandleHeadlightsToggled);
    }

    private void Update()
    {
        // Если GameFlowManager телепортировал батискаф в новую сцену — подхватываем новый угол спавна
        if (Quaternion.Angle(transform.rotation, _lastAppliedRotation) > 2f)
            SyncRotationStateFromTransform();

        float throttle = speedLever != null ? speedLever.Value : 0f;
        Vector2 steer = steeringJoystick != null ? steeringJoystick.Value : Vector2.zero;

        if (enableKeyboardFallback)
            ApplyKeyboardFallback(ref throttle, ref steer);

        CurrentThrottle = _yawOnlyMode ? 0f : Mathf.Clamp(throttle, -1f, 1f);
        CurrentSteering = Vector2.ClampMagnitude(steer, 1f);

        // В режиме меню потянуть рычаг вперёд = старт погружения
        if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentPhase == GamePhase.Menu)
        {
            if (CurrentThrottle > 0.5f)
                GameFlowManager.Instance.StartDiveFromMenu();
            return;
        }

        // Режим 04_Abyss: только поворот правым джойстиком (без газа и движения вперёд/вверх)
        if (_yawOnlyMode)
        {
            UpdateYawOnlyControls();
            return;
        }

        if (_controlsLocked) return;

        // 1. Поворот (Yaw) + плавный визуальный наклон кабины (Pitch/Roll)
        _currentYaw += CurrentSteering.x * maxYawSpeed * Time.deltaTime;

        float targetVisualPitch = enableVisualTilt ? (CurrentSteering.y * maxVisualPitch) : 0f;
        float targetVisualRoll = enableVisualTilt ? (-CurrentSteering.x * maxVisualRoll) : 0f;

        float tiltLerp = 1f - Mathf.Exp(-visualTiltSmooth * Time.deltaTime);
        _currentVisualPitch = Mathf.Lerp(_currentVisualPitch, targetVisualPitch, tiltLerp);
        _currentVisualRoll = Mathf.Lerp(_currentVisualRoll, targetVisualRoll, tiltLerp);

        ApplyCurrentRotation();

        // 2. Ход вперёд / назад по горизонтальному курсу + погружение / всплытие
        Vector3 flatForward = Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.forward;
        float speed = CurrentThrottle >= 0f
            ? CurrentThrottle * maxForwardSpeed
            : CurrentThrottle * maxReverseSpeed;
        Vector3 horizontalMove = flatForward * (speed * Time.deltaTime);
        float verticalMove = -CurrentSteering.y * maxVerticalSpeed * Time.deltaTime;
        Vector3 moveDelta = horizontalMove + Vector3.up * verticalMove;

        if (enableHullCollision)
        {
            MoveWithHullCollision(moveDelta);
            ClampAboveTerrain();
        }
        else
        {
            transform.position += moveDelta;
        }

        // Обновление глубины по высоте батискафа
        float depthDelta = _startWorldY - transform.position.y;
        CurrentDepthMeters = Mathf.Clamp(startDepthMeters + depthDelta, minDepthMeters, maxDepthMeters);

        // 3. Отправка целевых углов на FutuRift V2
        if (FutuRiftBridge.Instance != null)
        {
            float targetPitch = (-CurrentSteering.y * maxMotionPitch) + (CurrentThrottle * throttlePitchInfluence);
            float targetRoll = -CurrentSteering.x * maxMotionRoll;
            FutuRiftBridge.Instance.SetBaseTarget(targetPitch, targetRoll);
        }
    }

    private void UpdateYawOnlyControls()
    {
        float deltaYaw = CurrentSteering.x * maxYawSpeed * Time.deltaTime;

        if (_yawClampAngle > 0f)
        {
            float currentDelta = Mathf.DeltaAngle(_yawCenterAngle, _currentYaw);
            float clampedDelta = Mathf.Clamp(currentDelta + deltaYaw, -_yawClampAngle, _yawClampAngle);
            _currentYaw = _yawCenterAngle + clampedDelta;
        }
        else
        {
            _currentYaw += deltaYaw;
        }

        // В Бездне плавно выравниваем горизонт кабины, чтобы не мешать прицелу сканера
        float tiltLerp = 1f - Mathf.Exp(-visualTiltSmooth * Time.deltaTime);
        _currentVisualPitch = Mathf.Lerp(_currentVisualPitch, 0f, tiltLerp);
        _currentVisualRoll = Mathf.Lerp(_currentVisualRoll, 0f, tiltLerp);
        ApplyCurrentRotation();

        if (FutuRiftBridge.Instance != null)
        {
            if (Time.time < _externalTiltUntil)
            {
                FutuRiftBridge.Instance.SetBaseTarget(_externalPitch, _externalRoll);
            }
            else
            {
                float ambientPitch = Mathf.Sin(Time.time * _abyssSwaySpeed) * _abyssSwayAmplitude;
                float ambientRoll = Mathf.Cos(Time.time * _abyssSwaySpeed * 0.8f) * (_abyssSwayAmplitude * 0.85f);
                float targetRoll = Mathf.Clamp(ambientRoll - CurrentSteering.x * maxMotionRoll, -16f, 16f);
                FutuRiftBridge.Instance.SetBaseTarget(ambientPitch, targetRoll);
            }
        }
    }

        private void MoveWithHullCollision(Vector3 moveDelta)
    {
        float currentSpeed = Time.deltaTime > 0f ? moveDelta.magnitude / Time.deltaTime : 0f;
        Vector3 remaining = moveDelta;
        bool bumped = false;
        string hitObjectName = null;

        for (int iter = 0; iter < 2; iter++)
        {
            float dist = remaining.magnitude;
            if (dist < 0.0001f) break;

            Vector3 dir = remaining / dist;
            Vector3 castCenter = transform.TransformPoint(hullCenterOffset);

            if (TryFindNearestBlockingHit(castCenter, dir, dist + collisionSkinWidth, out RaycastHit hit))
            {
                // Если батискаф уже внутри чужого коллайдера — не блокируем движение и не спамим урон,
                // а пишем точное имя мешающего объекта в Console
                if (hit.distance <= 0.0001f && hit.point == Vector3.zero)
                {
                    if (Time.time >= _nextWallBumpFxTime)
                    {
                        _nextWallBumpFxTime = Time.time + 1.0f;
                        Debug.LogWarning($"[SubmarineCollision] Батискаф ВНУТРИ коллайдера объекта: '{hit.collider.name}' — проверь его размер!");
                    }
                    transform.position += remaining;
                    return;
                }

                bumped = true;
                hitObjectName = hit.collider.name;

                float safeDist = Mathf.Max(0f, hit.distance - collisionSkinWidth);
                transform.position += dir * safeDist;

                Vector3 leftover = remaining - dir * safeDist;
                remaining = Vector3.ProjectOnPlane(leftover, hit.normal);
            }
            else
            {
                transform.position += remaining;
                break;
            }
        }

        if (!bumped) return;

        if (Time.time >= _nextWallBumpFxTime)
        {
            _nextWallBumpFxTime = Time.time + 0.45f;
            Debug.Log($"[SubmarineCollision] Столкновение с объектом: '{hitObjectName}'");

            if (wallBumpChairShake > 0f)
                FutuRiftBridge.Instance?.TriggerShake(wallBumpChairShake, 0.25f);

            if (wallBumpSuitIntensity > 0f)
                TactSuitHaptics.Instance?.PlayPulse(wallBumpSuitIntensity, 0.2f, TactSuitHaptics.Side.Front);

            if (wallBumpHeadIntensity > 0f)
                TactSuitHaptics.Instance?.PlayHeadPulse(wallBumpHeadIntensity, 0.2f);
        }

        bool isDivePhase = GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentPhase == GamePhase.Dive;
        if (enableCollisionDamage && isDivePhase && currentSpeed >= minDamageSpeed && Time.time >= _nextCollisionDamageTime)
        {
            _nextCollisionDamageTime = Time.time + Mathf.Max(0.25f, collisionDamageCooldown);
            ApplyHullCollisionDamage(collisionDamage);
        }
    }

    private void ApplyHullCollisionDamage(float damage)
    {
        if (damage <= 0f) return;

        // Наносим урон корпусу через GameFlowManager, чтобы активировалась механика ремонта вентилем
        GameFlowManager.Instance?.TriggerCthulhuAttack(damage);

        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FF4C4C><b>СТОЛКНОВЕНИЕ!</b></color>\nПовреждение корпуса! Покрутите вентиль починки!"
        );
    }

    private bool TryFindNearestBlockingHit(Vector3 center, Vector3 dir, float maxDist, out RaycastHit nearestHit)
    {
        nearestHit = default;
        float bestDist = float.MaxValue;
        bool found = false;

        RaycastHit[] hits = Physics.SphereCastAll(
            center,
            Mathf.Max(0.2f, hullCollisionRadius),
            dir,
            maxDist,
            collisionLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (var hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger) continue;
            // Игнорируем коллайдеры самого батискафа, рычагов, рук и XR-предметов (сканер)
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<XRBaseInteractable>() != null) continue;

            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                nearestHit = hit;
                found = true;
            }
        }

        return found;
    }

    private void ClampAboveTerrain()
    {
        var terrains = Terrain.activeTerrains;
        if (terrains == null || terrains.Length == 0) return;

        Vector3 pos = transform.position;
        for (int i = 0; i < terrains.Length; i++)
        {
            Terrain t = terrains[i];
            if (t == null || t.terrainData == null) continue;

            Vector3 tPos = t.transform.position;
            Vector3 tSize = t.terrainData.size;
            if (pos.x < tPos.x || pos.x > tPos.x + tSize.x || pos.z < tPos.z || pos.z > tPos.z + tSize.z)
                continue;

            float groundY = t.SampleHeight(pos) + tPos.y;
            float minY = groundY + Mathf.Max(0.5f, minTerrainClearance);
            if (pos.y < minY)
            {
                pos.y = minY;
                transform.position = pos;
            }
        }
    }

    private void SyncRotationStateFromTransform()
    {
        _currentYaw = transform.eulerAngles.y;
        _currentVisualPitch = 0f;
        _currentVisualRoll = 0f;
        _lastAppliedRotation = transform.rotation;
    }

    private void ApplyCurrentRotation()
    {
        transform.rotation = Quaternion.Euler(_currentVisualPitch, _currentYaw, _currentVisualRoll);
        _lastAppliedRotation = transform.rotation;
    }

    public void SetYawOnlyMode(
        bool enabled,
        float maxYawAngle = 60f,
        float? centerYawAngle = null,
        float swayAmplitude = 2.5f,
        float swaySpeed = 0.65f)
    {
        SyncRotationStateFromTransform();
        _yawOnlyMode = enabled;
        _yawClampAngle = Mathf.Max(0f, maxYawAngle);
        _yawCenterAngle = centerYawAngle ?? _currentYaw;
        _abyssSwayAmplitude = swayAmplitude;
        _abyssSwaySpeed = swaySpeed;
        CurrentThrottle = 0f;

        if (enabled)
        {
            var rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            SetSpeedLeverInteractable(false);
        }
        else
        {
            SetSpeedLeverInteractable(true);
        }
    }

    public void ApplyTemporaryTilt(float pitch, float roll, float duration)
    {
        _externalPitch = pitch;
        _externalRoll = roll;
        _externalTiltUntil = Time.time + Mathf.Max(0.05f, duration);
        FutuRiftBridge.Instance?.SetBaseTarget(pitch, roll);
    }

    private void SetSpeedLeverInteractable(bool active)
    {
        if (speedLever == null) return;

        if (!active)
        {
            _disabledSpeedInteractables.Clear();
            foreach (var interactable in speedLever.GetComponentsInChildren<XRBaseInteractable>(true))
            {
                if (interactable.enabled)
                {
                    interactable.enabled = false;
                    _disabledSpeedInteractables.Add(interactable);
                }
            }
        }
        else
        {
            foreach (var interactable in _disabledSpeedInteractables)
            {
                if (interactable != null)
                    interactable.enabled = true;
            }
            _disabledSpeedInteractables.Clear();
        }
    }

    public void SetControlsLocked(bool locked)
    {
        _controlsLocked = locked;
        if (locked && !_yawOnlyMode && FutuRiftBridge.Instance != null)
            FutuRiftBridge.Instance.SetBaseTarget(0f, 0f);
    }

    public void SetDepthDirect(float depthMeters)
    {
        startDepthMeters = Mathf.Clamp(depthMeters, minDepthMeters, maxDepthMeters);
        _startWorldY = transform.position.y;
        CurrentDepthMeters = startDepthMeters;
    }

    private void HandleHeadlightsToggled(bool isOn)
    {
        if (CockpitDashboardUI.Instance != null)
            CockpitDashboardUI.Instance.SetHeadlights(isOn);
    }

    private void ApplyKeyboardFallback(ref float throttle, ref Vector2 steer)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.wKey.isPressed) throttle = 1f;
        else if (kb.sKey.isPressed) throttle = -0.6f;

        if (kb.aKey.isPressed) steer.x = -1f;
        else if (kb.dKey.isPressed) steer.x = 1f;

        if (kb.eKey.isPressed) steer.y = 1f;      // погружение
        else if (kb.qKey.isPressed) steer.y = -1f; // всплытие
#else
        if (Input.GetKey(KeyCode.W)) throttle = 1f;
        else if (Input.GetKey(KeyCode.S)) throttle = -0.6f;

        if (Input.GetKey(KeyCode.A)) steer.x = -1f;
        else if (Input.GetKey(KeyCode.D)) steer.x = 1f;

        if (Input.GetKey(KeyCode.E)) steer.y = 1f;
        else if (Input.GetKey(KeyCode.Q)) steer.y = -1f;
#endif
    }

    private void OnDrawGizmosSelected()
    {
        if (!enableHullCollision) return;
        Gizmos.color = new Color(1f, 0.85f, 0f, 0.65f);
        Gizmos.DrawWireSphere(transform.TransformPoint(hullCenterOffset), Mathf.Max(0.2f, hullCollisionRadius));
    }
}