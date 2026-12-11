using UnityEngine;
using FMODUnity;
using FMOD.Studio;

// TODO: add description
public class DashAbility : MovementAbility
{
    // -- fields --
    private const int DashPriority = 30; // magic number for right now
    private const float MinimumRechargeTime = 0.01f;

    private float _rechargeProgress;
    private Vector3 _dashDirection;
    private float _elapsedDashTime;
    private float _entrySpeed;
    private bool _wasJumpCancelled;
    private float _beatScale; // 1 on-beat or Stats.OffBeatDashScale off-beat. Set once per dash.

    //FMOD
    [SerializeField] EventReference dashSFX;

    public override int Priority { get { return DashPriority; } }
    public int Charges { get; private set; }
    public override bool WantsToActivate()
    {
        return Charges > 0 && InputReader.HasBufferedDash;
    }

    public override void UpdatePassive(float deltaTime)
    {
        bool isFull = Charges >= Stats.DashCharges;
        if (isFull)
        {
            Charges = Stats.DashCharges;
            _rechargeProgress = 0f;
            return;
        }

        _rechargeProgress += deltaTime / Mathf.Max(MinimumRechargeTime, Stats.DashRechargeTime);
        if (_rechargeProgress >= 1f)
        {
            Charges++;
            _rechargeProgress -= 1f;
        }
    }
    public override void UpdateActive(float deltaTime)
    {
        _elapsedDashTime += deltaTime;
        Motor.Velocity = _dashDirection * Stats.DashSpeed;

        // if beat scale is less than 1 (off beat), isFinished is true earlier. That's how it scales Duration instead of Speed.
        bool isFinished = _elapsedDashTime >= Stats.DashDuration * _beatScale; 
        if (isFinished)
        {
            Stop();
        }
    }
    public override void OnJumpCancel()
    {
        _wasJumpCancelled = true;
    }
    protected override void OnBound()
    {
        Charges = Stats.DashCharges;
    }
    protected override void OnActivated()
    {
        //FMOD
        RuntimeManager.PlayOneShot(dashSFX);

        InputReader.ConsumeDash();
        Charges--;
        _elapsedDashTime = 0f;
        _wasJumpCancelled = false;
        _entrySpeed = Motor.HorizontalSpeed;

        if (Motor.HasMoveInput)
        {
            _dashDirection = Motor.WishDirection.normalized;
        }
        else
        {
            _dashDirection = Motor.transform.forward;
        }

        // only judge the beat once and store it, also check for conductor, better better
        bool isOnBeat = Conductor == null || Conductor.JudgeAction();
        if (isOnBeat)
        {
            _beatScale = 1f; // if its on beat, do not scale the dash duration at all
        }
        else
        {
            _beatScale = Stats.OffBeatDashScale; // if its off beat, DO scale the dash duration
        }
        Motor.Velocity = _dashDirection * Stats.DashSpeed;
    }
    protected override void OnDeactivated()
    {
        float exitSpeed; 
        if (_wasJumpCancelled)
        {
            exitSpeed = Mathf.Max(_entrySpeed, Stats.DashJumpSpeed * _beatScale);
        }
        else
        {
            exitSpeed = Mathf.Max(_entrySpeed, Stats.DashExitSpeed * _beatScale);
        }
        Motor.SetHorizontalVelocity(_dashDirection * exitSpeed);
    }
}
