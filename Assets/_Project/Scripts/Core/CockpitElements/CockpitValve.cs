using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class CockpitValve : XRBaseInteractable
{
    public enum Axis { X, Y, Z }

    [Header("Настройки вентиля")]
    [SerializeField] private Axis localSpinAxis = Axis.Z; // Если крутится не туда — переключи на Y
    [SerializeField] private float repairPerFullTurn = 25f; // +25% HP за 1 оборот

    public UnityEvent<float> onRepairAmount;

    private Vector3 _lastHandDir;
    private bool _hasLastDir;

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        _hasLastDir = false;
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);
        _hasLastDir = false;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
    {
        base.ProcessInteractable(updatePhase);
        if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic) return;
        if (!isSelected || firstInteractorSelecting == null) return;

        Vector3 worldAxis = transform.TransformDirection(GetAxisVector(localSpinAxis)).normalized;
        Vector3 handPos = firstInteractorSelecting.GetAttachTransform(this).position;
        Vector3 toHand = Vector3.ProjectOnPlane(handPos - transform.position, worldAxis);

        if (toHand.sqrMagnitude < 0.0004f) return;
        Vector3 currentDir = toHand.normalized;

        if (!_hasLastDir)
        {
            _lastHandDir = currentDir;
            _hasLastDir = true;
            return;
        }

        float deltaAngle = Vector3.SignedAngle(_lastHandDir, currentDir, worldAxis);
        _lastHandDir = currentDir;

        if (Mathf.Abs(deltaAngle) > 0.2f)
        {
            transform.Rotate(GetAxisVector(localSpinAxis), deltaAngle, Space.Self);
            float repairDelta = (Mathf.Abs(deltaAngle) / 360f) * repairPerFullTurn;
            onRepairAmount?.Invoke(repairDelta);
        }
    }

    private Vector3 GetAxisVector(Axis axis) => axis switch
    {
        Axis.X => Vector3.right,
        Axis.Y => Vector3.up,
        _ => Vector3.forward
    };
}