using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(AudioSource))]
public class CockpitInteractableAudio : MonoBehaviour
{
    public enum SoundPreset
    {
        Lever,        // Левый рычаг газа (тяжёлые механические щелчки)
        Joystick,     // Правый джойстик (мягкий ход / пружина)
        ToggleKnob,   // Тумблер фар (чёткий тумблерный клик)
        RepairValve,  // Вентиль ремонта (скрип/трещотка при вращении)
        ScannerTool   // Ручной сканер (писк активации + захват)
    }

    [Header("Тип объекта (для автозвуков по умолчанию)")]
    [SerializeField] private SoundPreset preset = SoundPreset.Lever;
    [SerializeField] private bool useProceduralFallback = true;

    [Header("Свои аудиофайлы (если пусто — сработает автозвук)")]
    [SerializeField] private AudioClip grabClip;
    [SerializeField] private AudioClip releaseClip;
    [SerializeField] private AudioClip moveStepClip;
    [SerializeField] private AudioClip activateClip;

    [Header("Параметры звука движения/вращения")]
    [SerializeField] private bool playOnRotation = true;
    [SerializeField] private float stepAngleDegrees = 10f;
    [SerializeField] private float minStepInterval = 0.08f;

    [Header("Громкость и 3D-пространство")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.65f;
    [SerializeField, Range(0f, 0.25f)] private float pitchJitter = 0.06f;
    [SerializeField, Range(0f, 1f)] private float spatialBlend3D = 0.85f;

    private AudioSource _source;
    private XRBaseInteractable _interactable;
    private Quaternion _lastStepRotation;
    private float _lastStepTime;

    private void Awake()
    {
        _source = GetComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.loop = false;
        _source.spatialBlend = spatialBlend3D;
        _source.minDistance = 0.2f;
        _source.maxDistance = 4f;

        _interactable = GetComponent<XRBaseInteractable>();
        _lastStepRotation = transform.localRotation;

        if (useProceduralFallback)
            BuildFallbackClips();
    }

    private void OnEnable()
    {
        if (_interactable == null) return;
        _interactable.selectEntered.AddListener(HandleGrab);
        _interactable.selectExited.AddListener(HandleRelease);
        _interactable.activated.AddListener(HandleActivate);
    }

    private void OnDisable()
    {
        if (_interactable == null) return;
        _interactable.selectEntered.RemoveListener(HandleGrab);
        _interactable.selectExited.RemoveListener(HandleRelease);
        _interactable.activated.RemoveListener(HandleActivate);
    }

    private void Update()
    {
        if (!playOnRotation || moveStepClip == null) return;

        // Для сканера вращение в руке озвучивать не нужно
        if (preset == SoundPreset.ScannerTool) return;

        float angleDelta = Quaternion.Angle(transform.localRotation, _lastStepRotation);
        if (angleDelta >= stepAngleDegrees && Time.time - _lastStepTime >= minStepInterval)
        {
            _lastStepRotation = transform.localRotation;
            _lastStepTime = Time.time;
            PlayClip(moveStepClip, 0.75f);
        }
    }

    private void HandleGrab(SelectEnterEventArgs args)
    {
        _lastStepRotation = transform.localRotation;
        PlayClip(grabClip, 0.9f);
    }

    private void HandleRelease(SelectExitEventArgs args)
    {
        PlayClip(releaseClip, 0.7f);
    }

    private void HandleActivate(ActivateEventArgs args)
    {
        PlayClip(activateClip, 1f);
    }

    public void PlayClip(AudioClip clip, float scale = 1f)
    {
        if (clip == null || _source == null) return;
        _source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        _source.PlayOneShot(clip, Mathf.Clamp01(volume * scale));
    }

    private void BuildFallbackClips()
    {
        switch (preset)
        {
            case SoundPreset.Lever:
                if (grabClip == null) grabClip = BuildClick("Proc_LeverGrab", 220f, 0.055f, 0.45f);
                if (releaseClip == null) releaseClip = BuildClick("Proc_LeverRelease", 160f, 0.05f, 0.35f);
                if (moveStepClip == null) moveStepClip = BuildClick("Proc_LeverNotch", 340f, 0.045f, 0.40f);
                break;

            case SoundPreset.Joystick:
                if (grabClip == null) grabClip = BuildClick("Proc_JoyGrab", 280f, 0.045f, 0.35f);
                if (releaseClip == null) releaseClip = BuildClick("Proc_JoyRelease", 210f, 0.045f, 0.30f);
                if (moveStepClip == null) moveStepClip = BuildClick("Proc_JoyMove", 420f, 0.035f, 0.25f);
                break;

            case SoundPreset.ToggleKnob:
                if (grabClip == null) grabClip = BuildClick("Proc_KnobSnap", 980f, 0.04f, 0.60f);
                if (moveStepClip == null) moveStepClip = BuildClick("Proc_KnobClick", 1150f, 0.035f, 0.65f);
                if (activateClip == null) activateClip = BuildClick("Proc_KnobActivate", 1150f, 0.035f, 0.65f);
                break;

            case SoundPreset.RepairValve:
                if (grabClip == null) grabClip = BuildClick("Proc_ValveGrab", 180f, 0.06f, 0.45f);
                if (releaseClip == null) releaseClip = BuildClick("Proc_ValveRelease", 140f, 0.05f, 0.35f);
                if (moveStepClip == null) moveStepClip = BuildValveRatchet("Proc_ValveTurn", 260f, 0.09f, 0.45f);
                break;

            case SoundPreset.ScannerTool:
                if (grabClip == null) grabClip = BuildBeep("Proc_ScannerGrab", 640f, 920f, 0.09f, 0.35f);
                if (releaseClip == null) releaseClip = BuildBeep("Proc_ScannerRelease", 520f, 340f, 0.08f, 0.25f);
                if (activateClip == null) activateClip = BuildBeep("Proc_ScannerTrig", 1040f, 1320f, 0.07f, 0.40f);
                break;
        }
    }

    private static AudioClip BuildClick(string name, float freq, float duration, float amp)
    {
        const int sr = 22050;
        int len = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
        float[] data = new float[len];
        var rng = new System.Random(name.GetHashCode());

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float u = (float)i / len;
            float env = Mathf.Exp(-14f * u);
            float tone = Mathf.Sin(2f * Mathf.PI * freq * t);
            float noise = ((float)rng.NextDouble() * 2f - 1f) * 0.45f;
            data[i] = (tone * 0.65f + noise) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildValveRatchet(string name, float freq, float duration, float amp)
    {
        const int sr = 22050;
        int len = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
        float[] data = new float[len];
        var rng = new System.Random(name.GetHashCode());

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float u = (float)i / len;
            float env = Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-3f * u);
            float squeak = Mathf.Sin(2f * Mathf.PI * (freq + u * 180f) * t);
            float metal = ((float)rng.NextDouble() * 2f - 1f) * 0.3f;
            data[i] = (squeak * 0.7f + metal) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildBeep(string name, float f1, float f2, float duration, float amp)
    {
        const int sr = 22050;
        int len = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
        float[] data = new float[len];
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float u = (float)i / len;
            float freq = Mathf.Lerp(f1, f2, u);
            phase += 2f * Mathf.PI * freq / sr;
            float env = Mathf.Clamp01(u / 0.1f) * Mathf.Exp(-4f * u);
            data[i] = Mathf.Sin(phase) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip CreateClip(string name, float[] data, int sr)
    {
        var clip = AudioClip.Create(name, data.Length, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    [ContextMenu("Тест звука захвата")]
    private void TestGrabSound() => PlayClip(grabClip, 1f);

    [ContextMenu("Тест звука движения/щелчка")]
    private void TestMoveSound() => PlayClip(moveStepClip, 1f);
}