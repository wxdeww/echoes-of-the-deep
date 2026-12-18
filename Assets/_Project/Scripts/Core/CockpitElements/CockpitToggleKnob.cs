using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class CockpitToggleKnob : XRSimpleInteractable
{
    public enum Axis { X, Y, Z }

    [Header("Настройки переключателя")]
    [SerializeField] private Axis localSpinAxis = Axis.Z;
    [SerializeField] private float onAngle = 60f;
    [SerializeField] private bool startOn = true;

    public bool IsOn { get; private set; }
    public UnityEvent<bool> onToggled;

    private Quaternion _initialLocalRotation;

    protected override void Awake()
    {
        base.Awake();
        _initialLocalRotation = transform.localRotation;
        SetState(startOn, false);
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        SetState(!IsOn, true);
    }

    public void SetState(bool state, bool invokeEvent = true)
    {
        IsOn = state;
        Vector3 axisVec = localSpinAxis switch
        {
            Axis.X => Vector3.right,
            Axis.Y => Vector3.up,
            _ => Vector3.forward
        };
        transform.localRotation = _initialLocalRotation * Quaternion.AngleAxis(IsOn ? onAngle : 0f, axisVec);
        if (invokeEvent) onToggled?.Invoke(IsOn);
    }
}
