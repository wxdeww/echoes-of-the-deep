using UnityEngine;
using UnityEngine.InputSystem;

public class AtlantisRailTour : MonoBehaviour
{
    [Header("Маршрут (расставь пустые точки по порядку)")]
    public Transform[] waypoints;

    [Header("Скорость и плавность")]
    [Tooltip("Максимальная скорость вперёд и назад (м/с)")]
    public float maxSpeed = 4.5f;

    [Tooltip("Плавность разгона и остановки")]
    public float speedSmoothness = 2.5f;

    [Tooltip("Плавность поворота батискафа вдоль маршрута")]
    public float rotationSmoothness = 3.0f;

    [Tooltip("Наклон носа на лестнице (для VR лучше 0.2 - 0.4)")]
    [Range(0f, 1f)]
    public float pitchMultiplier = 0.3f;

    [Header("Настройки рычага")]
    [Tooltip("Включи, если при толчке рычага вперёд батискаф едет назад")]
    public bool invertLever = false;
    public float startLockTime = 2.5f;

    private float lockTimer;
    private bool unlockedForMovement;
    [Header("Отладка (текущее значение рычага)")]
    [Range(-1f, 1f)]
    public float currentLeverInput = 0f;
    public bool allowKeyboardTest = true;

    private Transform subRoot;
    private CockpitLever cockpitLever;
    private float[] segmentLengths;
    private float totalLength;
    private float currentDistance;
    private float currentSpeed;
    private bool isInitialized;

    void Start()
    {
        if (waypoints == null || waypoints.Length < 2)
        {
            Debug.LogWarning("[AtlantisRailTour] Добавь минимум 2 точки в список Waypoints!");
            enabled = false;
            return;
        }

        segmentLengths = new float[waypoints.Length - 1];
        totalLength = 0f;
        for (int i = 0; i < waypoints.Length - 1; i++)
        {
            segmentLengths[i] = Vector3.Distance(waypoints[i].position, waypoints[i + 1].position);
            totalLength += segmentLengths[i];
        }

        GameObject subObj = GameObject.Find("Submarine_Root");
        if (subObj != null)
        {
            subRoot = subObj.transform;
            isInitialized = true;
        }

        // Находим твой скрипт рычага напрямую
        cockpitLever = FindFirstObjectByType<CockpitLever>();
        if (cockpitLever != null)
        {
            cockpitLever.ResetToZero(); // Сбрасываем прошлое движение в 0
        }
        else
        {
            Debug.LogWarning("[AtlantisRailTour] Не найден компонент CockpitLever на сцене!");
        }
    }

    void LateUpdate()
    {
        if (!isInitialized || subRoot == null || totalLength <= 0.01f) return;

        if (GameFlowManager.Instance != null && GameFlowManager.Instance.CurrentPhase == GamePhase.Menu)
        {
            lockTimer = 0f;
            unlockedForMovement = false;
            currentDistance = 0f;
            currentSpeed = 0f;
            GetPointOnPath(0f, out Vector3 startPos, out _);
            subRoot.position = startPos;
            return;
        }
        if (lockTimer < startLockTime)
        {
            lockTimer += Time.deltaTime;
            currentDistance = 0f;
            currentSpeed = 0f;
            currentLeverInput = 0f;
            if (cockpitLever != null) cockpitLever.ResetToZero();

            GetPointOnPath(0f, out Vector3 startPos, out _);
            subRoot.position = startPos;
            return;
        }

        // 2. Ждём, пока рычаг точно будет в нуле, чтобы старый наклон не запустил движение
        if (!unlockedForMovement)
        {
            if (cockpitLever == null || Mathf.Abs(cockpitLever.Value) < 0.05f)
            {
                unlockedForMovement = true;
            }
            else
            {
                GetPointOnPath(0f, out Vector3 startPos, out _);
                subRoot.position = startPos;
                return;
            }
        }
        float input = 0f;

        // 1. Читаем готовое значение (-1..1) прямо из CockpitLever
        if (cockpitLever != null)
        {
            input = cockpitLever.Value;
            if (invertLever) input = -input;
        }

        // 2. Клавиатура W / S для теста без очков
        if (allowKeyboardTest && Keyboard.current != null)
        {
            float keyInput = 0f;
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) keyInput += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) keyInput -= 1f;
            if (Mathf.Abs(keyInput) > 0.05f)
                input = keyInput;
        }

        currentLeverInput = input;

        // Итоговая скорость (0 при рычаге в центре)
        float targetSpeed = input * maxSpeed;

        // Ограничители в начале и в конце маршрута
        if (currentDistance >= totalLength && targetSpeed > 0f) targetSpeed = 0f;
        if (currentDistance <= 0f && targetSpeed < 0f) targetSpeed = 0f;

        currentSpeed = Mathf.Lerp(currentSpeed, targetSpeed, Time.deltaTime * speedSmoothness);
        currentDistance = Mathf.Clamp(currentDistance + currentSpeed * Time.deltaTime, 0f, totalLength);

        // Жёстко фиксируем позицию на рельсах в LateUpdate (убирает дёрганье от джойстика)
        GetPointOnPath(currentDistance, out Vector3 targetPos, out Vector3 forwardDir);
        subRoot.position = targetPos;

     
    }

    private void GetPointOnPath(float dist, out Vector3 position, out Vector3 direction)
    {
        float accumulated = 0f;
        for (int i = 0; i < segmentLengths.Length; i++)
        {
            float segLen = segmentLengths[i];
            if (dist <= accumulated + segLen || i == segmentLengths.Length - 1)
            {
                float t = segLen > 0.0001f ? (dist - accumulated) / segLen : 0f;
                position = Vector3.Lerp(waypoints[i].position, waypoints[i + 1].position, t);
                direction = (waypoints[i + 1].position - waypoints[i].position).normalized;
                return;
            }
            accumulated += segLen;
        }

        position = waypoints[0].position;
        direction = Vector3.forward;
    }

    void OnDrawGizmos()
    {
        if (waypoints == null || waypoints.Length < 2) return;
        Gizmos.color = Color.cyan;
        for (int i = 0; i < waypoints.Length - 1; i++)
        {
            if (waypoints[i] != null && waypoints[i + 1] != null)
            {
                Gizmos.DrawLine(waypoints[i].position, waypoints[i + 1].position);
                Gizmos.DrawSphere(waypoints[i].position, 0.5f);
            }
        }
        if (waypoints[waypoints.Length - 1] != null)
            Gizmos.DrawSphere(waypoints[waypoints.Length - 1].position, 0.7f);
    }
}