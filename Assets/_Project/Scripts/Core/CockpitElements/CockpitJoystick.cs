using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class CockpitJoystick : XRBaseInteractable
{
    [Header("Настройки джойстика")]
    [SerializeField] private Transform referenceRoot; // Submarine_Root (найдётся сам)
    [SerializeField] private float maxAngle = 24f;
    [SerializeField] private float deadZone = 0.08f;
    [SerializeField] private bool recenterOnRelease = true;
    [SerializeField] private float recenterSpeed = 10f;

    [Header("Текущие оси (-1..1)")]
    [SerializeField] private Vector2 currentValue; // X = влево/вправо, Y = назад/вперёд

    public Vector2 Value => currentValue;
    public UnityEvent<Vector2> onValueChanged;

    private Quaternion _initialLocalRotation;
    private float _pitchAngle;
    private float _rollAngle;

    protected override void Awake()
    {
        base.Awake();
        _initialLocalRotation = transform.localRotation;
        if (referenceRoot == null)
            referenceRoot = transform.root;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic) return;

        if (isSelected && firstInteractorSelecting != null)
        {
            Vector3 handPos = firstInteractorSelecting.GetAttachTransform(this).position;
            Vector3 delta = referenceRoot.InverseTransformPoint(handPos)
                          - referenceRoot.InverseTransformPoint(transform.position);

            float y = Mathf.Max(0.05f, Mathf.Abs(delta.y));
            _pitchAngle = Mathf.Clamp(Mathf.Atan2(delta.z, y) * Mathf.Rad2Deg, -maxAngle, maxAngle);
            _rollAngle = Mathf.Clamp(Mathf.Atan2(delta.x, y) * Mathf.Rad2Deg, -maxAngle, maxAngle);
            ApplyVisualAndValue();
        }
        else if (recenterOnRelease && (Mathf.Abs(_pitchAngle) > 0.01f || Mathf.Abs(_rollAngle) > 0.01f))
        {
            float step = recenterSpeed * maxAngle * Time.deltaTime;
            _pitchAngle = Mathf.MoveTowards(_pitchAngle, 0f, step);
            _rollAngle = Mathf.MoveTowards(_rollAngle, 0f, step);
            ApplyVisualAndValue();
        }
    }

    public void SetNormalizedValue(Vector2 normalized)
    {
        _rollAngle = Mathf.Clamp(normalized.x, -1f, 1f) * maxAngle;
        _pitchAngle = Mathf.Clamp(normalized.y, -1f, 1f) * maxAngle;
        ApplyVisualAndValue();
    }

    private void ApplyVisualAndValue()
    {
        Quaternion parentRot = transform.parent != null ? transform.parent.rotation : Quaternion.identity;
        Quaternion tiltWorld = Quaternion.AngleAxis(_pitchAngle, referenceRoot.right)
                             * Quaternion.AngleAxis(-_rollAngle, referenceRoot.forward);
        Quaternion targetWorldRot = tiltWorld * (parentRot * _initialLocalRotation);
        transform.localRotation = Quaternion.Inverse(parentRot) * targetWorldRot;

        float x = _rollAngle / maxAngle;
        float y = _pitchAngle / maxAngle;
        if (Mathf.Abs(x) < deadZone) x = 0f;
        if (Mathf.Abs(y) < deadZone) y = 0f;

        Vector2 newVal = new Vector2(x, y);
        if (newVal != currentValue)
        {
            currentValue = newVal;
            onValueChanged?.Invoke(currentValue);
        }
    }
}
