using UnityEngine;
using System.Collections.Generic;
using Unity.Mathematics;
using FMODUnity;

/// <summary>
/// Handles all the velocity stuff and moves the CharacterController (hence "motor"). Also manages running and gravity!
/// The Player's pivot MUST be at its feet or else things break
/// 
/// Long story short, it does a bunch of velocity shit for different player states 
/// </summary>
[RequireComponent(typeof(CharacterController), typeof(PlayerInput))] // requires character controller and input reader
public class PlayerMotor : MonoBehaviour
{
    [Tooltip("All movement tuning. Create one with Assets > Create > Not My Tempo > Movement Stats.")]
    [SerializeField] private MovementStats _stats; // getting stat assest

    
    // Ground Detection Stuff
    [Header("Ground Detection")]
    [Tooltip("Defines what the player can stand on")]
    [SerializeField] private LayerMask _groundMask = Physics.DefaultRaycastLayers; // defines what the player can stand on
    [Tooltip("How far below the feet we 'look' for the ground")]
    [SerializeField] private float _groundProbeDistance = 0.15f; // how far below the feet we "look" for the ground
    [Tooltip("Small force on player to keep them pressed on ground")]
    [SerializeField] private float _groundStickyForce = 3f; // small force on player to keep them pressed on ground

    // Dimensions for Player Body
    [Header("Body")]
    [Tooltip("Capsule height when standing, m.")]
    [SerializeField] private float _standingHeight = 1.8f;
    [Tooltip("Capsule height when crouching or sliding, m.")]
    [SerializeField] private float _crouchHeight = 1f;
    [Tooltip("How fast the capsule shrinks or grows, m/s.")]
    [SerializeField] private float _heightChangeSpeed = 10f;


    // constants / getting components
    private CharacterController _controller;
    private PlayerInput _inputReader;
    private Conductor _conductor;
    private readonly List<MovementAbility> _abilities = new List<MovementAbility>();
    private Vector3 _velocity; // THE BIG HOMIE, THE MAN OF THE HOUR
    private const float RisingSpeedThreshold = 0.01f; // new stuff, not fully understood
    private const float GroundProbeRadiusScale = 0.9f; // new stuff, not fully understood
    private const float MinimumSlopeMoveSqrMagnitude = 0.0001f; // new stuff, not fully understood
    private const float MinimumInputSqrMagnitude = 0.01f;
    private float _lastGroundedTime = float.NegativeInfinity;
    private float _landedTime = float.NegativeInfinity;
    private int _airJumpsUsed; // number of air jumps that have been used by the player
    private bool _hasJumpedSinceGrounded; // has the player jumped since they've been on the ground? (needed bc coyoted time)
    private const float CapsuleCheckRadiusScale = 0.95f; // used for checking radius 
    private const float CapsuleCheckLift = 0.1f; // used for checking lift of capsule
    private const float HeightTolerance = 0.01f;

    [Header("Jump and Landing Audio")]
    [SerializeField] private EventReference jumpSFX;
    [SerializeField] private EventReference landingSFX;
    [SerializeField] private string landingParameterName = "Landing Distance";

    [SerializeField] private float hardLandingThreshold = 30f;

    [SerializeField] private float softLandingValue = 0f;
    [SerializeField] private float hardLandingValue = 1f;

    // Properties (using the get accessors to recalculate every time it's "read" in Update)
    public Vector3 HorizontalVelocity { get { return new Vector3(_velocity.x, 0f, _velocity.z); } }
    public float HorizontalSpeed { get { return HorizontalVelocity.magnitude; } }
    public bool IsGrounded { get; private set; } 
    public Vector3 GroundNormal { get; private set; } = Vector3.up; // the normal is the perpendicular vector pointing out from the plane
    public float TimeSinceGrounded { get { return Time.time - _lastGroundedTime; } } // tracks when the player was last grounded
    public float TimeSinceLanded { get { return Time.time - _landedTime; } } // tracks when the player landed
    public Vector3 WishDirection { get; private set; } // BASICALLY Where the player is "asking" or "wishes" to go this frame, from 1 to 0 :)
    public bool HasMoveInput { get { return WishDirection.sqrMagnitude > MinimumInputSqrMagnitude; } }
    public float StandingHeight { get { return _standingHeight; } }
    public float CurrentHeight { get { return _controller.height; } }
    public bool IsCrouched { get { return _controller.height < _standingHeight - HeightTolerance; } }
    public bool WantsToCrouch { get; set; } // set by abilities like "slide"
    

    // for the abilites to see:
    public PlayerInput InputReader { get { return _inputReader; } }
    public MovementStats Stats { get { return _stats; } }
    // reference to the active ability: the ability currently in control of the velocity (null if doing defualt movement)
    public MovementAbility ActiveAbility { get; private set; }
    public CharacterController Controller { get { return _controller; } }
    public LayerMask GroundMask { get { return _groundMask; } }
    public Conductor Conductor { get { return _conductor; }}
    public Vector3 Velocity
    {
        get { return _velocity; }
        set { _velocity = value; }
    }

    private void Awake() // runs as soon as the objects exists in the scene
    {
        _controller = GetComponent<CharacterController>();
        _inputReader = GetComponent<PlayerInput>();
        _conductor = GetComponentInChildren<Conductor>(true);
        if (_conductor == null)
        {
            Debug.LogError("PlayerMotor requires a Conductor component on this GameObject or one of its children.", this);
        }

        if (_stats == null)
        {
            Debug.LogError("PlayerMotor script needs a MovementStats asset to be assigned", this);
            enabled = false;
            return;
        }

        SetHeight(_standingHeight); // set the height of the player off rip

        // setup the abilities on the player, gets all the children of the base class MovementAbility
        foreach (MovementAbility ability in GetComponents<MovementAbility>())
        {
            ability.Bind(this);
            _abilities.Add(ability);
        }
    }
    private void Update() // BIG TIME MOVEMENT: check the world, change the velocity, and move!
    {
        float deltaTime = Time.deltaTime;
        bool isPaused = deltaTime <= 0;
        if (isPaused) // if we're paused we don't need to do any of this jazz
        {
            return;
        }
        
        // CHECK THE WORLD
        UpdateGrounded();
        UpdateHeight(deltaTime);
        WishDirection = CalculateWishDirection();

        // CHANGE  THE VELOCITY (two possible owners, defualt or ability)
        foreach (MovementAbility ability in _abilities)
        {
            ability.UpdatePassive(deltaTime); // passive update is an always food
        }
        TryActivateAbility();
        JumpOutOfAbility();

        if (ActiveAbility != null)
        {
            ActiveAbility.UpdateActive(deltaTime); // ability owns the velocity here
        }
        else
        {
            UpdateDefaultMovement(deltaTime); // defualt movement owns the velocity here
        }

        // MOVE
        bool shouldMoveController = ActiveAbility == null || !ActiveAbility.MovesTransformDirectly;
        if (shouldMoveController)
        {
            MoveController(deltaTime); // FINALLY where the movement actually happens!
        } 
    }
    
    // utility for setting hori velocity
    public void SetHorizontalVelocity(Vector3 horizontalVelocity)
    {
        _velocity.x = horizontalVelocity.x;
        _velocity.z = horizontalVelocity.z;
    }

    // exactly as it sounds, utility for applying gravity to the player (with a max)
    public void ApplyGravity(float deltaTime)
    {
        float gravity = _stats.Gravity;
        bool isFalling = _velocity.y < 0f; // decide if falling or not 

        if (isFalling)
        {
            gravity *= _stats.FallGravityMultiplier; // multiply gravity by the gravity multiplier
        }

        _velocity.y = Mathf.Max(_velocity.y - gravity * deltaTime, -_stats.MaxFallSpeed); // math.max to just give it a cap of the max fall speed
    }

    // utility for applying ground force to vertical velocity
    public void StickToGround()
    {
        _velocity.y = -_groundStickyForce;
    }
    
    // utility for ending the active ability
    public void StopAbility(MovementAbility ability)
    {
        bool isActiveAbility = ActiveAbility == ability;
        if (!isActiveAbility) // we do not need to stop abilities that are not active!
        {
            return; 
        }
        ActiveAbility = null;
        ability.Deactivate();
    }

    // ground/air movement 
    private void UpdateDefaultMovement(float deltaTime)
    {
        if (IsGrounded)
        {
            AccelerateOnGround(deltaTime);
            StickToGround();
        }
        else
        {
            AccelerateInAir(deltaTime);
            ApplyGravity(deltaTime);
        }
        TryJump();
    }
    // height logic
    private void UpdateHeight(float deltaTime)
    {
        float targetHeight; // empty target height
        if (WantsToCrouch) // if we want to crouch, assign target height to crouch height
        {
            targetHeight = _crouchHeight; 
        }
        else // else (standing), assign target height to standing height
        {
            targetHeight = _standingHeight; 
        }

        float currentHeight = _controller.height; // store current height of character
        if (Mathf.Approximately(currentHeight, targetHeight)) // if we're currently at the target height, get outa here
        {
            return;
        }

        bool isStandingUp = targetHeight > currentHeight;
        bool isBlockedOverhead = isStandingUp && !IsCapsuleFree(transform.position, targetHeight);
        if (isBlockedOverhead) // if we're blocked overhead, get outa here
        {
            return;
        }
        SetHeight(Mathf.MoveTowards(currentHeight, targetHeight, _heightChangeSpeed * deltaTime)); // where we actually change the height of the player
    }
    /// <summary> Resizes the capsule. The pivot is at the feet, so the feet stay planted and the head moves.</summary>
    private void SetHeight(float height) // always moves the center too, so the capsules bottom stays as the pivot
    {
        _controller.height = height;
        _controller.center = new Vector3(0f, height * 0.5f, 0f);
    }
    /// <summary> Would a capsule of this height fit with its feet at this position? Ignores the player's own collider. </summary>
    public bool IsCapsuleFree(Vector3 feetPosition, float height) // complicated check that I don't completely understand yet
    {
        float radius = _controller.radius * CapsuleCheckRadiusScale;
        Vector3 bottomSphereCenter = feetPosition + Vector3.up * (radius + CapsuleCheckLift);
        Vector3 topSphereCenter = feetPosition + Vector3.up * Mathf.Max(height - radius, radius + CapsuleCheckLift);
        Collider[] overlaps = Physics.OverlapCapsule(bottomSphereCenter, topSphereCenter, radius, _groundMask, QueryTriggerInteraction.Ignore);

        foreach (Collider overlap in overlaps)
        {
            if (overlap != _controller)
                {
                    return false;
                }
        }
        return true;
    }
    // DO THE THINGS
    private void TryJump()
    {
        if (!_inputReader.HasBufferedJump || !CanJump(out bool isGroundJump)) // if we can't jump, get outa here!
        {
            return;
        }
        _inputReader.ConsumeJump();

        //FMOD
        RuntimeManager.PlayOneShot(jumpSFX);

        if (!isGroundJump)
        {
            _airJumpsUsed++;
            RedirectMomentumTowardInput();
        }

        _hasJumpedSinceGrounded = true; // need this set for coyote time
        IsGrounded = false;
        _velocity.y = Mathf.Sqrt(2f * _stats.Gravity * _stats.JumpHeight); // I do NOT understand this maths bruv
    }
    // looks for the best candidate that fits all the conditions (if ability isn't already running,
    // its component is enabled, it outranks whatever is active, it outranks best candidate found so far, AND it wants control!)
    private void TryActivateAbility()
    {
        MovementAbility bestAbility = null; // empty ability
        foreach (MovementAbility ability in _abilities)
        {
            bool isAvailable = !ability.IsActive && ability.isActiveAndEnabled; // check if avaiable...
            bool outranksActive = ActiveAbility == null || ability.Priority > ActiveAbility.Priority; // ...and if it's higher priority...
            bool outranksBest = bestAbility == null || ability.Priority > bestAbility.Priority; // ...and the best candiate
            if (isAvailable && outranksActive && outranksBest && ability.WantsToActivate()) // if all of this is true, assign the ability
            {
                bestAbility = ability;
            }
        }

        if (bestAbility == null)
        {
            return;
        }
        if (ActiveAbility != null)
        {
            StopAbility(ActiveAbility);
        }
        ActiveAbility = bestAbility;
        bestAbility.Activate();
    }
    // jumping out of an ability, and the jump keeps the momentum (the jump happens in defualt movement right after)
    private void JumpOutOfAbility() // the motor stops the ability but doesn't touch the velocity!
    {
        // we can jump out of an ability if its the active ability, if it's a jump cancleable ability, and if we *have a jump* at the moment
        bool canJumpOut = ActiveAbility != null && ActiveAbility.CanJumpCancel && _inputReader.HasBufferedJump && CanJump(out _);
        if (!canJumpOut) // if we can't jump out of ability, get outa here!
        {
            return;
        }
        ActiveAbility.OnJumpCancel(); // what happens on jump cancel
        StopAbility(ActiveAbility); // stop da ability
    }
    
    // utility method for deciding if we can jump or not
    private bool CanJump(out bool isGroundJump) 
    {
        bool isInCoyoteTime = TimeSinceGrounded <= _stats.CoyoteTime && !_hasJumpedSinceGrounded;
        isGroundJump = IsGrounded || isInCoyoteTime;
        bool hasAirJumpLeft = _airJumpsUsed < _stats.AirJumps;

        return isGroundJump || hasAirJumpLeft; // return true if we're on ground or we have an air jump still
    }

    // kinda like a destiny style double jump: horizontal momentum swings toward your input and keeps its speed.
    private void RedirectMomentumTowardInput() // This is what lets a double jump turn a corner without losing speed FUN FUN FUN
    {
        if (!HasMoveInput) // if we don't have move input, get outa here !
        {
            return;
        }
        float speed = Mathf.Max(HorizontalSpeed, _stats.AirSpeed * WishDirection.magnitude); // speed takes whichever value is bigge
        SetHorizontalVelocity(WishDirection.normalized * speed);
    }

    // Gets the direction the player wants to go, converts it to World Direction (input is local, need to convert it)
    private Vector3 CalculateWishDirection()
    {
        Vector2 input = _inputReader.MoveInput;
        return transform.forward * input.y + transform.right * input.x; // converting to world direction
    }
    
    // calculates the accleration of the player while on the ground
    private void AccelerateOnGround(float deltaTime) // passing in same time we use in Update
    {
        Vector3 horizontalVelocity = HorizontalVelocity;
        float maxSpeed = _stats.GroundSpeed;
        if (IsCrouched) { maxSpeed *= _stats.CrouchSpeedMultiplier; }
        Vector3 targetVelocity = WishDirection * maxSpeed; // velocity is almost always direction * speed, vector maths baby
        
        float rate;
        bool isOverMaxSpeed = horizontalVelocity.magnitude > maxSpeed;
        
        // exactly one of the three branches run:
        if (isOverMaxSpeed)
        {
            rate = CalculateOverspeedDeceleration(horizontalVelocity);
        }
        else if (HasMoveInput) // if we have player input, accelerate
        {
            rate = _stats.GroundAcceleration;
        }
        else // decelerate 
        {
            rate = _stats.GroundDeceleration;
        }
        // "Move Towards" brings the hori velocity to the target velocity at a constant pace
        Vector3 newVelocity = Vector3.MoveTowards(HorizontalVelocity, targetVelocity, rate * deltaTime);
        SetHorizontalVelocity(newVelocity);
    }

    // how fast you "bleed" extra speed on the ground. You loose nothing during the landing grace period.
    // you blead speed slowly if you're pushing forward, and quickly of you break (input oposite direction)
    private float CalculateOverspeedDeceleration(Vector3 horizontalVelocity)
    {
        bool isInLandingGrace = TimeSinceLanded <= _stats.LandingGraceTime;
        if (isInLandingGrace)
        {
            return 0f;
        }

        bool isPushingAgainstMomentum = Vector3.Dot(WishDirection, horizontalVelocity) < 0f;
        bool isBreaking = !HasMoveInput || isPushingAgainstMomentum;
        if (isBreaking)
        {
            return _stats.GroundDeceleration;
        }
        return _stats.OverspeedDeceleration;
    }

    // for movement in the air, player isn't a dead fish y'know
    private void AccelerateInAir(float deltaTime)
    {
        if (!HasMoveInput) // if the player's not trying to do anything, get outa here
        {
            return; 
        }

        Vector3 horizontalVelocity = HorizontalVelocity;
        // speedCap takes whichever is bigger, your current speed (velocity magnitiude), or your current air speed
        // SO momentum you currently have is never taken away !
        float speedCap = Mathf.Max(horizontalVelocity.magnitude, _stats.AirSpeed); 
        Vector3 steeredVelocity = horizontalVelocity + WishDirection * (_stats.AirAcceleration * deltaTime);
        SetHorizontalVelocity(Vector3.ClampMagnitude(steeredVelocity, speedCap));
    }
    
    // finds the ground with a sphere cast
    private void UpdateGrounded()
    {
        bool wasGrounded = IsGrounded;
        
        float probeRadius = _controller.radius * GroundProbeRadiusScale;
        Vector3 probeOrigin = transform.position + _controller.center;
        float probeDistance = _controller.height * 0.5f - probeRadius + _controller.skinWidth + _groundProbeDistance;

        // SphereCast drags an invisible ball along a line and reports the first thing it hits
        bool didHitGround = Physics.SphereCast(probeOrigin, probeRadius, Vector3.down, out RaycastHit groundHit, probeDistance, _groundMask, QueryTriggerInteraction.Ignore); // longest bool ever, not sure what it means yet
        bool isWalkable = didHitGround && Vector3.Angle(groundHit.normal, Vector3.up) <= _controller.slopeLimit; // new stuff, not fully understood
        bool isRising = _velocity.y > RisingSpeedThreshold; // needed because probe would read grounded *close* to the ground when it shouldn't

        bool isControllerGrounded = _controller.enabled && _controller.isGrounded;
        IsGrounded = !isRising && (isWalkable || isControllerGrounded);
        if (isWalkable)
        {
            GroundNormal = groundHit.normal;
        }
        else
        {
            GroundNormal = Vector3.up;
        }

        if (IsGrounded)
        {
            _lastGroundedTime = Time.time;
        }

        bool hasJustLanded = IsGrounded && !wasGrounded;
        if (hasJustLanded) // reset air jumps 
        {
            //FMOD
            PlayLandingSound();

            _airJumpsUsed = 0;
            _hasJumpedSinceGrounded = false;
            _landedTime = Time.time;
        }
    }

    private void MoveController(float deltaTime) // new addition, not fully understood yet
    {
        Vector3 horizontalVelocity = HorizontalVelocity;
        Vector3 displacement;
        Vector3 positionBeforeMove = transform.position;

        bool isFollowingGround = IsGrounded && _velocity.y <= 0f;
        if (isFollowingGround)
        {
            Vector3 alongGround = Vector3.ProjectOnPlane(horizontalVelocity, GroundNormal); // just gets a vector that lies flat on the surface
            bool isMovingAlongGround = alongGround.sqrMagnitude > MinimumSlopeMoveSqrMagnitude;
            if (isMovingAlongGround)
            {
                alongGround = alongGround.normalized * horizontalVelocity.magnitude; // movement equation
            }
            displacement = (alongGround + Vector3.up * _velocity.y) * deltaTime; // movement equation
        }
        else
        {
            displacement = _velocity * deltaTime; // movement equation
        }

        CollisionFlags collisionFlags = _controller.Move(displacement);

        bool hitCeiling = (collisionFlags & CollisionFlags.Above) != 0;
        if (hitCeiling && _velocity.y > 0f)
        {
            _velocity.y = 0f;
        }
        bool hitWall = (collisionFlags & CollisionFlags.Sides) != 0;
        if (hitWall)
        {
            KeepOnlyVelocityThatHappened(positionBeforeMove, deltaTime);
        }
    }
    // After running into a wall, replaces the horizontal velocity with how far we actually moved.
    // Speed pushed into the wall is lost; speed sliding along it is kept.
    private void KeepOnlyVelocityThatHappened(Vector3 positionBeforeMove, float deltaTime)
    {
        Vector3 actualVelocity = (transform.position - positionBeforeMove) / deltaTime;
        Vector3 actualHorizontalVelocity = new Vector3(actualVelocity.x, 0f, actualVelocity.z);
        bool hasLostSpeed = actualHorizontalVelocity.sqrMagnitude < HorizontalVelocity.sqrMagnitude;
        if (hasLostSpeed)
        {
            SetHorizontalVelocity(actualHorizontalVelocity);
        }
    }

    //FMOD Hard vs. Soft Landings
    private void PlayLandingSound()
    {
        float impactSpeed = Mathf.Max(0f, -_velocity.y);

        bool isHardLanding = impactSpeed >= hardLandingThreshold;

        var landingInstance = RuntimeManager.CreateInstance(landingSFX);

        landingInstance.setParameterByName(
            landingParameterName,
            isHardLanding ? hardLandingValue : softLandingValue
        );

        landingInstance.set3DAttributes(
            RuntimeUtils.To3DAttributes(transform)
        );

        landingInstance.start();
        landingInstance.release();
    }

    // --- Beat Helpers ---
    // If we're going to be moving to the beat as well, we need these beat helpers copied from Fire Acrchtypes
    // Needed to correctly judge what beat an action happened
    protected int NearestBeat() // Rounds the current song time to the nearest beat and returns that beat number
    {
        return Mathf.RoundToInt(Conductor.SongTime / Conductor.SecondsPerBeat);
    }

    protected float BeatsSince(int beat) // returns same thing as above, but as a float, smoooooth decimal value
    {
        return Conductor.SongTime / Conductor.SecondsPerBeat - beat;
    }
}