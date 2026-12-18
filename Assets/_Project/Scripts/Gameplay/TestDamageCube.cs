using UnityEngine;

public class TestDamageCube : MonoBehaviour
{
    [SerializeField] private float damage = 25f;
    [SerializeField] private float cooldown = 1.5f;

    private float _nextHitTime;

    private void OnTriggerEnter(Collider other)
    {
        TryDealDamage(other);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryDealDamage(collision.collider);
    }

    private void TryDealDamage(Collider other)
    {
        if (Time.time < _nextHitTime) return;

        // Реагируем только на батискаф, игнорируя мелкие триггеры внутри самой сцены
        if (other.GetComponentInParent<SubmarineController>() == null) return;

        _nextHitTime = Time.time + cooldown;

        if (SubmarineHealth.Instance != null)
        {
            SubmarineHealth.Instance.TakeDamage(damage);
            Debug.Log($"[TestDamageCube] Удар по батискафу: -{damage} HP");
        }
    }
}