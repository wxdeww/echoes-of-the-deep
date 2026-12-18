using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AbyssTentacle : MonoBehaviour
{
    public enum TentacleMode
    {
        BackgroundIdle, // Постоянно извивается у босса на фоне
        Attack          // Прячется под землёй, выскакивает перед стеклом и бьёт
    }

    [Header("Режим работы")]
    public TentacleMode mode = TentacleMode.BackgroundIdle;
    [Tooltip("Для режима Attack: поставь галочку, чтобы сразу увидеть цикл атак в Play без менеджера босса")]
    public bool autoTestLoop = false;

    [Header("Форма 3D-щупальца")]
    [Min(2f)] public float length = 11f;
    [Min(0.05f)] public float baseRadius = 0.65f;
    [Min(0.01f)] public float tipRadius = 0.06f;
    [Range(8, 36)] public int lengthSegments = 22;
    [Range(6, 16)] public int radialSegments = 10;
    [Tooltip("Органические кольца-утолщения вдоль щупальца")]
    [Range(0f, 0.25f)] public float organicRipple = 0.08f;

    [Header("Направление и изгиб (в локальных осях)")]
    [Tooltip("Куда тянется верхушка (например, (-1.5, 1, -2) — вверх и чуть к стеклу)")]
    public Vector3 bendDirection = new Vector3(0.4f, 0f, -0.5f);
    [Tooltip("Насколько сильно кончик закручивается крючком")]
    public float tipCurl = 1.6f;

    [Header("Живое движение")]
    public float swaySpeed = 1.6f;
    public float swayAmplitude = 1.1f;
    public float waveFrequency = 2.4f;
    [Tooltip("Случайный сдвиг фазы, чтобы щупальца не двигались синхронно")]
    public float phaseOffset = 0f;

    [Header("Параметры атаки (для режима Attack)")]
    public float emergeDuration = 0.55f;
    public float windupDuration = 2.6f;
    public float strikeDuration = 0.22f;
    public float retreatDuration = 0.65f;
    public float repelRequiredSeconds = 0.9f;
    [Tooltip("Дочерний объект с BoxCollider (IsTrigger) для отпугивания сканером")]
    public Transform hitZoneTracker;
    [ColorUsage(false, true)]
    public Color attackWarningEmission = new Color(2.5f, 0.15f, 0.15f);

    public bool IsAttacking => _attackRoutine != null;

    private Mesh _mesh;
    private MeshFilter _meshFilter;
    private MeshRenderer _meshRenderer;
    private MaterialPropertyBlock _propBlock;

    private readonly List<Vector3> _verts = new List<Vector3>();
    private readonly List<Vector3> _normals = new List<Vector3>();
    private readonly List<Vector2> _uvs = new List<Vector2>();
    private readonly List<int> _tris = new List<int>();
    private Vector3[] _spinePoints;

    private float _emerge01 = 1f;
    private float _strike01 = 0f;
    private float _warningGlow = 0f;
    private float _repelProgress = 0f;
    private bool _repelled;
    private Coroutine _attackRoutine;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void OnEnable()
    {
        EnsureComponents();
        if (Mathf.Approximately(phaseOffset, 0f) && Application.isPlaying)
            phaseOffset = UnityEngine.Random.Range(0f, 100f);

        _emerge01 = (mode == TentacleMode.Attack && Application.isPlaying) ? 0f : 1f;
        _strike01 = 0f;
        _warningGlow = 0f;

        RebuildMesh(0f);

        if (Application.isPlaying && mode == TentacleMode.Attack && autoTestLoop)
            StartCoroutine(AutoTestLoopRoutine());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        _attackRoutine = null;
    }

    private void OnDestroy()
    {
        if (_mesh != null)
        {
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }
    }

    private void Update()
    {
        float time = Application.isPlaying ? Time.time : 0f;

        if (Application.isPlaying && mode == TentacleMode.Attack && _emerge01 <= 0.001f)
        {
            if (_meshRenderer.enabled) _meshRenderer.enabled = false;
            if (hitZoneTracker != null && hitZoneTracker.gameObject.activeSelf)
                hitZoneTracker.gameObject.SetActive(false);
            return;
        }

        if (!_meshRenderer.enabled) _meshRenderer.enabled = true;
        RebuildMesh(time);
        _warningGlow = Mathf.MoveTowards(_warningGlow, 0f, Time.deltaTime * 4f);
        UpdateEmission();
    }

    [ContextMenu("Тест атаки")]
    public void DebugTriggerAttack()
    {
        if (!Application.isPlaying) return;
        StartAttack();
    }

    /// <summary>Запускает цикл: выныривание -> замах с красным свечением -> удар или отступление</summary>
    public void StartAttack(Action onHitPlayer = null, Action onRepelled = null)
    {
        if (mode != TentacleMode.Attack || _attackRoutine != null) return;
        _attackRoutine = StartCoroutine(AttackSequenceRoutine(onHitPlayer, onRepelled));
    }

    /// <summary>Вызывается сканером, когда игрок держит луч на HitZone щупальца</summary>
    public void ApplyScannerRepel(float deltaTime)
    {
        if (_attackRoutine == null || _repelled) return;
        _warningGlow = 1.4f; // Загорается красным только пока бьёт луч
        _repelProgress += deltaTime;
        if (_repelProgress >= repelRequiredSeconds)
            _repelled = true;
    }

    public void ForceRetreat()
    {
        if (_attackRoutine != null)
            _repelled = true;
    }

    private IEnumerator AutoTestLoopRoutine()
    {
        yield return new WaitForSeconds(1.2f);
        while (true)
        {
            StartAttack();
            while (IsAttacking) yield return null;
            yield return new WaitForSeconds(2.5f);
        }
    }

    private IEnumerator AttackSequenceRoutine(Action onHitPlayer, Action onRepelled)
    {
        _repelProgress = 0f;
        _repelled = false;
        _strike01 = 0f;

        if (hitZoneTracker != null)
            hitZoneTracker.gameObject.SetActive(true);

        // 1. Резкое появление из-под дна
        float t = 0f;
        while (t < emergeDuration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.05f, emergeDuration));
            _emerge01 = 1f - Mathf.Pow(1f - k, 3f); // EaseOut
            yield return null;
        }
        _emerge01 = 1f;

        // 2. Замах перед стеклом (игрок может успеть отпугнуть сканером)
        t = 0f;
        while (t < windupDuration && !_repelled)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.1f, windupDuration));
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(6f, 20f, k));
            yield return null;
        }

        if (_repelled)
        {
            onRepelled?.Invoke();
        }
        else
        {
            // 3. Резкий удар в стекло батискафа
            t = 0f;
            while (t < strikeDuration)
            {
                t += Time.deltaTime;
                _strike01 = Mathf.Clamp01(t / Mathf.Max(0.05f, strikeDuration));
                yield return null;
            }

            onHitPlayer?.Invoke();
            yield return new WaitForSeconds(0.15f);
        }

        if (hitZoneTracker != null)
            hitZoneTracker.gameObject.SetActive(false);

        // 4. Уход обратно под дно
        float startEmerge = _emerge01;
        float startStrike = _strike01;
        float startGlow = _warningGlow;
        t = 0f;
        while (t < retreatDuration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.05f, retreatDuration));
            _emerge01 = Mathf.Lerp(startEmerge, 0f, k * k);
            _strike01 = Mathf.Lerp(startStrike, 0f, k);
            _warningGlow = Mathf.Lerp(startGlow, 0f, k);
            yield return null;
        }

        _emerge01 = 0f;
        _strike01 = 0f;
        _warningGlow = 0f;
        _attackRoutine = null;
    }

    private void EnsureComponents()
    {
        if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
        if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
        if (_propBlock == null) _propBlock = new MaterialPropertyBlock();

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "ProceduralTentacleMesh" };
            _mesh.hideFlags = HideFlags.DontSave;
            _mesh.MarkDynamic();
            _meshFilter.sharedMesh = _mesh;
        }
    }

    private void UpdateEmission()
    {
        if (_meshRenderer == null) return;
        _meshRenderer.GetPropertyBlock(_propBlock);
        _propBlock.SetColor(EmissionColorId, attackWarningEmission * _warningGlow);
        _meshRenderer.SetPropertyBlock(_propBlock);
    }

    private void RebuildMesh(float time)
    {
        EnsureComponents();

        int rings = Mathf.Max(4, lengthSegments);
        int sides = Mathf.Max(5, radialSegments);

        if (_spinePoints == null || _spinePoints.Length != rings + 1)
            _spinePoints = new Vector3[rings + 1];

        float currentLength = length * Mathf.Clamp01(_emerge01);
        float activeSwaySpeed = swaySpeed * (1f + _warningGlow * 0.9f);

        // 1. Строим плавную кривую позвоночника щупальца
        for (int i = 0; i <= rings; i++)
        {
            float u = i / (float)rings; // 0 = корень, 1 = кончик
            float weight = u * u;       // корень неподвижен, кончик гуляет широко

            // Базовая вертикаль + наклон к игроку/стороне
            Vector3 p = Vector3.up * (u * currentLength);
            p += bendDirection * (weight * currentLength * 0.38f);

            // Закручивание кончика крючком
            float curlAngle = u * u * tipCurl;
            p.z -= Mathf.Sin(curlAngle) * u * currentLength * 0.14f;
            p.y -= (1f - Mathf.Cos(curlAngle)) * u * currentLength * 0.1f;

            // Живые волны в двух плоскостях
            float wave1 = Mathf.Sin(time * activeSwaySpeed - u * waveFrequency + phaseOffset);
            float wave2 = Mathf.Cos(time * (activeSwaySpeed * 0.73f) - u * (waveFrequency * 1.35f) + phaseOffset * 1.7f);
            p.x += wave1 * swayAmplitude * weight;
            p.z += wave2 * (swayAmplitude * 0.65f) * weight;

            // Рывок в сторону стекла во время удара (вдоль -Z)
            if (_strike01 > 0f)
            {
                p.z -= _strike01 * weight * currentLength * 0.42f;
                p.y -= _strike01 * weight * currentLength * 0.18f;
            }

            _spinePoints[i] = p;
        }

        // Обновляем позицию HitZone по середине верхней части щупальца
        if (hitZoneTracker != null && Application.isPlaying)
        {
            int trackIdx = Mathf.Clamp(Mathf.RoundToInt(rings * 0.65f), 0, rings);
            hitZoneTracker.localPosition = _spinePoints[trackIdx];
        }

        // 2. Генерируем объёмную 3D-трубку с плавным поворотом сечений (без перекручивания)
        _verts.Clear();
        _normals.Clear();
        _uvs.Clear();
        _tris.Clear();

        Vector3 prevTangent = (_spinePoints[1] - _spinePoints[0]).normalized;
        if (prevTangent.sqrMagnitude < 0.0001f) prevTangent = Vector3.up;

        Vector3 refAxis = Mathf.Abs(Vector3.Dot(prevTangent, Vector3.right)) > 0.9f ? Vector3.forward : Vector3.right;
        Vector3 normal = Vector3.Cross(prevTangent, refAxis).normalized;

        int ringVertCount = sides + 1;

        for (int i = 0; i <= rings; i++)
        {
            float u = i / (float)rings;
            Vector3 tangent;
            if (i == 0) tangent = (_spinePoints[1] - _spinePoints[0]).normalized;
            else if (i == rings) tangent = (_spinePoints[rings] - _spinePoints[rings - 1]).normalized;
            else tangent = (_spinePoints[i + 1] - _spinePoints[i - 1]).normalized;

            if (tangent.sqrMagnitude < 0.0001f) tangent = prevTangent;

            Quaternion deltaRot = Quaternion.FromToRotation(prevTangent, tangent);
            normal = (deltaRot * normal);
            normal = (normal - tangent * Vector3.Dot(normal, tangent)).normalized;
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.forward;
            Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
            prevTangent = tangent;

            // Плавное сужение от корня к острому кончику + лёгкая органическая ребристость
            float radius = Mathf.Lerp(baseRadius, tipRadius, Mathf.Pow(u, 0.78f));
            if (i == rings) radius = 0.005f; // закрываем самый кончик в точку
            else if (organicRipple > 0f)
                radius *= 1f + organicRipple * Mathf.Sin(u * 28f);

            for (int j = 0; j <= sides; j++)
            {
                float v = j / (float)sides;
                float angle = v * Mathf.PI * 2f;
                Vector3 radialDir = Mathf.Cos(angle) * normal + Mathf.Sin(angle) * binormal;

                _verts.Add(_spinePoints[i] + radialDir * radius);
                _normals.Add(radialDir);
                _uvs.Add(new Vector2(v, u * 4f));
            }
        }

        // Индексы треугольников
        for (int i = 0; i < rings; i++)
        {
            int rowA = i * ringVertCount;
            int rowB = (i + 1) * ringVertCount;
            for (int j = 0; j < sides; j++)
            {
                int v00 = rowA + j;
                int v01 = rowA + j + 1;
                int v10 = rowB + j;
                int v11 = rowB + j + 1;

                _tris.Add(v00);
                _tris.Add(v01);
                _tris.Add(v10);

                _tris.Add(v01);
                _tris.Add(v11);
                _tris.Add(v10);
            }
        }

        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetNormals(_normals);
        _mesh.SetUVs(0, _uvs);
        _mesh.SetTriangles(_tris, 0);
        _mesh.RecalculateBounds();
    }
}