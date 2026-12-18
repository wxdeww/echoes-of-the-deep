using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum GamePhase
{
    Menu,
    Dive,
    Atlantis,
    Abyss,
    Victory,
    GameOver
}

public class GameFlowManager : MonoBehaviour
{
    public static GameFlowManager Instance { get; private set; }

    [Header("Ссылки")]
    [SerializeField] private SubmarineController submarine;

    [Header("Цели и прогресс")]
    [SerializeField] private int maxCrystals = 5;
    [SerializeField] private int maxObelisks = 4;

    [Header("Скорость затемнения переходов (сек)")]
    [SerializeField] private float fadeOutDuration = 0.45f;
    [SerializeField] private float fadeInDuration = 0.55f;

    [Header("Аддитивные сцены (Build Profiles -> Scene List)")]
    [SerializeField] private bool useAdditiveScenes = true;
    [SerializeField] private string coreSceneName = "00_Core";
    [SerializeField] private string stationSceneName = "01_Station";
    [SerializeField] private string diveSceneName = "02_Dive";
    [SerializeField] private string atlantisSceneName = "03_Atlantis";
    [SerializeField] private string abyssSceneName = "04_Abyss";

    [Header("Тайминги завершения игры (Рис. 2.11)")]
    [SerializeField] private float gameOverBlackHoldSeconds = 3f;
    [SerializeField] private float victoryWhiteHoldSeconds = 1.5f;

    public GamePhase CurrentPhase { get; private set; } = GamePhase.Menu;
    public int CrystalsCollected { get; private set; }
    public int ObelisksCharged { get; private set; }
    public float AtlantisPercent { get; private set; }
    public bool IsTransitioning => _transitionRoutine != null;
    public string CurrentEnvironmentScene { get; private set; }

    private Coroutine _transitionRoutine;
    private Vector3 _initialSubPos;
    private Quaternion _initialSubRot;
    private float _sessionStartTime;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (submarine != null)
        {
            _initialSubPos = submarine.transform.position;
            _initialSubRot = submarine.transform.rotation;
        }
    }

    private void Start()
    {
        DetectLoadedEnvironmentScene();
        EnterMenuImmediate();

        if (useAdditiveScenes && string.IsNullOrEmpty(CurrentEnvironmentScene))
            _transitionRoutine = StartCoroutine(LoadInitialStationRoutine());
    }

    private void Update()
    {
        if (CurrentPhase == GamePhase.Menu || CockpitDashboardUI.Instance == null)
            return;

        float hp = SubmarineHealth.Instance != null ? SubmarineHealth.Instance.CurrentHp : 100f;
        float depth = submarine != null ? submarine.CurrentDepthMeters : 0f;

        CockpitDashboardUI.Instance.UpdateTelemetry(
            GetPhaseDisplayName(CurrentPhase),
            hp,
            CrystalsCollected,
            maxCrystals,
            depth,
            AtlantisPercent,
            ObelisksCharged
        );
    }

    public void StartDiveFromMenu()
    {
        if (CurrentPhase != GamePhase.Menu || IsTransitioning) return;
        _sessionStartTime = Time.time;
        SwitchPhase(GamePhase.Dive, playPortalEffect: true);
    }

    /// <summary>Вызывается из DivePortalController, когда игрок влетает в открытый портал в конце 02_Dive</summary>
    public void EnterAtlantisFromDive()
    {
        if (CurrentPhase != GamePhase.Dive || IsTransitioning) return;
        SwitchPhase(GamePhase.Atlantis, playPortalEffect: true);
    }

    public void SwitchPhase(GamePhase nextPhase, bool playPortalEffect = false)
    {
        // Блок-схема Рис. 2.2: "Переход уже идет? -> Да -> Конец"
        if (IsTransitioning)
        {
            Debug.LogWarning($"[GameFlowManager] Переход уже выполняется. Запрос на {nextPhase} проигнорирован.");
            return;
        }

        _transitionRoutine = StartCoroutine(PhaseTransitionRoutine(nextPhase, playPortalEffect));
    }

    public void AddCrystal()
    {
        CrystalsCollected = Mathf.Min(maxCrystals, CrystalsCollected + 1);
        AudioManager.Instance?.PlayCrystalPickup();
        CockpitDashboardUI.Instance?.SetScanInfo($"КРИСТАЛЛ СОБРАН ({CrystalsCollected} / {maxCrystals})");
    }

    public void AddAtlantisProgress(float deltaPercent)
    {
        AtlantisPercent = Mathf.Clamp(AtlantisPercent + deltaPercent, 0f, 100f);
    }

    public void ChargeObelisk()
    {
        ObelisksCharged = Mathf.Min(maxObelisks, ObelisksCharged + 1);
        CockpitDashboardUI.Instance?.SetScanInfo($"ОБЕЛИСК ЗАРЯЖЕН ({ObelisksCharged} / {maxObelisks})");

        // Если в 04_Abyss активен AbyssBossController, он сам проведёт 3-секундный финал и вызовет TriggerVictory()
        if (ObelisksCharged >= maxObelisks && CurrentPhase == GamePhase.Abyss && AbyssBossController.Instance == null)
            TriggerVictory();
    }

    public void TriggerCthulhuAttack(float damage = 20f)
    {
        HapticsManager.Instance?.PlayCthulhuAttack(1.2f);
        FutuRiftBridge.Instance?.TriggerShake(7f, 1.4f);
        SubmarineHealth.Instance?.TakeDamage(damage, impactPitch: 12f, impactRoll: -14f);
        CockpitDashboardUI.Instance?.SetScanInfo("<color=#FF4C4C>АТАКА КТУЛХУ! УДЕРЖИВАЙТЕ КУРС!</color>");
    }

    public void TriggerVictory()
    {
        if (CurrentPhase == GamePhase.Victory || IsTransitioning) return;
        SaveRecord(victory: true);
        SwitchPhase(GamePhase.Victory, playPortalEffect: true);
    }

    public void TriggerGameOver()
    {
        if (CurrentPhase == GamePhase.GameOver || IsTransitioning) return;
        SaveRecord(victory: false);
        SwitchPhase(GamePhase.GameOver, playPortalEffect: false);
    }

    /// <summary>Аварийный сброс (клавиша 0): мгновенно останавливает FutuRift и bHaptics и возвращает в 01_Station</summary>
    public void ResetToMenu()
    {
        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        submarine?.SetYawOnlyMode(false);
        CockpitDashboardUI.Instance?.ResetFadeImmediate();
        FutuRiftBridge.Instance?.EmergencyStop();
        HapticsManager.Instance?.StopAll();
        ResetProgressValues();
        ResetSubmarineTransform(null);
        EnterMenuImmediate();

        if (useAdditiveScenes && !string.Equals(CurrentEnvironmentScene, stationSceneName, StringComparison.OrdinalIgnoreCase))
            _transitionRoutine = StartCoroutine(ForceLoadStationRoutine());
    }

    private void EnterMenuImmediate()
    {
        CurrentPhase = GamePhase.Menu;
        submarine?.SetControlsLocked(true);

        string recordsText = LeaderboardStorage.Instance != null
            ? LeaderboardStorage.Instance.GetFormattedTable()
            : PlayerPrefs.GetString("LastDiveRecord", "1. ЭКИПАЖ-01 — 420 м\n2. Нет новых записей");

        CockpitDashboardUI.Instance?.ShowMenuState(recordsText);
    }

    private void ResetProgressValues()
    {
        SubmarineHealth.Instance?.ResetHealth();
        CrystalsCollected = 0;
        ObelisksCharged = 0;
        AtlantisPercent = 0f;
        submarine?.SetDepthDirect(15f);
    }

    private IEnumerator LoadInitialStationRoutine()
    {
        submarine?.SetControlsLocked(true);
        bool loaded = false;
        yield return LoadEnvironmentAdditiveRoutine(stationSceneName, result => loaded = result);

        if (loaded)
        {
            Scene stationScene = SceneManager.GetSceneByName(stationSceneName);
            ResetSubmarineTransform(stationScene);
        }

        _transitionRoutine = null;
    }

    private IEnumerator ForceLoadStationRoutine()
    {
        yield return SwitchAdditiveSceneRoutine(stationSceneName, _ => { });
        Scene stationScene = SceneManager.GetSceneByName(stationSceneName);
        if (stationScene.IsValid() && stationScene.isLoaded)
            ResetSubmarineTransform(stationScene);
        _transitionRoutine = null;
    }

    private IEnumerator PhaseTransitionRoutine(GamePhase nextPhase, bool playPortalEffect)
    {
        // 1. Блокировка ввода
        submarine?.SetControlsLocked(true);
        CockpitDashboardUI.Instance?.StopActiveFlash();

        // Сценарий ПОРАЖЕНИЯ (Рис. 2.11): красная вспышка -> Fade to Black (3 сек) -> сброс в 01_Station
        if (nextPhase == GamePhase.GameOver)
        {
            CurrentPhase = GamePhase.GameOver;
            HapticsManager.Instance?.PlayHullDestroyed();
            FutuRiftBridge.Instance?.EmergencyStop();
            CockpitDashboardUI.Instance?.SetScanInfo("<color=#FF3B3B>КОРПУС РАЗРУШЕН</color>");

            Color redFlash = new Color(0.85f, 0.05f, 0.05f, 1f);
            if (CockpitDashboardUI.Instance != null)
            {
                yield return CockpitDashboardUI.Instance.FadeRoutine(redFlash, 0.75f, 0.2f);
                yield return CockpitDashboardUI.Instance.FadeRoutine(Color.black, 1f, fadeOutDuration);
            }

            yield return new WaitForSecondsRealtime(gameOverBlackHoldSeconds);

            if (useAdditiveScenes)
                yield return SwitchAdditiveSceneRoutine(stationSceneName, _ => { });

            HapticsManager.Instance?.StopAll();
            ResetProgressValues();
            ResetSubmarineTransform(GetLoadedScene(stationSceneName));
            EnterMenuImmediate();

            if (CockpitDashboardUI.Instance != null)
                yield return CockpitDashboardUI.Instance.FadeRoutine(Color.black, 0f, fadeInDuration);

            _transitionRoutine = null;
            yield break;
        }

        // Сценарий ПОБЕДЫ (Рис. 2.11): тряска -> Fade to White -> возврат в тихую кабину 01_Station
        if (nextPhase == GamePhase.Victory)
        {
            CurrentPhase = GamePhase.Victory;
            if (playPortalEffect)
            {
                HapticsManager.Instance?.PlayPortalLaunch();
                FutuRiftBridge.Instance?.TriggerShake(8f, 1.5f);
            }
            CockpitDashboardUI.Instance?.SetScanInfo("ПОБЕДА! ПОРТАЛ ОТКРЫТ!");

            if (CockpitDashboardUI.Instance != null)
                yield return CockpitDashboardUI.Instance.FadeRoutine(Color.white, 1f, fadeOutDuration);

            FutuRiftBridge.Instance?.EmergencyStop();
            HapticsManager.Instance?.StopAll();
            yield return new WaitForSecondsRealtime(victoryWhiteHoldSeconds);

            if (useAdditiveScenes)
                yield return SwitchAdditiveSceneRoutine(stationSceneName, _ => { });

            ResetProgressValues();
            ResetSubmarineTransform(GetLoadedScene(stationSceneName));
            EnterMenuImmediate();

            if (CockpitDashboardUI.Instance != null)
                yield return CockpitDashboardUI.Instance.FadeRoutine(Color.white, 0f, fadeInDuration);

            _transitionRoutine = null;
            yield break;
        }

        // Обычный переход между локациями (Рис. 2.2)
        bool isPortalLaunchFromStation = CurrentPhase == GamePhase.Menu && nextPhase == GamePhase.Dive;
        bool isPortalToAtlantis = CurrentPhase == GamePhase.Dive && nextPhase == GamePhase.Atlantis && playPortalEffect;

        if (playPortalEffect)
        {
            HapticsManager.Instance?.PlayPortalLaunch();
            FutuRiftBridge.Instance?.TriggerShake(3.0f, 1.8f);
        }

        // Анимация запуска из 01_Station: включается свет, портал вспыхивает, батискаф влетает внутрь
        if (isPortalLaunchFromStation && submarine != null)
        {
            CockpitDashboardUI.Instance?.SetCabinLighting(workingMode: true);
            CockpitDashboardUI.Instance?.SetScanInfo("ПОРТАЛ АКТИВИРОВАН\nВХОД В ПРОСТРАНСТВЕННЫЙ ПРОКОЛ...");
            StationPortalVisual.Instance?.ActivatePortal();
            FutuRiftBridge.Instance?.SetBaseTarget(-6f, 0f); // лёгкое вжимание в кресло от ускорения

            Vector3 startPos = submarine.transform.position;
            Vector3 targetPos = StationPortalVisual.Instance != null
                ? StationPortalVisual.Instance.EntryPosition
                : startPos + submarine.transform.forward * 20f;

            float flyDuration = 1.6f;
            float elapsed = 0f;
            while (elapsed < flyDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / flyDuration);
                float easeIn = t * t; // плавный старт и быстрый влёт в центр портала
                submarine.transform.position = Vector3.Lerp(startPos, targetPos, easeIn);
                yield return null;
            }
        }

        Color transitionColor = (isPortalLaunchFromStation || isPortalToAtlantis)
            ? new Color(0.75f, 0.95f, 1f, 1f) // яркая голубо-белая вспышка входа в портал
            : Color.black;

        if (CockpitDashboardUI.Instance != null)
            yield return CockpitDashboardUI.Instance.FadeRoutine(transitionColor, 1f, fadeOutDuration);

        string targetScene = GetSceneNameForPhase(nextPhase);
        bool sceneReady = true;

        if (useAdditiveScenes && !string.IsNullOrEmpty(targetScene))
            yield return SwitchAdditiveSceneRoutine(targetScene, result => sceneReady = result);

        // Ветка "Новая сцена загружена? -> Да": обновляем состояние игры
        if (sceneReady)
        {
            CurrentPhase = nextPhase;
            ResetSubmarineTransform(GetLoadedScene(targetScene));

            switch (nextPhase)
            {
                case GamePhase.Menu:
                    ResetProgressValues();
                    EnterMenuImmediate();
                    break;
                case GamePhase.Dive:
                    _sessionStartTime = Time.time;
                    CrystalsCollected = 0;
                    SubmarineHealth.Instance?.ResetHealth();
                    CockpitDashboardUI.Instance?.SetCabinLighting(workingMode: true);
                    submarine?.SetDepthDirect(50f);
                    CockpitDashboardUI.Instance?.SetScanInfo("ПОГРУЖЕНИЕ НАЧАТО\nДержите курс в расщелину");
                    break;
                case GamePhase.Atlantis:
                    CockpitDashboardUI.Instance?.SetCabinLighting(workingMode: true);
                    submarine?.SetDepthDirect(450f);
                    CockpitDashboardUI.Instance?.SetScanInfo("ВХОД В АТЛАНТИДУ\nИспользуйте сонар и сканер");
                    break;
                case GamePhase.Abyss:
                    CockpitDashboardUI.Instance?.SetCabinLighting(workingMode: true);
                    submarine?.SetDepthDirect(880f);
                    CockpitDashboardUI.Instance?.SetScanInfo("БЕЗДНА\nЗарядите 4 обелиска!");
                    break;
            }
        }
        else
        {
            // Ветка ошибки (Рис. 2.2): старая сцена и текущая фаза сохранены
            CockpitDashboardUI.Instance?.SetScanInfo($"<color=#FF9933>СБОЙ ЗАГРУЗКИ: {targetScene}</color>");
        }

        // Fade In и разблокировка ввода
        if (CockpitDashboardUI.Instance != null)
            yield return CockpitDashboardUI.Instance.FadeRoutine(transitionColor, 0f, fadeInDuration);

        bool canDrive = CurrentPhase == GamePhase.Dive || CurrentPhase == GamePhase.Atlantis;
        submarine?.SetControlsLocked(!canDrive);
        _transitionRoutine = null;
    }

    private IEnumerator SwitchAdditiveSceneRoutine(string targetSceneName, Action<bool> onResult)
    {
        if (string.Equals(targetSceneName, coreSceneName, StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError("[GameFlowManager] Попытка загрузить 00_Core как сцену окружения заблокирована.");
            onResult?.Invoke(false);
            yield break;
        }

        string previousScene = CurrentEnvironmentScene;
        bool loadSuccess = false;

        yield return LoadEnvironmentAdditiveRoutine(targetSceneName, result => loadSuccess = result);

        if (loadSuccess)
        {
            if (!string.IsNullOrEmpty(previousScene)
                && !string.Equals(previousScene, targetSceneName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(previousScene, coreSceneName, StringComparison.OrdinalIgnoreCase))
            {
                Scene oldScene = SceneManager.GetSceneByName(previousScene);
                if (oldScene.IsValid() && oldScene.isLoaded)
                {
                    AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(oldScene);
                    if (unloadOp != null)
                    {
                        while (!unloadOp.isDone)
                            yield return null;
                    }
                }
            }

            CurrentEnvironmentScene = targetSceneName;
            Debug.Log($"[GameFlowManager] Аддитивный переход завершён: {previousScene ?? "none"} -> {targetSceneName}");
            onResult?.Invoke(true);
        }
        else
        {
            Debug.LogError($"[GameFlowManager] Сбой загрузки '{targetSceneName}'. Старая сцена '{previousScene}' сохранена.");
            onResult?.Invoke(false);
        }
    }

    private IEnumerator LoadEnvironmentAdditiveRoutine(string targetSceneName, Action<bool> onResult)
    {
        Scene existing = SceneManager.GetSceneByName(targetSceneName);
        if (existing.IsValid() && existing.isLoaded)
        {
            SceneManager.SetActiveScene(existing);
            CurrentEnvironmentScene = targetSceneName;
            onResult?.Invoke(true);
            yield break;
        }

        if (!Application.CanStreamedLevelBeLoaded(targetSceneName))
        {
            Debug.LogError($"[GameFlowManager] Сцена '{targetSceneName}' не добавлена в Build Profiles -> Scene List!");
            onResult?.Invoke(false);
            yield break;
        }

        AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Additive);
        if (loadOp == null)
        {
            onResult?.Invoke(false);
            yield break;
        }

        while (!loadOp.isDone)
            yield return null;

        Scene loaded = SceneManager.GetSceneByName(targetSceneName);
        if (loaded.IsValid() && loaded.isLoaded)
        {
            SceneManager.SetActiveScene(loaded);
            CurrentEnvironmentScene = targetSceneName;
            onResult?.Invoke(true);
        }
        else
        {
            onResult?.Invoke(false);
        }
    }

    private void ResetSubmarineTransform(Scene? loadedScene)
    {
        if (submarine == null) return;

        Transform spawnPoint = null;
        if (loadedScene.HasValue && loadedScene.Value.IsValid() && loadedScene.Value.isLoaded)
        {
            foreach (GameObject root in loadedScene.Value.GetRootGameObjects())
            {
                if (root.name == "Submarine_Spawn")
                {
                    spawnPoint = root.transform;
                    break;
                }
                Transform child = root.transform.Find("Submarine_Spawn");
                if (child != null)
                {
                    spawnPoint = child;
                    break;
                }
            }
        }

        if (spawnPoint != null)
        {
            submarine.transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
        }
        else
        {
            submarine.transform.SetPositionAndRotation(_initialSubPos, _initialSubRot);
        }

        if (submarine.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private void DetectLoadedEnvironmentScene()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.isLoaded && !string.Equals(s.name, coreSceneName, StringComparison.OrdinalIgnoreCase))
            {
                CurrentEnvironmentScene = s.name;
                return;
            }
        }
    }

    private static Scene? GetLoadedScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return null;
        Scene s = SceneManager.GetSceneByName(sceneName);
        return s.IsValid() && s.isLoaded ? s : (Scene?)null;
    }

    private string GetSceneNameForPhase(GamePhase phase) => phase switch
    {
        GamePhase.Menu => stationSceneName,
        GamePhase.Dive => diveSceneName,
        GamePhase.Atlantis => atlantisSceneName,
        GamePhase.Abyss => abyssSceneName,
        _ => stationSceneName
    };

    private void SaveRecord(bool victory)
    {
        float duration = _sessionStartTime > 0f ? Time.time - _sessionStartTime : 60f;

        if (LeaderboardStorage.Instance != null)
        {
            LeaderboardStorage.Instance.AddRecord(
                victory,
                duration,
                CrystalsCollected,
                Mathf.RoundToInt(AtlantisPercent)
            );
        }

        float depth = submarine != null ? submarine.CurrentDepthMeters : 0f;
        string outcome = victory ? "ПОБЕДА" : "ГИБЕЛЬ";
        string record = $"Последний заплыв: {outcome}\nГлубина: {depth:0} м | Кристаллы: {CrystalsCollected}";
        PlayerPrefs.SetString("LastDiveRecord", record);
        PlayerPrefs.Save();
    }

    private string GetPhaseDisplayName(GamePhase phase) => phase switch
    {
        GamePhase.Dive => "ФАЗА 1: ПОГРУЖЕНИЕ",
        GamePhase.Atlantis => "ФАЗА 2: АТЛАНТИДА",
        GamePhase.Abyss => "ФАЗА 3: БЕЗДНА",
        GamePhase.Victory => "МИССИЯ ВЫПОЛНЕНА",
        GamePhase.GameOver => "КОРПУС РАЗРУШЕН",
        _ => "МЕНЮ / СТАРТ"
    };

    [ContextMenu("Тест Рис. 2.2: Ошибка загрузки сцены")]
    private void TestMissingSceneError()
    {
        if (!Application.isPlaying || IsTransitioning) return;
        _transitionRoutine = StartCoroutine(TestMissingSceneRoutine());
    }

    private IEnumerator TestMissingSceneRoutine()
    {
        submarine?.SetControlsLocked(true);
        if (CockpitDashboardUI.Instance != null)
            yield return CockpitDashboardUI.Instance.FadeRoutine(Color.black, 1f, fadeOutDuration);

        yield return SwitchAdditiveSceneRoutine("99_Missing_Scene", _ => { });

        if (CockpitDashboardUI.Instance != null)
            yield return CockpitDashboardUI.Instance.FadeRoutine(Color.black, 0f, fadeInDuration);

        bool canDrive = CurrentPhase == GamePhase.Dive || CurrentPhase == GamePhase.Atlantis;
        submarine?.SetControlsLocked(!canDrive);
        _transitionRoutine = null;
    }
}