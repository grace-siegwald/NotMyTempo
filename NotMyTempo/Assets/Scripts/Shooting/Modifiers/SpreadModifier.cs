using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;

/// <summary>
///     A hard-hitting spread of energy. Easier to hit targets while sacrificing range
/// </summary>
public class SpreadModifier : WeaponModifier
{
    [Header("Spread")]
    [Tooltip("Total pellets per shot, including the center one")] [Min(1)]
    [SerializeField] private int pelletCount = 6;
    [Tooltip("Angle (in degrees) between the center pellet and the ring around it")]
    [SerializeField] private float spreadAngle = 8f;
    [Tooltip("Each pellet's damage = shot damage x this. At .35 does about 2x damage of every pellet hits")]
    [SerializeField] private float pelletDamageMultiplier = 0.35f;
    [Tooltip("Shot range x this. Lower = shorter range. At .4 range drops by over half")]
    [SerializeField] private float rangeMultiplier = 0.4f;

    
    /// <summary>
    /// calculates damage, range, and spread of the shot
    /// </summary>
    /// <param name="shot"></param>
    public override void ModifyShot(ShotData shot) // calculates damage, range, and spread of the shot
    {
        shot.Damage *= pelletDamageMultiplier;
        shot.Range *= rangeMultiplier;

        List<Vector3> centerDirections = new List<Vector3>(shot.Directions);
        shot.Directions.Clear();

        int ringPelletCount = pelletCount - 1; // we're doing the direction calculation to every pellet except center one
        foreach (var centerDirection in centerDirections)
        {
            shot.Directions.Add(centerDirection); // add the center pellet direction to the directions
            for (int i = 0; i < ringPelletCount; i++)
            {
                shot.Directions.Add(GetRingDirection(centerDirection, i, ringPelletCount)); // adds the surrounding pellet directions to directions
            }
        }
    }
    
    
    // Returns one pellet direction on a ring around the center direction.
    // ringIndex picks which slot on the ring, 0 to ringPelletCount - 1.
    private Vector3 GetRingDirection(Vector3 centerDirection, int ringIndex, int ringPelletCount)
    {
        float angleAroundRing = 360f / ringPelletCount * ringIndex;

        Quaternion aimRotation = Quaternion.LookRotation(centerDirection);
        Quaternion rollAroundRing = Quaternion.AngleAxis(angleAroundRing, Vector3.forward);
        Quaternion tiltOffCenter = Quaternion.AngleAxis(spreadAngle, Vector3.right);

        // Vector3.forward = start pointing straight ahead
        // tiltOffCenter = tip the direction "spreadAngle" degrees away from its center
        // rollAroundRing = spin that tilted direction around the center to its slot on the ring (slot 0 is 0 degrees, slot 1 is 72 degrees, etc)
        // aimRotation = rotate the whole things so "straight ahead" points where the shot was aimed :)
        return aimRotation * rollAroundRing * tiltOffCenter * Vector3.forward;
    }
}
