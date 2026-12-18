using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class OperatorPanel : MonoBehaviour
{
    [Header("Тест осей FutuRift по клавише T")]
    [SerializeField] private float testTiltAngle = 12f;

    private int _tiltTestStep;

    private void Update()
    {
        if (WasPressed(1)) GameFlowManager.Instance?.SwitchPhase(GamePhase.Dive, playPortalEffect: true);
        if (WasPressed(2)) GameFlowManager.Instance?.SwitchPhase(GamePhase.Atlantis, playPortalEffect: true);
        if (WasPressed(3)) GameFlowManager.Instance?.SwitchPhase(GamePhase.Abyss, playPortalEffect: true);

        if (WasPressed(4)) SonarAndScanner.Instance?.TriggerSonarPing();
        if (WasPressed(5)) SubmarineHealth.Instance?.TakeDamage(25f);
        if (WasPressed(6)) SubmarineHealth.Instance?.Repair(25f);
        if (WasPressed(7)) GameFlowManager.Instance?.TriggerCthulhuAttack(20f);

        if (WasPressed(8))
        {
            GameFlowManager.Instance?.AddCrystal();
            GameFlowManager.Instance?.ChargeObelisk();
            GameFlowManager.Instance?.AddAtlantisProgress(25f);
        }

        if (WasPressed(9)) HapticsManager.Instance?.TestMotorsDirect();
        if (WasPressed(0)) GameFlowManager.Instance?.ResetToMenu();

        if (WasTPressed()) CycleFutuRiftTest();
    }

    private void CycleFutuRiftTest()
    {
        if (FutuRiftBridge.Instance == null) return;

        _tiltTestStep = (_tiltTestStep + 1) % 5;
        switch (_tiltTestStep)
        {
            case 1:
                FutuRiftBridge.Instance.SetBaseTarget(testTiltAngle, 0f);
                Debug.Log($"[OperatorPanel] FutuRift Test: Pitch +{testTiltAngle}");
                break;
            case 2:
                FutuRiftBridge.Instance.SetBaseTarget(-testTiltAngle, 0f);
                Debug.Log($"[OperatorPanel] FutuRift Test: Pitch -{testTiltAngle}");
                break;
            case 3:
                FutuRiftBridge.Instance.SetBaseTarget(0f, testTiltAngle);
                Debug.Log($"[OperatorPanel] FutuRift Test: Roll +{testTiltAngle}");
                break;
            case 4:
                FutuRiftBridge.Instance.SetBaseTarget(0f, -testTiltAngle);
                Debug.Log($"[OperatorPanel] FutuRift Test: Roll -{testTiltAngle}");
                break;
            default:
                FutuRiftBridge.Instance.EmergencyStop();
                Debug.Log("[OperatorPanel] FutuRift Test: Zero (0, 0)");
                break;
        }
    }

    private bool WasPressed(int digit)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return false;
        return digit switch
        {
            1 => kb.digit1Key.wasPressedThisFrame,
            2 => kb.digit2Key.wasPressedThisFrame,
            3 => kb.digit3Key.wasPressedThisFrame,
            4 => kb.digit4Key.wasPressedThisFrame,
            5 => kb.digit5Key.wasPressedThisFrame,
            6 => kb.digit6Key.wasPressedThisFrame,
            7 => kb.digit7Key.wasPressedThisFrame,
            8 => kb.digit8Key.wasPressedThisFrame,
            9 => kb.digit9Key.wasPressedThisFrame,
            0 => kb.digit0Key.wasPressedThisFrame,
            _ => false
        };
#else
        return Input.GetKeyDown(KeyCode.Alpha0 + digit);
#endif
    }

    private bool WasTPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.T);
#endif
    }
}