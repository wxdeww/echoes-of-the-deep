using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class AtlantisFinaleTrigger : MonoBehaviour
{
    public static AtlantisFinaleTrigger Instance { get; private set; }

    [Header("Точка запуска катсцены")]
    [Tooltip("Перетащи сюда WP_4_CircleCenter")]
    public Transform circleCenterPoint;
    [Tooltip("На каком расстоянии от WP_4_CircleCenter запускать катсцену")]
    public float triggerDistance = 1.8f;
    [Tooltip("Перетащи сюда центральную голову (чтобы батискаф точно знал, куда смотреть)")]
    public Transform centralHeadTarget;

    [Header("Озвучка")]
    [Tooltip("2D AudioSource (Spatial Blend = 0)")]
    public AudioSource voiceoverSource;
    [Tooltip("Аудиофайл с фразой «Алтарь тишины... Он проснулся»")]
    public AudioClip altarFinaleVoiceClip;

    [Header("5 голов (выключаются на старте)")]
    public GameObject[] allHeadGlowObjects = new GameObject[5];
    [Tooltip("Отдельно укажи центральную голову (HeadGlow_5)")]
    public GameObject centralHeadGlow;
    public AudioSource headActivateAudio;

    [Header("Портал в Бездну (как в 01_Station)")]
    [Tooltip("Светящаяся сфера/кольцо портала перед головами — в катсцене плавно вырастет из нуля")]
    public GameObject abyssPortalVisual;
    [Tooltip("Точка, в которую влетит батискаф (если пусто — полетит прямо в центр abyssPortalVisual)")]
    public Transform portalEntryPoint;
    public AudioSource awakeningRumbleAudio;

    [Header("Тайминги катсцены (подгони под длину своей озвучки)")]
    [Tooltip("Угол осмотра влево/вправо в градусах (для VR комфортно 22–30)")]
    public float lookPanAngle = 25f;
    [Tooltip("Сколько секунд смотрим налево")]
    public float panLeftDuration = 2.6f;
    [Tooltip("Сколько секунд ведём взгляд направо")]
    public float panRightDuration = 3.2f;
    [Tooltip("Сколько секунд возвращаемся на центральную голову (к словам «Они смотрят на нас»)")]
    public float panCenterDuration = 2.0f;
    [Tooltip("Пауза после вспышки глаз, пока раскрывается портал (к словам «Он проснулся»)")]
    public float portalOpenDuration = 2.2f;
    [Tooltip("Длительность рывка внутрь портала (в 01_Station — 1.6 сек)")]
    public float portalFlyDuration = 1.6f;

    private Transform _subRoot;
    private SubmarineController _subController;
    private AtlantisRailTour _railTour;
    private Vector3 _portalInitialScale = Vector3.one;
    private bool _cutsceneStarted;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        SceneManager.SetActiveScene(gameObject.scene);
        DynamicGI.UpdateEnvironment();
        SetGroupActive(allHeadGlowObjects, false);
        if (centralHeadGlow != null) centralHeadGlow.SetActive(false);

        if (abyssPortalVisual != null)
        {
            _portalInitialScale = abyssPortalVisual.transform.localScale;
            abyssPortalVisual.SetActive(false);
        }

        GameObject subObj = GameObject.Find("Submarine_Root");
        if (subObj != null)
        {
            _subRoot = subObj.transform;
            _subController = subObj.GetComponent<SubmarineController>();
        }

        _railTour = FindFirstObjectByType<AtlantisRailTour>();
    }

    private void Update()
    {
        if (_cutsceneStarted || circleCenterPoint == null) return;

        // Если Submarine_Root нашёлся не сразу
        if (_subRoot == null)
        {
            GameObject subObj = GameObject.Find("Submarine_Root");
            if (subObj != null)
            {
                _subRoot = subObj.transform;
                _subController = subObj.GetComponent<SubmarineController>();
            }
            return;
        }

        // Не запускаем, пока игра ещё в меню
        if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentPhase == GamePhase.Menu)
            return;

        float dist = Vector3.Distance(_subRoot.position, circleCenterPoint.position);
        if (dist <= triggerDistance)
        {
            _cutsceneStarted = true;
            StartCoroutine(RotundaFinaleCutscene());
        }
    }

    public void PlayVoiceLine(AudioClip clip)
    {
        if (voiceoverSource == null || clip == null) return;
        voiceoverSource.Stop();
        voiceoverSource.clip = clip;
        voiceoverSource.Play();
    }

    public void ActivateHead(GameObject headGlow)
    {
        if (headGlow == null) return;
        headGlow.SetActive(true);

        if (headActivateAudio != null)
            headActivateAudio.Play();

        FutuRiftBridge.Instance?.TriggerShake(1.5f, 0.4f);
    }

    private IEnumerator RotundaFinaleCutscene()
    {
        // 1. Отключаем рельсы и ручное управление, чтобы ничто не мешало катсцене
        if (_railTour != null) _railTour.enabled = false;
        if (_subController != null) _subController.SetControlsLocked(true);

        // Запускаем озвучку и текст на центральном экране
        PlayVoiceLine(altarFinaleVoiceClip);
        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FFD166><b>АЛТАРЬ ТИШИНЫ</b></color>\n<size=80%>В каменных лицах запечатаны голоса детей, чтобы усыпить Древнего...</size>"
        );

        // Вычисляем базовый поворот строго на центральную голову (без наклона вверх/вниз для комфорта VR)
        Quaternion centerRot = _subRoot.rotation;
        if (centralHeadTarget != null)
        {
            Vector3 lookDir = centralHeadTarget.position - _subRoot.position;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.01f)
                centerRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
        }

        Quaternion leftRot = centerRot * Quaternion.Euler(0f, -lookPanAngle, 0f);
        Quaternion rightRot = centerRot * Quaternion.Euler(0f, lookPanAngle, 0f);

        // 2. Плавный осмотр: налево -> направо -> фиксация на центральной голове
        yield return RotateSubSmooth(leftRot, panLeftDuration);
        yield return RotateSubSmooth(rightRot, panRightDuration);
        yield return RotateSubSmooth(centerRot, panCenterDuration);

        // 3. Кульминация: вспыхивают глаза всех голов (включая центральную), тревога и гул
        SetGroupActive(allHeadGlowObjects, true);
        if (centralHeadGlow != null) centralHeadGlow.SetActive(true);

        if (headActivateAudio != null) headActivateAudio.Play();
        if (awakeningRumbleAudio != null) awakeningRumbleAudio.Play();

        CockpitDashboardUI.Instance?.SetAlarm(true);
        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#FF3B3B><b>ОНИ СМОТРЯТ НА НАС...</b></color>\nОН ПРОСНУЛСЯ! ОТКРЫТ РАЗЛОМ В БЕЗДНУ!"
        );

        FutuRiftBridge.Instance?.TriggerShake(3.5f, portalOpenDuration);

        // 4. Раскрытие горизонтального разлома на полу под батискафом
        if (abyssPortalVisual != null)
        {
            abyssPortalVisual.SetActive(true);
            abyssPortalVisual.transform.localScale = Vector3.zero;

            float t = 0f;
            while (t < portalOpenDuration)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / portalOpenDuration));
                abyssPortalVisual.transform.localScale = _portalInitialScale * k;
                abyssPortalVisual.transform.Rotate(Vector3.up, 45f * Time.deltaTime, Space.Self);
                yield return null;
            }
            abyssPortalVisual.transform.localScale = _portalInitialScale;
        }
        else
        {
            yield return new WaitForSeconds(portalOpenDuration);
        }

        // 5. Провал вниз в разлом (VR-горизонт ровный, FutuRift даёт наклон погружения)
        HapticsManager.Instance?.PlayPortalLaunch();
        FutuRiftBridge.Instance?.SetBaseTarget(12f, 0f);
        FutuRiftBridge.Instance?.TriggerShake(5.5f, portalFlyDuration);

        Vector3 startPos = _subRoot.position;
        Vector3 targetPos = portalEntryPoint != null
            ? portalEntryPoint.position
            : startPos + Vector3.down * 4.5f;

        float elapsed = 0f;
        while (elapsed < portalFlyDuration)
        {
            elapsed += Time.deltaTime;
            float p = Mathf.Clamp01(elapsed / portalFlyDuration);
            float easeIn = p * p; // плавное начало затягивания и резкий провал вниз
            _subRoot.position = Vector3.Lerp(startPos, targetPos, easeIn);

            if (abyssPortalVisual != null)
                abyssPortalVisual.transform.Rotate(Vector3.up, 180f * Time.deltaTime, Space.Self);

            yield return null;
        }

        // Выключаем аварийку и запускаем переход в 04_Abyss
        CockpitDashboardUI.Instance?.SetAlarm(false);
        GameFlowManager.Instance?.SwitchPhase(GamePhase.Abyss, playPortalEffect: true);
    }
    private IEnumerator RotateSubSmooth(Quaternion targetRot, float duration)
    {
        Quaternion startRot = _subRoot.rotation;
        float safeDur = Mathf.Max(0.1f, duration);
        float elapsed = 0f;

        while (elapsed < safeDur)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDur));
            _subRoot.rotation = Quaternion.Slerp(startRot, targetRot, k);
            yield return null;
        }

        _subRoot.rotation = targetRot;
    }
    private static void SetGroupActive(GameObject[] objects, bool active)
    {
        if (objects == null) return;
        foreach (var obj in objects)
        {
            if (obj != null) obj.SetActive(active);
        }
    }
}