using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FMODUnity;

/// <summary>
/// Knows what a shot does :)
/// The weapon "type": what a shot does once it's fired (damage, range, hitscan or projectile, effects).
/// It never reads input. It reads the beat window only for shot heat; a FireArchetype decides
/// WHEN to call Fire(), so any gun type can use any archetype.
/// </summary>
public class Gun : MonoBehaviour
{
    [Header("Stats")]
    [Tooltip("Damage of one shot before the archetype's multiplier is applied")]
    [SerializeField] private float damage = 1f;
    [Tooltip("Minimum seconds between shots")]
    [SerializeField] private float fireCooldown = 0.25f;
    [Tooltip("Force added to rigidbodies that get hit")]
    [SerializeField] private float hitForce = 100f;

    [Header("Delivery")]
    [Tooltip("Hitscan = instant raycast with a laser line. Projectile = spawns a physical bullet")]
    [SerializeField] private DeliveryMethod deliveryMethod = DeliveryMethod.Hitscan;
    [Tooltip("The muzzle. Laser lines and projectiles start here")]
    [SerializeField] private Transform muzzle;

    [Header("Hitscan")]
    [Tooltip("How far a hitscan shot reaches, in Unity units")]
    [SerializeField] private float range = 50f;
    [Tooltip("Layers the gun can hit. The Player layer is always removed so you can't shoot yourself")]
    [SerializeField] private LayerMask shootableLayers;
    [Tooltip("How long the laser line stays visible, in seconds")]
    [SerializeField] private float laserDuration = 0.07f;
    [Tooltip("Spawned once per bullet to draw the shot")]
    [SerializeField] private BeamTracer beamPrefab;

    [Header("Projectile")]
    [Tooltip("Prefab with ProjectileShoot and Rigidbody used for projectile delivery.")]
    [SerializeField] private GameObject projectilePrefab;
    [Tooltip("Force applied to the projectile along the muzzle forward direction.")]
    [SerializeField] private float projectileForce = 1500f;

    [Header("Overheat")]
    [Tooltip("Optional heat mechanic on this gun. Leave empty for a gun without overheating.")]
    [SerializeField] private WeaponOverheat overheat;
    [Tooltip("Music timing source used only to read the beat window for shot heat. The archetype still judges actions.")]
    [SerializeField] private Conductor heatConductor;

    [Header("FMOD")]
    [SerializeField] private EventReference enemyHitSFX;
    [SerializeField] private EventReference environmentHitSFX;

    private Camera _camera;
    private WeaponModifier[] _modifiers; // array of modifiers the gun can have
    private float nextFireTime;

    public enum DeliveryMethod { Hitscan, Projectile }

    public bool IsReady { get { return Time.timeScale > 0f && Time.time >= nextFireTime && (overheat == null || overheat.CanFire); } }
    
    //FMOD
    public bool IsOverheated
    {
        get { return overheat != null && !overheat.CanFire; }
    }

    public LayerMask ShootableLayers { get { return shootableLayers; } } // read-only, with the Player layer already removed in Awake


    // Fires one shot right now with the given damage multiplier (from the archetype). The archetype decides when to call this.
    public void Fire(float damageMultiplier)
    {
        // Keep the original Fire(float) API used by the team's FireArchetype scripts.
        if (!IsReady)
            return;

        // Read timing without JudgeAction(), which would emit a second judgement.
        bool onBeat = heatConductor != null && heatConductor.isWithinBuffer;
        if (overheat != null && !overheat.TryFire(onBeat))
            return;

        // sets the next time the gun can fire
        nextFireTime = Time.time + fireCooldown;
        
        ShotData shot = BuildBaseShot(damageMultiplier); // build the shot
        ApplyModifiers(shot);

        // fires the shot based on delivery method
        if (deliveryMethod == DeliveryMethod.Projectile)
        {
            FireProjectile(shot.Damage);
        }
        else
        {
            FireHitscan(shot);
        }
    }

    // gets all the coponents we need references to, and removes the Player layer from the shootable layers so you can't shoot yourself
    private void Awake()
    {
        if (overheat == null)
            overheat = GetComponent<WeaponOverheat>();
        if (heatConductor == null)
            heatConductor = FindFirstObjectByType<Conductor>();

        _camera = GetComponentInParent<Camera>();
        _modifiers = GetComponents<WeaponModifier>(); // plural, gets all of them modifiers
        shootableLayers &= ~LayerMask.GetMask("Player");
    }

    // Traces every pellet in the shot. The shot sound is played by the archetype (FMOD), not here.
    private void FireHitscan(ShotData shot)
    {
        foreach (Vector3 direction in shot.Directions)
        {
            TraceShot(shot, direction);
        }
    }
    private void FireProjectile(float damage)
    {
        GameObject projectile = Instantiate(projectilePrefab, muzzle.position, muzzle.rotation); // spawn a projectile at the muzzle position

        ProjectileShoot projectileShoot = projectile.GetComponent<ProjectileShoot>(); // get the ProjectileShoot component on the projectile
        projectileShoot.gunDamage = damage; // assign the damage to the projectile
        projectileShoot.hitForce = hitForce; // assign the hit force to the projectile

        projectile.GetComponent<Rigidbody>().AddForce(muzzle.forward * projectileForce); // add force to the projectile's rigidbody to shoot it forward
    }

    // Building shot data
    private ShotData BuildBaseShot(float damageMultiplier)
    {
        return new ShotData()
        {
            Damage = damage * damageMultiplier,
            Range = range,
            Origin = _camera.ViewportToWorldPoint(new Vector3(0.5f, 0.5f, 0f)), // the center of the camera's viewport
            Directions = {_camera.transform.forward},
            PierceCount = 0,
            BeamDuration = laserDuration
        };
    }
    // Applying modifiers
    private void ApplyModifiers(ShotData shot)
    {
        foreach (var modifier in _modifiers)
        {
            if (!modifier.isActiveAndEnabled)
                continue; 
            modifier.ModifyShot(shot);
        }
    }
    // Render the shot in game, calculate its interactions
    private void TraceShot(ShotData shot, Vector3 direction)
    {
        Vector3 endPoint = shot.Origin + direction * shot.Range; // where the beam ends if it hits nothing
        Vector3 lastHitPoint = endPoint; // the last thing this pellet touched, for OnImpact
        bool didHitAnything = false;
        int enemiesHit = 0;
        HashSet<IDamageable> damagedTargets = new HashSet<IDamageable>(); // so an enemy with several colliders only takes damage once


        RaycastHit[] hits = Physics.RaycastAll(shot.Origin, direction, shot.Range, shootableLayers, QueryTriggerInteraction.Ignore);
        Comparison<RaycastHit> closestFirst = (a, b) => a.distance.CompareTo(b.distance);
        Array.Sort(hits, closestFirst);

        foreach (RaycastHit hit in hits)
        {
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            bool isEnemy = target != null;

            bool isAlreadyDamaged = isEnemy && !damagedTargets.Add(target); // Add returns false if it was already in the set
            if (isAlreadyDamaged)
                continue;

            didHitAnything = true;
            lastHitPoint = hit.point;

            if (hit.rigidbody != null)
            {
                hit.rigidbody.AddForce(-hit.normal * hitForce);
            }

            if (!isEnemy) // walls and props stop the beam
            {
                PlayImpactSound(environmentHitSFX, hit.point);
                endPoint = hit.point;
                break;
            }

            PlayImpactSound(enemyHitSFX, hit.point);
            target.TakeDamage(shot.Damage);
            enemiesHit++;

            bool isOutOfPierces = enemiesHit > shot.PierceCount;
            if (isOutOfPierces)
            {
                endPoint = hit.point;
                break;
            }
        }

        if (didHitAnything)
        {
            NotifyImpact(shot, lastHitPoint);
        }

        BeamTracer beam = Instantiate(beamPrefab);
        beam.Show(muzzle.position, endPoint, shot.BeamDuration);
    }
    private void NotifyImpact(ShotData shot, Vector3 point)
    {
        foreach (var modifier in _modifiers)
        {
            if (!modifier.isActiveAndEnabled)
                continue; 
            modifier.OnImpact(shot, point);
        }
    }
    // Plays an FMOD one-shot at a hit point, if a sound is assigned
    private void PlayImpactSound(EventReference sound, Vector3 point)
    {
        if (!sound.IsNull)
        {
            RuntimeManager.PlayOneShot(sound, point);
        }
    }
}