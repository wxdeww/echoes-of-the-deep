using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class AbyssBossController : MonoBehaviour
{
    public static AbyssBossController Instance { get; private set; }

    [Header("Босс Ктулху")]
    public Transform cthulhuRoot;
    [Tooltip("Точка на груди/голове Ктулху, куда бьют лучи обелисков")]
    public Transform cthulhuHitPoint;
    public float bobAmplitude = 1.4f;
    public float bobSpeed = 0.85f;

    [Header("4 обелиска и боевые щупальца")]
    public ObeliskVisual[] obelisks = new ObeliskVisual[4];
    [Tooltip("На сколько метров прятать обелиски под дно на старте")]
    public float obeliskHideDepth = 12f;
    public float obeliskRiseDuration = 3.2f;
    public AbyssTentacle[] attackTentacles;

    [Header("Поворот правым джойстиком и качка FutuRift")]
    [Tooltip("Максимальный угол поворота влево/вправо от центра (0 = свободный поворот на 360° как в Атлантиде)")]
    public float maxYawAngle = 60f;
    [Tooltip("Постоянная мягкая качка на глубинных течениях")]
    public float ambientSwayAmplitude = 2.5f;
    public float ambientSwaySpeed = 0.65f;

    [Header("Таймер и ритм атак")]
    public float battleTimeLimit = 90f;
    public float firstAttackDelay = 7f;
    public float minAttackInterval = 8f;
    public float maxAttackInterval = 12f;
    public float tentacleHitDamage = 20f;
    public float psionicHitDamage = 10f;

    [Header("Пост-обработка и туман (Abyss_GlobalVolume)")]
    public Volume abyssVolume;
    public Color normalFogColor = new Color(0.055f, 0.133f, 0.208f);
    public Color collapseFogColor = new Color(0.35f, 0.03f, 0.05f);

    [Header("Звук и озвучка ИИ (2D AudioSource)")]
    public AudioSource voiceoverSource;
    public AudioSource sfxSource;
    public AudioClip bossRoarClip;
    public AudioClip psionicBlastClip;
    public AudioClip obeliskRiseClip;
    public AudioClip voiceStartClip;
    public AudioClip voiceTentacleClip;
    public AudioClip voiceLowTimeClip;
    public AudioClip voiceVictoryClip;
    public AudioClip voiceCollapseClip;

    private SubmarineController _subController;
    private ChromaticAberration _chromatic;
    private Vignette _vignette;

    private Vector3 _bossBasePos;
    private float _remainingTime;
    private int _chargedCount;
    private float _nextAttackTime;
    private float _nextHudRefreshTime;
    private float _chromaticBoost;
    private bool _battleActive;
    private bool _battleEnded;
    private bool _lowTimeWarned;
    private int _attackCounter;
    private AbyssTentacle _lastAttackTentacle;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        SceneManager.SetActiveScene(gameObject.scene);
        DynamicGI.UpdateEnvironment();

        if (cthulhuRoot != null)
            _bossBasePos = cthulhuRoot.position;

        if (abyssVolume != null && abyssVolume.profile != null)
        {
            abyssVolume.profile.TryGet(out _chromatic);
            abyssVolume.profile.TryGet(out _vignette);
        }

        Transform hitTarget = cthulhuHitPoint != null ? cthulhuHitPoint : cthulhuRoot;
        foreach (var ob in obelisks)
        {
            if (ob != null) ob.SetBossHitPoint(hitTarget);
        }

        if (attackTentacles != null)
        {
            foreach (var t in attackTentacles)
            {
                if (t != null) t.autoTestLoop = false;
            }
        }

        GameObject spawnObj = FindObjectInThisScene("Submarine_Spawn");
        float? spawnYaw = spawnObj != null ? spawnObj.transform.eulerAngles.y : (float?)null;

        GameObject subObj = GameObject.Find("Submarine_Root");
        if (subObj != null)
        {
            _subController = subObj.GetComponent<SubmarineController>();
            if (_subController != null)
            {
                _subController.SetYawOnlyMode(
                    true,
                    maxYawAngle,
                    spawnYaw,
                    ambientSwayAmplitude,
                    ambientSwaySpeed
                );
            }
        }

        _remainingTime = battleTimeLimit;
        StartCoroutine(IntroAndBattleStartRoutine());
    }

    private void OnDestroy()
    {
        // Возвращаем обычное управление и левый рычаг при выходе из 04_Abyss
        if (_subController != null)
            _subController.SetYawOnlyMode(false);
    }

    private GameObject FindObjectInThisScene(string targetName)
    {
        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            if (root.name == targetName) return root;
            Transform child = root.transform.Find(targetName);
            if (child != null) return child.gameObject;
        }
        return null;
    }

    private IEnumerator IntroAndBattleStartRoutine()
    {
        Vector3[] targetPositions = new Vector3[obelisks.Length];
        for (int i = 0; i < obelisks.Length; i++)
        {
            if (obelisks[i] == null) continue;
            Transform root = obelisks[i].RootTransform;
            targetPositions[i] = root.position;
            root.position = targetPositions[i] + Vector3.down * obeliskHideDepth;
        }

        PlayVoice(voiceStartClip);
        PlaySfx(bossRoarClip);
        PlaySfx(obeliskRiseClip);

        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FF4C4C><b>ПРОБУЖДЕНИЕ ДРЕВНЕГО</b></color>\n<size=80%>Зарядите 4 обелиска сканером! Поворот — правым джойстиком.</size>"
        );

        FutuRiftBridge.Instance?.TriggerShake(4.5f, obeliskRiseDuration);
        HapticsManager.Instance?.PlayCthulhuAttack(0.85f);

        float elapsed = 0f;
        while (elapsed < obeliskRiseDuration)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / Mathf.Max(0.1f, obeliskRiseDuration)));

            for (int i = 0; i < obelisks.Length; i++)
            {
                if (obelisks[i] == null) continue;
                Transform root = obelisks[i].RootTransform;
                Vector3 startPos = targetPositions[i] + Vector3.down * obeliskHideDepth;
                root.position = Vector3.Lerp(startPos, targetPositions[i], k);
            }
            yield return null;
        }

        for (int i = 0; i < obelisks.Length; i++)
        {
            if (obelisks[i] != null)
                obelisks[i].RootTransform.position = targetPositions[i];
        }

        _battleActive = true;
        _nextAttackTime = Time.time + firstAttackDelay;
    }

    private void Update()
    {
        UpdateBossMotion();
        UpdatePostProcessingAndFog();

        if (!_battleActive || _battleEnded) return;

        UpdateBattleTimer();
        UpdateAttackScheduler();
    }

    private void UpdateBossMotion()
    {
        if (cthulhuRoot == null) return;

        float aggression = 1f + _chargedCount * 0.25f;
        float yOffset = Mathf.Sin(Time.time * bobSpeed * aggression) * bobAmplitude;
        Vector3 pos = _bossBasePos + Vector3.up * yOffset;

        if (_battleEnded && _chargedCount >= obelisks.Length)
            pos += Random.insideUnitSphere * 0.55f;

        cthulhuRoot.position = pos;
    }

    private void UpdateBattleTimer()
    {
        _remainingTime = Mathf.Max(0f, _remainingTime - Time.deltaTime);

        if (!_lowTimeWarned && _remainingTime <= 20f)
        {
            _lowTimeWarned = true;
            PlayVoice(voiceLowTimeClip);
            CockpitDashboardUI.Instance?.SetAlarm(true);
        }

        if (Time.time >= _nextHudRefreshTime)
        {
            _nextHudRefreshTime = Time.time + 0.5f;
            if (SonarAndScanner.Instance == null || !SonarAndScanner.Instance.IsActivelyScanning)
            {
                string color = _remainingTime <= 20f ? "#FF3B3B" : "#38E8FF";
                CockpitDashboardUI.Instance?.SetScanInfo(
                    $"<color={color}><b>ОБЕЛИСКИ: {_chargedCount} / {obelisks.Length}</b></color>\nКОЛЛАПС ЧЕРЕЗ: {_remainingTime:0} СЕК"
                );
            }
        }

        if (_remainingTime <= 0f)
        {
            _battleEnded = true;
            StartCoroutine(PsionicCollapseRoutine());
        }
    }

    private void UpdateAttackScheduler()
    {
        if (Time.time < _nextAttackTime) return;

        // Не запускаем новую атаку, пока текущее щупальце не закончит удар или отступление
        if (IsAnyTentacleAttacking()) return;

        _attackCounter++;

        // Псионический удар реже (каждая 4-я атака), чтобы чаще работали именно щупальца
        bool doPsionic = (_attackCounter % 4 == 0) || attackTentacles == null || attackTentacles.Length == 0;
        if (doPsionic)
        {
            ScheduleNextAttack(extraDelay: 1.4f);
            StartCoroutine(PsionicBlastRoutine());
        }
        else
        {
            TriggerRandomTentacleAttack();
        }
    }

    private bool IsAnyTentacleAttacking()
    {
        if (attackTentacles == null) return false;
        foreach (var t in attackTentacles)
        {
            if (t != null && t.IsAttacking)
                return true;
        }
        return false;
    }

    private void ScheduleNextAttack(float extraDelay = 0f)
    {
        // Чем больше обелисков заряжено, тем агрессивнее ритм
        float speedFactor = Mathf.Lerp(1f, 0.65f, _chargedCount / 4f);
        _nextAttackTime = Time.time + extraDelay + Random.Range(minAttackInterval, maxAttackInterval) * speedFactor;
    }

    private void TriggerRandomTentacleAttack()
    {
        var candidates = new List<AbyssTentacle>();
        foreach (var t in attackTentacles)
        {
            if (t != null && !t.IsAttacking)
                candidates.Add(t);
        }

        if (candidates.Count == 0) return;

        // Убираем прошлое щупальце, чтобы атаки чередовались рандомно, а не долбили в одну точку
        if (candidates.Count > 1 && _lastAttackTentacle != null)
            candidates.Remove(_lastAttackTentacle);

        AbyssTentacle chosen = candidates[Random.Range(0, candidates.Count)];
        _lastAttackTentacle = chosen;

        // Определяем сторону (или центр) для подсказки и наклона FutuRift
        float x = chosen.transform.position.x;
        string sideLabel;
        float hitRoll;
        if (Mathf.Abs(x) <= 3.0f)
        {
            sideLabel = "ПО ЦЕНТРУ";
            hitRoll = Random.value > 0.5f ? 10f : -10f;
        }
        else if (x < 0f)
        {
            sideLabel = "СЛЕВА";
            hitRoll = 16f;
        }
        else
        {
            sideLabel = "СПРАВА";
            hitRoll = -16f;
        }

        PlayVoice(voiceTentacleClip);
        CockpitDashboardUI.Instance?.SetScanInfo(
            $"<color=#FF4C4C><b>ЩУПАЛЬЦЕ {sideLabel}!</b></color>\nНАВЕДИТЕ СКАНЕР И ЗАЖМИТЕ TRIGGER!"
        );

        chosen.StartAttack(
            onHitPlayer: () =>
            {
                if (_battleEnded) return;
                _subController?.ApplyTemporaryTilt(7f, hitRoll, 0.45f);
                GameFlowManager.Instance?.TriggerCthulhuAttack(tentacleHitDamage);
                ScheduleNextAttack();
            },
            onRepelled: () =>
            {
                if (_battleEnded) return;
                CockpitDashboardUI.Instance?.SetScanInfo("<color=#4CFF9A>ЩУПАЛЬЦЕ ОТСТУПИЛО!</color>\nЗаряжайте обелиски!");
                HapticsManager.Instance?.PlayScanComplete();
                ScheduleNextAttack();
            }
        );
    }

    private IEnumerator PsionicBlastRoutine()
    {
        PlaySfx(psionicBlastClip);
        _chromaticBoost = 0.9f;

        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FF3B3B><b>ПСИОНИЧЕСКИЙ УДАР!</b></color>\nПОМЕХИ СИСТЕМ! УДЕРЖИВАЙТЕ ФОКУС!"
        );

        _subController?.ApplyTemporaryTilt(-14f, 0f, 0.6f);
        GameFlowManager.Instance?.TriggerCthulhuAttack(psionicHitDamage);

        yield return new WaitForSeconds(1.2f);
    }

    public void NotifyObeliskCharged(ObeliskVisual obelisk)
    {
        if (_battleEnded) return;

        _chargedCount++;
        PlaySfx(bossRoarClip);
        FutuRiftBridge.Instance?.TriggerShake(3.8f, 1.0f);

        if (_chargedCount >= obelisks.Length)
        {
            _battleEnded = true;
            StartCoroutine(VictoryClimaxRoutine());
        }
        else
        {
            _chromaticBoost = 0.55f;
        }
    }

    private IEnumerator VictoryClimaxRoutine()
    {
        _subController?.SetYawOnlyMode(false);
        _subController?.SetControlsLocked(true);

        if (attackTentacles != null)
        {
            foreach (var t in attackTentacles)
                t?.ForceRetreat();
        }

        foreach (var ob in obelisks)
            ob?.SetOvercharge(true);

        PlayVoice(voiceVictoryClip);
        PlaySfx(bossRoarClip);

        CockpitDashboardUI.Instance?.SetAlarm(false);
        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#4CFF9A><b>ВСЕ 4 ОБЕЛИСКА ЗАРЯЖЕНЫ!</b></color>\nЗАЛП СДЕРЖИВАНИЯ! ДРЕВНИЙ ПОВЕРЖЕН!"
        );

        FutuRiftBridge.Instance?.TriggerShake(9f, 3.0f);
        HapticsManager.Instance?.PlayCthulhuAttack(1.2f);

        yield return new WaitForSeconds(1.5f);
        HapticsManager.Instance?.PlayPortalLaunch();
        yield return new WaitForSeconds(1.5f);

        GameFlowManager.Instance?.TriggerVictory();
    }

    private IEnumerator PsionicCollapseRoutine()
    {
        _subController?.SetYawOnlyMode(false);
        _subController?.SetControlsLocked(true);

        PlayVoice(voiceCollapseClip);
        PlaySfx(psionicBlastClip);
        _chromaticBoost = 1.0f;

        CockpitDashboardUI.Instance?.SetAlarm(true);
        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FF2222><b>ПСИОНИЧЕСКИЙ КОЛЛАПС</b></color>\nНЕЙРОННАЯ СВЯЗЬ РАЗОРВАНА..."
        );

        FutuRiftBridge.Instance?.TriggerShake(8.5f, 2.0f);
        HapticsManager.Instance?.PlayCthulhuAttack(1.3f);

        yield return new WaitForSeconds(2.0f);

        CockpitDashboardUI.Instance?.SetAlarm(false);
        GameFlowManager.Instance?.TriggerGameOver();
    }

    private void UpdatePostProcessingAndFog()
    {
        _chromaticBoost = Mathf.MoveTowards(_chromaticBoost, 0f, Time.deltaTime * 0.7f);
        float danger01 = 1f - Mathf.Clamp01(_remainingTime / 25f);

        if (_chromatic != null)
            _chromatic.intensity.value = Mathf.Clamp01(0.06f + _chromaticBoost + danger01 * 0.25f);

        if (_vignette != null)
            _vignette.intensity.value = Mathf.Clamp01(0.25f + _chromaticBoost * 0.2f + danger01 * 0.15f);

        // В последние 25 секунд окрашиваем туман в красный, не мешая UnderwaterAtmosphereManager в остальное время
        if (RenderSettings.fog && danger01 > 0.01f)
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, collapseFogColor, danger01 * Time.deltaTime * 2f);
    }

    private void PlayVoice(AudioClip clip)
    {
        if (voiceoverSource == null || clip == null) return;
        voiceoverSource.Stop();
        voiceoverSource.clip = clip;
        voiceoverSource.Play();
    }

    private void PlaySfx(AudioClip clip)
    {
        if (sfxSource == null || clip == null) return;
        sfxSource.PlayOneShot(clip);
    }
}