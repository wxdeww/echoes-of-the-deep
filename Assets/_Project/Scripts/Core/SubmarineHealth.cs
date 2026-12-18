using UnityEngine;

public class SubmarineHealth : MonoBehaviour
{
    public static SubmarineHealth Instance { get; private set; }

    [Header("Органы ремонта")]
    [SerializeField] private CockpitValve repairValve;

    [Header("Параметры корпуса")]
    [SerializeField] private float maxHp = 100f;
    [SerializeField] private float criticalThreshold = 30f;

    public float CurrentHp { get; private set; }
    public bool IsCritical => CurrentHp < criticalThreshold && CurrentHp > 0f;
    public bool IsDestroyed => CurrentHp <= 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        CurrentHp = maxHp;
    }

    private void OnEnable()
    {
        if (repairValve != null)
            repairValve.onRepairAmount.AddListener(Repair);
    }

    private void OnDisable()
    {
        if (repairValve != null)
            repairValve.onRepairAmount.RemoveListener(Repair);
    }

    public void TakeDamage(float amount, float impactPitch = -10f, float impactRoll = 12f)
    {
        if (IsDestroyed || amount <= 0f) return;

        CurrentHp = Mathf.Max(0f, CurrentHp - amount);
        float severity = 1f - (CurrentHp / maxHp);

        if (CockpitDashboardUI.Instance != null)
            CockpitDashboardUI.Instance.FlashDamageRed();

        if (HapticsManager.Instance != null)
            HapticsManager.Instance.PlayHullHit(severity);
            AudioManager.Instance?.PlayHullHit();

        if (FutuRiftBridge.Instance != null)
            FutuRiftBridge.Instance.AddImpulse(impactPitch, impactRoll, 0.45f);

        UpdateCriticalState();

        if (IsDestroyed && GameFlowManager.Instance != null)
            GameFlowManager.Instance.TriggerGameOver();
    }

    public void Repair(float amount)
    {
        if (IsDestroyed || amount <= 0f) return;

        CurrentHp = Mathf.Min(maxHp, CurrentHp + amount);
        AudioManager.Instance?.PlayRepairTick();
        UpdateCriticalState();
    }

    public void ResetHealth()
    {
        CurrentHp = maxHp;
        UpdateCriticalState();
    }

    private void UpdateCriticalState()
    {
        bool critical = IsCritical;

        if (CockpitDashboardUI.Instance != null)
            CockpitDashboardUI.Instance.SetAlarm(critical);

        if (HapticsManager.Instance != null)
            HapticsManager.Instance.SetHullCritical(critical);
            AudioManager.Instance?.SetAlarm(critical);
    }
}
