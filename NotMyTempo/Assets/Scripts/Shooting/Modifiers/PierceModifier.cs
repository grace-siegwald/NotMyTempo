using UnityEngine;
using System.Collections.Generic;

/// <summary>
///     A single beam of energy that can pass through enemies. 
/// </summary>
public class PierceModifier : WeaponModifier
{
    [Header("Pierce")]
    [Tooltip("How many enemies the shot passes through. 3 = it can hit 4 enemies in a line (because it's passing through 3)")]
    [Min(0)]
    [SerializeField] private int enemiesToPierce = 3;
    [Tooltip("Beam duration x this, so the beam lingers.")]
    [SerializeField] private float beamDurationMultiplier = 4f;

    public override void ModifyShot(ShotData shot)
    {
        shot.PierceCount += enemiesToPierce;
        shot.BeamDuration *= beamDurationMultiplier;
    }
}
