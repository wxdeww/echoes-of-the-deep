using UnityEngine;

[RequireComponent(typeof(ScannableTarget))]
public class ObeliskVisual : MonoBehaviour
{
    [Header("Ссылки внутри обелиска")]
    [Tooltip("Корень всего обелиска (если пусто — возьмётся родительский объект)")]
    public Transform obeliskRoot;
    [Tooltip("Меш кристалла сверху обелиска")]
    public Renderer crystalRenderer;
    [Tooltip("Point Light внутри кристалла")]
    public Light crystalLight;
    [Tooltip("LineRenderer луча в Ктулху (на объекте Beam_To_Boss)")]
    public LineRenderer beamToBoss;

    [Header("Внешний вид зарядки и луча")]
    [ColorUsage(false, true)]
    public Color idleEmission = new Color(0.25f, 0.02f, 0.02f);
    [ColorUsage(false, true)]
    public Color chargedEmission = new Color(3.0f, 0.25f, 0.2f);
    public float crystalSpinSpeed = 45f;
    public float beamWidth = 0.28f;

    public bool IsCharged { get; private set; }
    public Transform RootTransform => obeliskRoot != null ? obeliskRoot : (transform.parent != null ? transform.parent : transform);

    private ScannableTarget _target;
    private MaterialPropertyBlock _propBlock;
    private Transform _bossHitPoint;
    private float _charge01;
    private bool _overcharged;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        _target = GetComponent<ScannableTarget>();
        _propBlock = new MaterialPropertyBlock();

        if (beamToBoss != null)
        {
            beamToBoss.useWorldSpace = true;
            beamToBoss.positionCount = 2;
            beamToBoss.enabled = false;
        }

        ApplyVisuals(0f);
    }

    public void SetBossHitPoint(Transform targetPoint)
    {
        _bossHitPoint = targetPoint;
    }

    public void SetChargeProgress(float progress01)
    {
        if (IsCharged) return;
        _charge01 = Mathf.Clamp01(progress01);
        ApplyVisuals(_charge01);
    }

    public void SetOvercharge(bool active)
    {
        _overcharged = active;
    }

    private void Update()
    {
        if (crystalRenderer != null)
        {
            float spin = crystalSpinSpeed * (IsCharged ? 2.5f : (1f + _charge01 * 2f));
            crystalRenderer.transform.Rotate(Vector3.up, spin * Time.deltaTime, Space.World);
            transform.position = crystalRenderer.bounds.center;
            if (crystalLight != null) crystalLight.transform.position = crystalRenderer.bounds.center;
            if (beamToBoss != null) beamToBoss.transform.position = crystalRenderer.bounds.center;
        }

        if (!IsCharged && _target != null && _target.IsScanned)
        {
            IsCharged = true;
            _charge01 = 1f;
            ApplyVisuals(1f);

            if (beamToBoss != null)
                beamToBoss.enabled = true;

            AbyssBossController.Instance?.NotifyObeliskCharged(this);
        }

        if (IsCharged && beamToBoss != null && _bossHitPoint != null)
        {
            beamToBoss.SetPosition(0, beamToBoss.transform.position);
            beamToBoss.SetPosition(1, _bossHitPoint.position);

            float mult = _overcharged ? 2.4f : 1f;
            float pulse = 1f + 0.18f * Mathf.Sin(Time.time * (_overcharged ? 28f : 14f));
            float w = beamWidth * mult * pulse;
            beamToBoss.startWidth = w;
            beamToBoss.endWidth = w * 1.4f;
        }
    }

    private void ApplyVisuals(float t)
    {
        if (crystalRenderer != null)
        {
            crystalRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(EmissionColorId, Color.Lerp(idleEmission, chargedEmission, t));
            crystalRenderer.SetPropertyBlock(_propBlock);
        }

        if (crystalLight != null)
            crystalLight.intensity = Mathf.Lerp(2.5f, 14f, t);
    }
}