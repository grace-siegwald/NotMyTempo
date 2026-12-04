using System;
using UnityEngine;

/// <summary>
/// Tracks player health, regeneration, and death.
/// Notifies listeners whenever health changes.
/// </summary>
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;

    [Header("Regeneration")]
    [Tooltip("Health restored per second.")]
    [SerializeField, Min(0f)] private float regenerationRate = 5f;

    [Tooltip("Seconds without taking damage before healing begins.")]
    [SerializeField, Min(0f)] private float regenerationDelay = 3f;

    public float MaxHealth => maxHealth;
    public float CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0f;

    public event Action<float, float> OnHealthChanged;
    public event Action OnDied;

    private float regenerationStartTime;

    private void Awake()
    {
        CurrentHealth = maxHealth;
    }

    private void Start()
    {
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    private void Update()
    {
        if (IsDead || CurrentHealth >= maxHealth || regenerationRate <= 0f)
            return;

        // Only heal for the part of this frame after the delay expires.
        float healingTime = Time.time - Mathf.Max(
            Time.time - Time.deltaTime, regenerationStartTime);

        if (healingTime <= 0f)
            return;

        CurrentHealth = Mathf.Min(
            maxHealth, CurrentHealth + regenerationRate * healingTime);

        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || damage <= 0f)
            return;

        // Each hit restarts the regeneration delay.
        regenerationStartTime = Time.time + regenerationDelay;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);

        if (IsDead)
            Die();
    }

    private void Die()
    {
        Debug.Log("Player died!");
        OnDied?.Invoke();
    }
}