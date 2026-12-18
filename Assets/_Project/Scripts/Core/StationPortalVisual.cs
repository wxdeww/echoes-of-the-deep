using UnityEngine;

public class StationPortalVisual : MonoBehaviour
{
    public static StationPortalVisual Instance { get; private set; }

    [Header("Точка влёта (пустой объект в центре проёма портала)")]
    [SerializeField] private Transform portalCenter;

    [Header("Визуал ядра (необязательно — создастся/усилится сам)")]
    [SerializeField] private Transform energyCore;
    [SerializeField] private Light portalLight;
    [SerializeField] private float idleLightIntensity = 1.5f;
    [SerializeField] private float activeLightIntensity = 12f;
    [SerializeField] private float activeSpinSpeed = 240f;

    private bool _isActivated;
    private Vector3 _initialCoreScale = Vector3.one;

    public Vector3 EntryPosition => portalCenter != null
        ? portalCenter.position
        : transform.position + Vector3.up * 3f;

    private void Awake()
    {
        Instance = this;
        if (energyCore != null)
            _initialCoreScale = energyCore.localScale;
        if (portalLight != null)
            portalLight.intensity = idleLightIntensity;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!_isActivated) return;

        if (energyCore != null)
        {
            energyCore.Rotate(Vector3.forward, activeSpinSpeed * Time.deltaTime, Space.Self);
            energyCore.localScale = Vector3.Lerp(energyCore.localScale, _initialCoreScale * 1.6f, Time.deltaTime * 2.5f);
        }

        if (portalLight != null)
            portalLight.intensity = Mathf.Lerp(portalLight.intensity, activeLightIntensity, Time.deltaTime * 3.5f);
    }

    public void ActivatePortal()
    {
        _isActivated = true;
    }
}
