using System.Collections.Generic;
using UnityEngine;

/// <summary>
///     Every fifth shot releases a wave of energy where it hits, damaging every enemy within its radius.
/// </summary>
public class AOEModifier : WeaponModifier
{
    [Header("AOE")]
    [Tooltip("Every Nth fired shot releases a wave. Fizzled shots don't count")]
    [Min(1)]
    [SerializeField] private int shotsPerWave = 5;
    [Tooltip("Radius of the wave, in meters")]
    [SerializeField] private float waveRadius = 4f;
    [Tooltip("Damage the wave deals to every enemy inside the radius")]
    [SerializeField] private float waveDamage = 3f;
    [Tooltip("Optional placeholder visual. A sphere scaled to the wave's size")]
    [SerializeField] private GameObject wavePrefab;
    [Tooltip("How long the placeholder visual stays, in seconds")]
    [SerializeField] private float waveVisualDuration = 0.2f;

    private int _shotsSinceWave;
    private bool _isWaveArmed;
    private Vector3 _lastWavePoint; // for the debug gizmo

    
    // Runs once per fired shot. Counts toward the next wave and arms it on every Nth shot.
    public override void ModifyShot(ShotData shot)
    {
        _shotsSinceWave++;

        bool isWaveShot = _shotsSinceWave >= shotsPerWave;
        if (isWaveShot)
        {
            _shotsSinceWave = 0;
            _isWaveArmed = true;
        }
    }
    // Runs once per pellet, where it landed. Only the first impact after arming releases the wave.
    public override void OnImpact(ShotData shot, Vector3 point)
    {
        if (!_isWaveArmed)
            return;

        _isWaveArmed = false; // disarm BEFORE releasing, so the other Spread pellets don't each set one off
        ReleaseWave(point);
    }
    // Toggling the modifier off starts the count over
    protected override void OnDisable()
    {
        base.OnDisable();
        _shotsSinceWave = 0;
        _isWaveArmed = false;
    }
    // Damages every enemy inside the radius once, and shows the placeholder visual
    private void ReleaseWave(Vector3 point)
    {
        Collider[] collidersInWave = Physics.OverlapSphere(point, waveRadius, Gun.ShootableLayers, QueryTriggerInteraction.Ignore);
        HashSet<IDamageable> damagedTargets = new HashSet<IDamageable>(); // so an enemy with several colliders only takes damage once

        foreach (Collider colliderInWave in collidersInWave)
        {
            IDamageable target = colliderInWave.GetComponentInParent<IDamageable>();
            bool isNewEnemy = target != null && damagedTargets.Add(target);
            if (isNewEnemy)
            {
                target.TakeDamage(waveDamage);
            }
        }

        _lastWavePoint = point;
        ShowWaveVisual(point);
    }
    private void ShowWaveVisual(Vector3 point)
    {
        if (wavePrefab == null)
            return;

        GameObject waveVisual = Instantiate(wavePrefab, point, Quaternion.identity);
        waveVisual.transform.localScale = Vector3.one * waveRadius * 2f; // Unity's sphere is 1 unit across, so diameter = radius x 2
        Destroy(waveVisual, waveVisualDuration);
    }
    // Draws the last wave's radius in the Scene view while the gun is selected
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(_lastWavePoint, waveRadius);
    }
}
