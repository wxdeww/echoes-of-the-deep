using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Bathyscaphe.Interaction
{
    /// <summary>
    /// Аналоговый одноосевой рычаг (например, рычаг скорости).
    /// Угол наклона рычага = плавное значение 0..1 (или -1..1), без щелчков вкл/выкл.
    /// Вешать на тот же объект, что и Handle (например, Speed_Lever_Handle).
    /// </summary>
    public class XRAnalogLever : XRBaseInteractable
    {
        public enum Axis { X, Y, Z }

        [Header("Ось вращения (локальная)")]
        public Axis rotationAxis = Axis.X;

        [Header("Пределы угла (градусы)")]
        [Tooltip("Рекомендовано по ТЗ: -30, проверено до -35")]
        public float minAngle = -30f;
        [Tooltip("Рекомендовано по ТЗ: 30, проверено до 35")]
        public float maxAngle = 30f;

        [Header("Поведение")]
        [Tooltip("Инвертировать направление, если после теста в Play Mode рычаг идёт не туда")]
        public bool invert = false;
        [Tooltip("Возвращать рычаг в 0, когда отпустили руку (как ручник). Для рычага скорости обычно НЕ нужно — он должен оставаться там, где поставили")]
        public bool springBackToZero = false;
        public float springSpeed = 5f;

        [Header("События")]
        [Tooltip("0 = minAngle, 1 = maxAngle")]
        public UnityEvent<float> onValueChanged01;
        [Tooltip("Сырое значение угла в градусах")]
        public UnityEvent<float> onAngleChanged;

        IXRSelectInteractor m_Interactor;
        float m_StartHandAngle;
        float m_StartObjectAngle;
        float m_CurrentAngle;

        public float CurrentAngle => m_CurrentAngle;
        public float Value01 => Mathf.InverseLerp(minAngle, maxAngle, m_CurrentAngle);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            m_Interactor = args.interactorObject;
            m_StartHandAngle = GetHandAngleAroundPivot();
            m_StartObjectAngle = m_CurrentAngle;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            m_Interactor = null;
        }

        void Update()
        {
            if (m_Interactor != null && IsSelected(m_Interactor))
            {
                float handAngleNow = GetHandAngleAroundPivot();
                float delta = Mathf.DeltaAngle(m_StartHandAngle, handAngleNow);
                if (invert) delta = -delta;

                float target = m_StartObjectAngle + delta;
                m_CurrentAngle = Mathf.Clamp(target, minAngle, maxAngle);
                Apply();
            }
            else if (springBackToZero)
            {
                m_CurrentAngle = Mathf.MoveTowards(m_CurrentAngle, 0f, springSpeed * Time.deltaTime);
                Apply();
            }
        }

        // Угол руки вокруг оси вращения, в системе координат родителя объекта
        float GetHandAngleAroundPivot()
        {
            Transform pivotParent = transform.parent != null ? transform.parent : transform;
            Vector3 handLocalPos = pivotParent.InverseTransformPoint(
                m_Interactor.GetAttachTransform(this).position) - transform.localPosition;

            switch (rotationAxis)
            {
                case Axis.X: return Mathf.Atan2(handLocalPos.y, handLocalPos.z) * Mathf.Rad2Deg;
                case Axis.Y: return Mathf.Atan2(handLocalPos.x, handLocalPos.z) * Mathf.Rad2Deg;
                default:     return Mathf.Atan2(handLocalPos.y, handLocalPos.x) * Mathf.Rad2Deg;
            }
        }

        void Apply()
        {
            Vector3 euler = transform.localRotation.eulerAngles;
            switch (rotationAxis)
            {
                case Axis.X: euler = new Vector3(m_CurrentAngle, 0f, 0f); break;
                case Axis.Y: euler = new Vector3(0f, m_CurrentAngle, 0f); break;
                case Axis.Z: euler = new Vector3(0f, 0f, m_CurrentAngle); break;
            }
            transform.localRotation = Quaternion.Euler(euler);

            onAngleChanged?.Invoke(m_CurrentAngle);
            onValueChanged01?.Invoke(Value01);
        }
    }
}
