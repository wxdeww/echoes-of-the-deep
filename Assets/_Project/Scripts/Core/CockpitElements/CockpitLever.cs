using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class CockpitLever : XRBaseInteractable
{
    [Header("Настройки рычага")]
    [SerializeField] private Transform referenceRoot; // Submarine_Root (найдётся сам)
    [SerializeField] private float maxAngle = 30f;
    [SerializeField] private float deadZone = 0.08f;
    [SerializeField] private bool springReturnToZero = false;
    [SerializeField] private float returnSpeed = 8f;
    [SerializeField] private bool invertDirection = false;
    [SerializeField] private bool resetOnDiveStart = true;

    [Header("Текущее значение (-1..1)")]
    [SerializeField, Range(-1f, 1f)] private float currentValue;

    public float Value => currentValue;
    public UnityEvent<float> onValueChanged;

    private Quaternion _initialLocalRotation;
    private float _currentAngle;
    private GamePhase _lastPhase = GamePhase.Menu;
    private bool _ignoreUntilReleased;

    protected override void Awake()
    {
        base.Awake();
        _initialLocalRotation = transform.localRotation;
        if (referenceRoot == null)
            referenceRoot = transform.root;
    }

    private void Start()
    {
        if (GameFlowManager.Instance != null)
            _lastPhase = GameFlowManager.Instance.CurrentPhase;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic) return;

        CheckPhaseReset();

        if (!isSelected)
            _ignoreUntilReleased = false;

        if (isSelected && !_ignoreUntilReleased && firstInteractorSelecting != null)
        {
            Vector3 handPos = firstInteractorSelecting.GetAttachTransform(this).position;
            Vector3 delta = referenceRoot.InverseTransformPoint(handPos)
                - referenceRoot.InverseTransformPoint(transform.position);

            float rawAngle = Mathf.Atan2(delta.z, Mathf.Max(0.05f, Mathf.Abs(delta.y))) * Mathf.Rad2Deg;
            if (invertDirection) rawAngle = -rawAngle;
            _currentAngle = Mathf.Clamp(rawAngle, -maxAngle, maxAngle);
            ApplyVisualAndValue();
        }
        else if (springReturnToZero && Mathf.Abs(_currentAngle) > 0.01f)
        {
            _currentAngle = Mathf.MoveTowards(_currentAngle, 0f, returnSpeed * maxAngle * Time.deltaTime);
            ApplyVisualAndValue();
        }
    }

    public void SetNormalizedValue(float normalized)
    {
        _currentAngle = Mathf.Clamp(normalized, -1f, 1f) * maxAngle;
        ApplyVisualAndValue();
    }

    public void ResetToZero()
    {
        _currentAngle = 0f;
        ApplyVisualAndValue();
        if (isSelected)
            _ignoreUntilReleased = true;
    }

    private void CheckPhaseReset()
    {
        if (!resetOnDiveStart || GameFlowManager.Instance == null) return;

        GamePhase phase = GameFlowManager.Instance.CurrentPhase;
        if (phase == _lastPhase) return;

        bool startedDive = _lastPhase == GamePhase.Menu && phase == GamePhase.Dive;
        bool returnedToMenu = phase == GamePhase.Menu;
        _lastPhase = phase;

        if (startedDive || returnedToMenu)
            ResetToZero();
    }

    private void ApplyVisualAndValue()
    {
        Quaternion parentRot = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
        Quaternion tiltWorld = Quaternion.AngleAxis(_currentAngle, referenceRoot.right);
        Quaternion targetWorldRot = tiltWorld * (parentRot * _initialLocalRotation);
        transform.localRotation = Quaternion.Inverse(parentRot) * targetWorldRot;

        float norm = _currentAngle / maxAngle;
        if (Mathf.Abs(norm) < deadZone) norm = 0f;

        if (!Mathf.Approximately(norm, currentValue))
        {
            currentValue = norm;
            onValueChanged?.Invoke(currentValue);
        }
    }
}