using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(ScannableTarget))]
public class ScrollBeaconVisual : MonoBehaviour
{
    [Header("Свет-маяк рядом со свитком")]
    public Light hintLight;
    public Color unscannedLightColor = new Color(1f, 0.82f, 0.45f);
    public Color scannedLightColor = new Color(0.2f, 0.95f, 1f);
    public float pulseSpeed = 2.5f;

    [Header("Неон на объекте после сканирования")]
    [Tooltip("Перетащи сам объект (статую/колонну/урну) — скрипт найдёт все меши внутри")]
    public GameObject[] neonObjects;
    [ColorUsage(false, true)]
    public Color neonEmissionColor = new Color(0f, 1.8f, 2.2f);

    [Header("Голова в ротонде и озвучка этого объекта")]
    [Tooltip("Какую голову (HeadGlow_1..5) зажигает этот объект. Для урны — центральную!")]
    public GameObject linkedHeadGlow;
    [Tooltip("Аудиофайл озвучки именно для этого объекта")]
    public AudioClip voiceoverClip;

    private ScannableTarget _target;
    private readonly List<Renderer> _cachedRenderers = new List<Renderer>();
    private float _baseIntensity = 3f;
    private bool _appliedScannedVisual;

    private void Awake()
    {
        _target = GetComponent<ScannableTarget>();

        if (hintLight != null)
        {
            _baseIntensity = hintLight.intensity;
            hintLight.color = unscannedLightColor;
        }

        if (neonObjects != null)
        {
            foreach (var obj in neonObjects)
            {
                if (obj == null) continue;
                _cachedRenderers.AddRange(obj.GetComponentsInChildren<Renderer>(true));
            }
        }
    }

    private void Update()
    {
        if (!_target.IsScanned)
        {
            if (hintLight != null)
            {
                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * pulseSpeed);
                hintLight.intensity = _baseIntensity * pulse;
            }
            return;
        }

        if (!_appliedScannedVisual)
        {
            _appliedScannedVisual = true;
            ApplyScannedGlow();
        }
    }

    private void ApplyScannedGlow()
    {
        if (hintLight != null)
        {
            hintLight.color = scannedLightColor;
            hintLight.intensity = _baseIntensity * 0.7f;
        }

        foreach (var rend in _cachedRenderers)
        {
            if (rend == null) continue;
            foreach (var mat in rend.materials)
            {
                if (mat == null) continue;
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", neonEmissionColor);
            }
        }

        if (AtlantisFinaleTrigger.Instance != null)
        {
            AtlantisFinaleTrigger.Instance.ActivateHead(linkedHeadGlow);
            AtlantisFinaleTrigger.Instance.PlayVoiceLine(voiceoverClip);
        }
    }
}