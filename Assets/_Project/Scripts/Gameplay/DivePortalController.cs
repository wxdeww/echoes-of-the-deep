using System.Collections;
using UnityEngine;

public class DivePortalController : MonoBehaviour
{
    public static DivePortalController Instance { get; private set; }

    [Header("Визуал и свет портала")]
    [Tooltip("Дочерний объект Portal_Visual (включится после сбора всех кристаллов)")]
    public GameObject portalVisualObject;
    public Light portalLight;
    public float closedLightIntensity = 1.5f;
    public float openLightIntensity = 22f;
    [Tooltip("Яркость вспышки в момент втягивания в портал")]
    public float flashLightIntensity = 80f;

    [Header("Близкий вход и быстрое втягивание (голубая сфера при выделении)")]
    public Transform entryCenter;
    [Tooltip("Срабатывает только когда игрок подплыл вплотную к порталу (4–5.5 м)")]
    public float entryRadius = 4.5f;
    [Tooltip("Короткое втягивание со вспышкой перед переходом в 03_Atlantis")]
    public float pullDuration = 0.55f;
    [Tooltip("Короткий толчок кресла FutuRift назад при втягивании")]
    public float launchChairPitch = -5f;

    [Header("Сколько кристаллов нужно (0 = автоматически посчитать все кристаллы в 02_Dive)")]
    public int requiredCrystals = 0;

    [Header("Звук открытия и входа (опционально)")]
    public AudioSource portalAudio;
    public AudioClip portalOpenClip;
    public AudioClip portalEnterClip;

    private SubmarineController _submarine;
    private int _totalRequired;
    private int _collectedCount;
    private bool _isPortalOpen;
    private bool _transitionStarted;
    private float _nextLockedHintTime;
    private Vector3 _baseVisualScale = Vector3.one;

    private void Awake()
    {
        Instance = this;
        if (portalVisualObject != null)
            _baseVisualScale = portalVisualObject.transform.localScale;
    }

    private void Start()
    {
        _submarine = FindFirstObjectByType<SubmarineController>();

        if (requiredCrystals > 0)
        {
            _totalRequired = requiredCrystals;
        }
        else
        {
            var crystalsInScene = FindObjectsByType<DiveCrystalVisual>(FindObjectsSortMode.None);
            _totalRequired = Mathf.Max(1, crystalsInScene.Length);
        }

        if (portalVisualObject != null)
            portalVisualObject.SetActive(false);

        if (portalLight != null)
            portalLight.intensity = closedLightIntensity;
    }

    public void NotifyCrystalCollected(DiveCrystalVisual crystal)
    {
        if (_isPortalOpen) return;

        _collectedCount++;

        if (_collectedCount >= _totalRequired)
        {
            OpenPortal();
        }
        else
        {
            CockpitDashboardUI.Instance?.SetScanInfo(
                $"<color=#38E8FF><b>КРИСТАЛЛЫ: {_collectedCount} / {_totalRequired}</b></color>\nСоберите остальные, чтобы открыть врата!"
            );
        }
    }

    private void OpenPortal()
    {
        _isPortalOpen = true;

        if (portalVisualObject != null)
            portalVisualObject.SetActive(true);

        if (portalLight != null)
            portalLight.intensity = openLightIntensity;

        if (portalAudio != null && portalOpenClip != null)
            portalAudio.PlayOneShot(portalOpenClip);

        FutuRiftBridge.Instance?.TriggerShake(3f, 1f);
        HapticsManager.Instance?.PlayScanComplete();

        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#4CFF9A><b>ВРАТА АТЛАНТИДЫ ОТКРЫТЫ!</b></color>\nПодплывите к бирюзовому порталу!"
        );
    }

    private void Update()
    {
        if (_transitionStarted) return;

        if (_submarine == null)
        {
            _submarine = FindFirstObjectByType<SubmarineController>();
            if (_submarine == null) return;
        }

        float dist = Vector3.Distance(_submarine.transform.position, GetPortalCenter());
        if (dist > entryRadius) return;

        if (!_isPortalOpen)
        {
            if (Time.time >= _nextLockedHintTime)
            {
                _nextLockedHintTime = Time.time + 2.5f;
                CockpitDashboardUI.Instance?.SetScanInfo(
                    $"<color=#FFD166><b>ПОРТАЛ ЗАКРЫТ</b></color>\nСоберите все кристаллы: {_collectedCount} / {_totalRequired}"
                );
            }
            return;
        }

        _transitionStarted = true;
        StartCoroutine(PullAndFlashRoutine());
    }

    private IEnumerator PullAndFlashRoutine()
    {
        _submarine?.SetControlsLocked(true);

        if (portalAudio != null && portalEnterClip != null)
            portalAudio.PlayOneShot(portalEnterClip);

        HapticsManager.Instance?.PlayPortalLaunch();
        FutuRiftBridge.Instance?.TriggerShake(4f, pullDuration);
        FutuRiftBridge.Instance?.SetBaseTarget(launchChairPitch, 0f);

        CockpitDashboardUI.Instance?.SetScanInfo(
            "<color=#4CFF9A><b>ПЕРЕХОД В АТЛАНТИДУ...</b></color>"
        );

        // Короткое втягивание к центру и вспышка света БЕЗ насильного поворота VR-кабины
        if (_submarine != null)
        {
            Vector3 startPos = _submarine.transform.position;
            Vector3 targetPos = GetPortalCenter();

            float duration = Mathf.Max(0.15f, pullDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float easeIn = t * t;

                _submarine.transform.position = Vector3.Lerp(startPos, targetPos, easeIn);

                if (portalLight != null)
                    portalLight.intensity = Mathf.Lerp(openLightIntensity, flashLightIntensity, easeIn);

                if (portalVisualObject != null)
                    portalVisualObject.transform.localScale = Vector3.Lerp(_baseVisualScale, _baseVisualScale * 1.45f, easeIn);

                yield return null;
            }
        }

        // Голубо-белая вспышка и загрузка 03_Atlantis в GameFlowManager
        GameFlowManager.Instance?.EnterAtlantisFromDive();
    }

    private Vector3 GetPortalCenter()
    {
        return entryCenter != null ? entryCenter.position : transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.95f, 1f, 0.65f);
        Gizmos.DrawWireSphere(GetPortalCenter(), entryRadius);
    }
}