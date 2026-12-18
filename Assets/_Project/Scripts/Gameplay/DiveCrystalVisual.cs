using System.Collections;
using UnityEngine;
using TactSuitIntegration;

public class DiveCrystalVisual : MonoBehaviour
{
    [Header("Ссылки внутри кристалла")]
    [Tooltip("MeshRenderer самой модели кристалла")]
    public Renderer crystalRenderer;
    [Tooltip("Point Light для свечения маяком в тумане")]
    public Light crystalLight;

    [Header("Контактный сбор (зелёная сфера при выделении)")]
    [Tooltip("На каком расстоянии от центра кристалла батискаф его подбирает")]
    public float pickupRadius = 5.0f;
    [Tooltip("Если включено — кристалл плавно исчезает после сбора")]
    public bool hideAfterCollect = true;

    [Header("Анимация и свечение")]
    [ColorUsage(false, true)]
    public Color idleEmission = new Color(0.15f, 1.8f, 2.2f);
    public float spinSpeed = 45f;
    public float bobAmplitude = 0.35f;
    public float bobSpeed = 1.8f;

    [Header("Отклик при сборе")]
    public float chairShakeIntensity = 1.8f;
    [Range(0f, 1f)] public float suitPulseIntensity = 0.45f;

    public bool IsCollected { get; private set; }

    private SubmarineController _submarine;
    private MaterialPropertyBlock _propBlock;
    private Vector3 _baseLocalPos;
    private float _bobPhase;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        _propBlock = new MaterialPropertyBlock();
        _bobPhase = Random.Range(0f, Mathf.PI * 2f);

        if (crystalRenderer != null)
        {
            _baseLocalPos = crystalRenderer.transform.localPosition;
            crystalRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorId, idleEmission);
            crystalRenderer.SetPropertyBlock(_propBlock);
        }
    }

    private void Start()
    {
        _submarine = FindFirstObjectByType<SubmarineController>();
    }

    private void Update()
    {
        if (IsCollected) return;

        // Вращение и лёгкое парение кристалла
        if (crystalRenderer != null)
        {
            Vector3 center = crystalRenderer.bounds.center;
            crystalRenderer.transform.RotateAround(center, Vector3.up, spinSpeed * Time.deltaTime);

            Vector3 pos = crystalRenderer.transform.localPosition;
            pos.y = _baseLocalPos.y + Mathf.Sin(Time.time * bobSpeed + _bobPhase) * bobAmplitude;
            crystalRenderer.transform.localPosition = pos;

            if (crystalLight != null)
                crystalLight.transform.position = crystalRenderer.bounds.center;
        }

        if (_submarine == null)
        {
            _submarine = FindFirstObjectByType<SubmarineController>();
            if (_submarine == null) return;
        }

        Vector3 pickupCenter = GetPickupCenter();
        if (Vector3.Distance(_submarine.transform.position, pickupCenter) <= pickupRadius)
        {
            Collect();
        }
    }

    private void Collect()
    {
        IsCollected = true;

        AudioManager.Instance?.PlayScanComplete();
        HapticsManager.Instance?.PlayScanComplete();

        if (chairShakeIntensity > 0f)
            FutuRiftBridge.Instance?.TriggerShake(chairShakeIntensity, 0.25f);

        if (suitPulseIntensity > 0f)
            TactSuitHaptics.Instance?.PlayPulse(suitPulseIntensity, 0.2f, TactSuitHaptics.Side.Front);

        GameFlowManager.Instance?.AddCrystal();
        DivePortalController.Instance?.NotifyCrystalCollected(this);

        if (hideAfterCollect)
            StartCoroutine(DisappearRoutine());
    }

    private IEnumerator DisappearRoutine()
    {
        float duration = 0.28f;
        float elapsed = 0f;

        Transform visualRoot = crystalRenderer != null ? crystalRenderer.transform : transform;
        Vector3 startScale = visualRoot.localScale;
        float startLight = crystalLight != null ? crystalLight.intensity : 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            visualRoot.localScale = Vector3.Lerp(startScale, Vector3.zero, t);
            if (crystalLight != null)
                crystalLight.intensity = Mathf.Lerp(startLight, 0f, t);
            yield return null;
        }

        if (crystalRenderer != null)
            crystalRenderer.gameObject.SetActive(false);
        if (crystalLight != null)
            crystalLight.enabled = false;
    }

    private Vector3 GetPickupCenter()
    {
        return crystalRenderer != null ? crystalRenderer.bounds.center : transform.position;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.25f, 1f, 0.55f, 0.7f);
        Gizmos.DrawWireSphere(GetPickupCenter(), pickupRadius);
    }
}