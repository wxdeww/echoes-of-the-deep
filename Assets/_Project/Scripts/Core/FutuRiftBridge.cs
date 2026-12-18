using System;
using UnityEngine;
using Futurift;
using Futurift.DataSenders;
using Futurift.Options;

public class FutuRiftBridge : MonoBehaviour
{
    public static FutuRiftBridge Instance { get; private set; }

    [Header("Подключение FutuRift V2 (UDP)")]
    [SerializeField] private string ipAddress = "127.0.0.1";
    [SerializeField] private int port = 6065;
    [SerializeField] private bool sendToHardware = true;

    [Header("Аппаратные лимиты FutuRift V2")]
    [SerializeField] private float minPitch = -15f;
    [SerializeField] private float maxPitch = 21f;
    [SerializeField] private float minRoll = -18f;
    [SerializeField] private float maxRoll = 18f;

    [Header("Плавность и знаки осей")]
    [SerializeField] private float smoothSpeed = 6f;
    [SerializeField] private bool invertPitch = false;
    [SerializeField] private bool invertRoll = false;

    [Header("Текущие углы (только чтение)")]
    [SerializeField] private float currentPitch;
    [SerializeField] private float currentRoll;

    public float CurrentPitch => currentPitch;
    public float CurrentRoll => currentRoll;
    public bool IsConnected => _controller != null && sendToHardware;

    private FutuRiftController _controller;
    private float _baseTargetPitch;
    private float _baseTargetRoll;

    private float _impulsePitch;
    private float _impulseRoll;
    private float _impulseTimer;
    private float _impulseDuration;

    private float _shakeIntensity;
    private float _shakeTimer;
    private bool _motorsDisabled;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (sendToHardware)
        {
            try
            {
                var udpOptions = new UdpOptions { ip = ipAddress, port = port };
                _controller = new FutuRiftController(new UdpPortSender(udpOptions));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[FutuRiftBridge] Не удалось инициализировать UDP: {e.Message}");
            }
        }
    }

    private void OnEnable()
    {
        if (_controller != null)
        {
            try { _controller.Start(); }
            catch (Exception e) { Debug.LogWarning($"[FutuRiftBridge] Ошибка Start(): {e.Message}"); }
        }
    }

    private void Update()
    {
        if (_motorsDisabled)
        {
            SendAngles(0f, 0f);
            return;
        }

        float targetPitch = _baseTargetPitch;
        float targetRoll = _baseTargetRoll;

        // Затухающий ударный импульс (скала, щупальце, псионика, сталагмит)
        if (_impulseTimer > 0f)
        {
            _impulseTimer -= Time.deltaTime;
            float k = Mathf.Clamp01(_impulseTimer / Mathf.Max(0.01f, _impulseDuration));
            targetPitch += _impulsePitch * k;
            targetRoll += _impulseRoll * k;
        }

        // Тряска (портал, плотные слои воды, финальный рёв, коллапс)
        if (_shakeTimer > 0f)
        {
            _shakeTimer -= Time.deltaTime;
            targetPitch += Mathf.Sin(Time.time * 38f) * _shakeIntensity;
            targetRoll += Mathf.Cos(Time.time * 43f) * _shakeIntensity;
        }

        targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
        targetRoll = Mathf.Clamp(targetRoll, minRoll, maxRoll);

        currentPitch = Mathf.Lerp(currentPitch, targetPitch, Time.deltaTime * smoothSpeed);
        currentRoll = Mathf.Lerp(currentRoll, targetRoll, Time.deltaTime * smoothSpeed);

        SendAngles(currentPitch, currentRoll);
    }

    public void SetBaseTarget(float pitch, float roll)
    {
        _motorsDisabled = false;
        _baseTargetPitch = pitch;
        _baseTargetRoll = roll;
    }

    public void AddImpulse(float pitchDelta, float rollDelta, float duration = 0.45f)
    {
        _motorsDisabled = false;
        _impulsePitch = pitchDelta;
        _impulseRoll = rollDelta;
        _impulseDuration = Mathf.Max(0.05f, duration);
        _impulseTimer = _impulseDuration;
    }

    public void TriggerShake(float intensityDegrees, float duration)
    {
        _motorsDisabled = false;
        _shakeIntensity = intensityDegrees;
        _shakeTimer = Mathf.Max(_shakeTimer, duration);
    }

    public void EmergencyStop()
    {
        _baseTargetPitch = 0f;
        _baseTargetRoll = 0f;
        _impulseTimer = 0f;
        _shakeTimer = 0f;
        currentPitch = 0f;
        currentRoll = 0f;
        SendAngles(0f, 0f);
    }

    public void CutMotors()
    {
        EmergencyStop();
        _motorsDisabled = true;
    }

    private void SendAngles(float pitch, float roll)
    {
        if (_controller == null || !sendToHardware) return;

        float outPitch = Mathf.Clamp(invertPitch ? -pitch : pitch, minPitch, maxPitch);
        float outRoll = Mathf.Clamp(invertRoll ? -roll : roll, minRoll, maxRoll);

        _controller.Pitch = outPitch;
        _controller.Roll = outRoll;
    }

    private void OnDisable() => ShutdownController();
    private void OnApplicationQuit() => ShutdownController();

    private void ShutdownController()
    {
        if (_controller == null) return;
        try
        {
            _controller.Pitch = 0f;
            _controller.Roll = 0f;
            _controller.Stop();
        }
        catch { }
    }
}
