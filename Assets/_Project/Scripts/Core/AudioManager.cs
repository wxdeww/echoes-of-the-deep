using System.Collections;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Общие настройки")]
    [SerializeField] private bool useProceduralFallback = true;
    [SerializeField, Range(0f, 1f)] private float masterVolume = 0.85f;
    [SerializeField] private float ambienceCrossfadeSeconds = 1.6f;

    [Header("Слой 1: Постоянный фон кабины (не прерывается)")]
    [SerializeField] private AudioClip cabinHumLoop;
    [SerializeField, Range(0f, 1f)] private float cabinHumVolume = 0.28f;

    [Header("Слой 2: Фон локаций (кроссфейд при переходе)")]
    [SerializeField] private AudioClip stationAmbience;
    [SerializeField] private AudioClip diveAmbience;
    [SerializeField] private AudioClip atlantisAmbience;
    [SerializeField] private AudioClip abyssAmbience;
    [SerializeField, Range(0f, 1f)] private float ambienceVolume = 0.42f;

    [Header("Слой 3: Переходы и игровые SFX")]
    [SerializeField] private AudioClip portalTransitionSfx;
    [SerializeField] private AudioClip sonarPingSfx;
    [SerializeField] private AudioClip scanCompleteSfx;
    [SerializeField] private AudioClip crystalPickupSfx;
    [SerializeField] private AudioClip hullHitSfx;
    [SerializeField] private AudioClip repairTickSfx;
    [SerializeField] private AudioClip alarmSirenLoop;
    [SerializeField] private AudioClip cthulhuRoarSfx;
    [SerializeField] private AudioClip psionicPulseSfx;
    [SerializeField] private AudioClip tentacleSlamSfx;
    [SerializeField] private AudioClip glassCrackWaterSfx;
    [SerializeField] private AudioClip stalagmiteCrashSfx;
    [SerializeField] private AudioClip victoryClickSfx;

    [Header("Реплики ИИ-ассистента")]
    [SerializeField] private AudioClip aiIntroWelcome;        // "Капитан, системы в норме..."
    [SerializeField] private AudioClip aiDiveWarning;         // "Опасная зона! Только ручное управление!"
    [SerializeField] private AudioClip aiAtlantisEntry;       // Вход в Атлантиду
    [SerializeField] private AudioClip aiAbyssWarning;        // Вход в Бездну
    [SerializeField] private AudioClip aiHullBreachDeath;     // "Критическая пробоина! Давление превыш..."
    [SerializeField] private AudioClip aiPsionicCollapseDeath;// "Нейронная связь разорвана. Экипаж потерян."

    private AudioSource _cabinSource;
    private AudioSource _ambienceA;
    private AudioSource _ambienceB;
    private AudioSource _sfxSource;
    private AudioSource _transitionSource;
    private AudioSource _alarmSource;
    private AudioSource _voiceSource;

    private bool _usingAmbienceA = true;
    private Coroutine _crossfadeRoutine;
    private GamePhase _lastPhase = GamePhase.Menu;
    private bool _initializedPhase;
    private float _lastRepairSfxTime;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;

        _cabinSource = CreateSource("Audio_CabinLayer", loop: true);
        _ambienceA = CreateSource("Audio_LocationA", loop: true);
        _ambienceB = CreateSource("Audio_LocationB", loop: true);
        _alarmSource = CreateSource("Audio_AlarmLoop", loop: true);
        _transitionSource = CreateSource("Audio_Transition", loop: false);
        _sfxSource = CreateSource("Audio_SFX", loop: false);
        _voiceSource = CreateSource("Audio_AIVoice", loop: false);

        if (useProceduralFallback)
            GenerateMissingFallbacks();
    }

    private void Start()
    {
        // Блок-схема Рис. 2.10: запуск постоянного фонового слоя кабины
        if (cabinHumLoop != null)
        {
            _cabinSource.clip = cabinHumLoop;
            _cabinSource.volume = cabinHumVolume * masterVolume;
            _cabinSource.Play();
        }

        SwitchLocationAmbience(stationAmbience, playTransition: false);
        PlayAIVoice(aiIntroWelcome);
    }

    private void Update()
    {
        if (GameFlowManager.Instance == null) return;

        GamePhase current = GameFlowManager.Instance.CurrentPhase;
        if (!_initializedPhase)
        {
            _lastPhase = current;
            _initializedPhase = true;
            return;
        }

        if (current != _lastPhase)
        {
            HandlePhaseChanged(_lastPhase, current);
            _lastPhase = current;
        }
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        switch (next)
        {
            case GamePhase.Menu:
                SetAlarm(false);
                SwitchLocationAmbience(stationAmbience, playTransition: prev == GamePhase.Victory);
                if (prev == GamePhase.Victory)
                    PlaySfx(victoryClickSfx, 0.8f);
                PlayAIVoice(aiIntroWelcome);
                break;

            case GamePhase.Dive:
                SwitchLocationAmbience(diveAmbience, playTransition: true);
                PlayAIVoice(aiDiveWarning);
                break;

            case GamePhase.Atlantis:
                SwitchLocationAmbience(atlantisAmbience, playTransition: true);
                PlayAIVoice(aiAtlantisEntry);
                break;

            case GamePhase.Abyss:
                SwitchLocationAmbience(abyssAmbience, playTransition: true);
                PlaySfx(cthulhuRoarSfx, 0.9f);
                PlayAIVoice(aiAbyssWarning);
                break;

            case GamePhase.Victory:
                SetAlarm(false);
                PlaySfx(cthulhuRoarSfx, 1f);
                break;

            case GamePhase.GameOver:
                SetAlarm(false);
                PlaySfx(glassCrackWaterSfx, 0.9f);
                PlayAIVoice(aiHullBreachDeath);
                break;
        }
    }

    public void SwitchLocationAmbience(AudioClip nextClip, bool playTransition)
    {
        if (playTransition && portalTransitionSfx != null)
            _transitionSource.PlayOneShot(portalTransitionSfx, 0.7f * masterVolume);

        if (nextClip == null) return;

        AudioSource current = _usingAmbienceA ? _ambienceA : _ambienceB;
        AudioSource target = _usingAmbienceA ? _ambienceB : _ambienceA;

        if (current.isPlaying && current.clip == nextClip) return;

        _usingAmbienceA = !_usingAmbienceA;

        if (_crossfadeRoutine != null)
            StopCoroutine(_crossfadeRoutine);
        _crossfadeRoutine = StartCoroutine(CrossfadeRoutine(current, target, nextClip));
    }

    public void PlaySonarPing() => PlaySfx(sonarPingSfx, 0.8f);
    public void PlayScanComplete() => PlaySfx(scanCompleteSfx, 0.75f);
    public void PlayCrystalPickup() => PlaySfx(crystalPickupSfx, 0.8f);
    public void PlayHullHit() => PlaySfx(hullHitSfx, 0.9f);
    public void PlayCthulhuRoar() => PlaySfx(cthulhuRoarSfx, 0.95f);
    public void PlayPsionicPulse() => PlaySfx(psionicPulseSfx, 0.85f);
    public void PlayTentacleSlam() => PlaySfx(tentacleSlamSfx, 0.9f);
    public void PlayStalagmiteCrash() => PlaySfx(stalagmiteCrashSfx, 1f);
    public void PlayPsionicDeathVoice() => PlayAIVoice(aiPsionicCollapseDeath);

    public void PlayRepairTick()
    {
        if (Time.time - _lastRepairSfxTime < 0.25f) return;
        _lastRepairSfxTime = Time.time;
        PlaySfx(repairTickSfx, 0.55f);
    }

    public void SetAlarm(bool active)
    {
        if (_alarmSource == null || alarmSirenLoop == null) return;

        if (active && !_alarmSource.isPlaying)
        {
            _alarmSource.clip = alarmSirenLoop;
            _alarmSource.volume = 0.45f * masterVolume;
            _alarmSource.Play();
        }
        else if (!active && _alarmSource.isPlaying)
        {
            _alarmSource.Stop();
        }
    }

    public void PlayAIVoice(AudioClip clip)
    {
        if (clip == null || _voiceSource == null) return;
        _voiceSource.Stop();
        _voiceSource.clip = clip;
        _voiceSource.volume = 0.95f * masterVolume;
        _voiceSource.Play();
    }

    public void PlaySfx(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null || _sfxSource == null) return;
        _sfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale) * masterVolume);
    }

    private IEnumerator CrossfadeRoutine(AudioSource from, AudioSource to, AudioClip nextClip)
    {
        to.clip = nextClip;
        to.volume = 0f;
        to.Play();

        float startVol = from.volume;
        float targetVol = ambienceVolume * masterVolume;
        float duration = Mathf.Max(0.1f, ambienceCrossfadeSeconds);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            from.volume = Mathf.Lerp(startVol, 0f, t);
            to.volume = Mathf.Lerp(0f, targetVol, t);
            yield return null;
        }

        from.volume = 0f;
        from.Stop();
        to.volume = targetVol;
        _crossfadeRoutine = null;
    }

    private AudioSource CreateSource(string objName, bool loop)
    {
        var child = new GameObject(objName);
        child.transform.SetParent(transform, false);
        var src = child.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f; // 2D внутри кабины для чистого звучания в VR-наушниках
        return src;
    }

    private void OnApplicationQuit()
    {
        if (_cabinSource != null) _cabinSource.Stop();
        if (_ambienceA != null) _ambienceA.Stop();
        if (_ambienceB != null) _ambienceB.Stop();
        if (_alarmSource != null) _alarmSource.Stop();
    }

    // --- Лёгкие процедурные звуки-заглушки, пока не добавлены свои .wav/.mp3 ---
    private void GenerateMissingFallbacks()
    {
        if (cabinHumLoop == null) cabinHumLoop = BuildSeamlessDrone("Proc_CabinHum", 55f, 110f, 0.14f);
        if (stationAmbience == null) stationAmbience = BuildSeamlessDrone("Proc_StationAmb", 42f, 84f, 0.12f);
        if (diveAmbience == null) diveAmbience = BuildSeamlessDrone("Proc_DiveAmb", 48f, 72f, 0.18f);
        if (atlantisAmbience == null) atlantisAmbience = BuildSeamlessDrone("Proc_AtlantisAmb", 146f, 220f, 0.10f);
        if (abyssAmbience == null) abyssAmbience = BuildSeamlessDrone("Proc_AbyssAmb", 32f, 48f, 0.22f);
        if (alarmSirenLoop == null) alarmSirenLoop = BuildAlarmLoop("Proc_Alarm");
        if (portalTransitionSfx == null) portalTransitionSfx = BuildSweep("Proc_Portal", 180f, 48f, 0.9f, 0.35f);
        if (sonarPingSfx == null) sonarPingSfx = BuildPing("Proc_Sonar", 1280f, 1.0f, 0.32f);
        if (scanCompleteSfx == null) scanCompleteSfx = BuildTwoTone("Proc_ScanDone", 660f, 990f, 0.35f, 0.28f);
        if (crystalPickupSfx == null) crystalPickupSfx = BuildTwoTone("Proc_Crystal", 880f, 1320f, 0.30f, 0.28f);
        if (hullHitSfx == null) hullHitSfx = BuildImpact("Proc_HullHit", 95f, 0.35f, 0.55f);
        if (repairTickSfx == null) repairTickSfx = BuildTwoTone("Proc_Repair", 440f, 550f, 0.16f, 0.20f);
        if (cthulhuRoarSfx == null) cthulhuRoarSfx = BuildImpact("Proc_Roar", 44f, 1.3f, 0.55f);
        if (psionicPulseSfx == null) psionicPulseSfx = BuildSweep("Proc_Psionic", 320f, 65f, 0.85f, 0.4f);
        if (tentacleSlamSfx == null) tentacleSlamSfx = BuildImpact("Proc_Tentacle", 70f, 0.45f, 0.6f);
        if (glassCrackWaterSfx == null) glassCrackWaterSfx = BuildImpact("Proc_GlassBreak", 130f, 0.8f, 0.6f);
        if (stalagmiteCrashSfx == null) stalagmiteCrashSfx = BuildImpact("Proc_Crash", 60f, 0.65f, 0.7f);
        if (victoryClickSfx == null) victoryClickSfx = BuildPing("Proc_Click", 900f, 0.12f, 0.3f);
    }

    private static AudioClip BuildSeamlessDrone(string name, float f1, float f2, float amp)
    {
        const int sr = 22050;
        const float dur = 2f;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];
        float c1 = Mathf.Round(f1 * dur) / dur;
        float c2 = Mathf.Round(f2 * dur) / dur;

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float lfo = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
            data[i] = (Mathf.Sin(2f * Mathf.PI * c1 * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * c2 * t) * 0.35f) * amp * lfo;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildAlarmLoop(string name)
    {
        const int sr = 22050;
        const float dur = 1f;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float env = t < 0.45f ? Mathf.Sin((t / 0.45f) * Mathf.PI) : 0f;
            float freq = Mathf.Lerp(540f, 740f, t / 0.45f);
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.22f;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildPing(string name, float freq, float dur, float amp)
    {
        const int sr = 22050;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float attack = Mathf.Clamp01(t / 0.01f);
            float decay = Mathf.Exp(-4.5f * t / dur);
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * attack * decay * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildTwoTone(string name, float f1, float f2, float dur, float amp)
    {
        const int sr = 22050;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];
        float half = dur * 0.45f;

        for (int i = 0; i < len; i++)
        {
            float t = (float)i / sr;
            float f = t < half ? f1 : f2;
            float localT = t < half ? t : t - half;
            float env = Mathf.Clamp01(localT / 0.01f) * Mathf.Exp(-6f * localT / dur);
            data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildSweep(string name, float fStart, float fEnd, float dur, float amp)
    {
        const int sr = 22050;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float u = (float)i / len;
            float freq = Mathf.Lerp(fStart, fEnd, u);
            phase += 2f * Mathf.PI * freq / sr;
            float env = Mathf.Sin(u * Mathf.PI);
            data[i] = Mathf.Sin(phase) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip BuildImpact(string name, float baseFreq, float dur, float amp)
    {
        const int sr = 22050;
        int len = Mathf.RoundToInt(sr * dur);
        float[] data = new float[len];
        var rng = new System.Random(42);
        float phase = 0f;

        for (int i = 0; i < len; i++)
        {
            float u = (float)i / len;
            float freq = Mathf.Lerp(baseFreq, baseFreq * 0.45f, u);
            phase += 2f * Mathf.PI * freq / sr;
            float noise = ((float)rng.NextDouble() * 2f - 1f) * 0.35f;
            float env = Mathf.Clamp01(u / 0.02f) * Mathf.Exp(-4.2f * u);
            data[i] = (Mathf.Sin(phase) * 0.75f + noise) * env * amp;
        }
        return CreateClip(name, data, sr);
    }

    private static AudioClip CreateClip(string name, float[] data, int sr)
    {
        var clip = AudioClip.Create(name, data.Length, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}