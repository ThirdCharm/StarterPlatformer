using System;
using Godot;

namespace StarterPlatformer.Scenes.Player;

public partial class Player : CharacterBody2D
{
    
    [ExportGroup("Movement Control")]
    [ExportSubgroup("Physics Controllers")]
    [Export(PropertyHint.None, "suffix:pixels")]
    public float MaxJumpHeight
    {
        get => _maxJumpHeight;
        set
        {
            _maxJumpHeight = value;
            CalculatePhysics();
        }
    }
    private float _maxJumpHeight = 70F;

    [Export(PropertyHint.None, "suffix:seconds")]
    private float TimeToApex
    {
        get => _timeToApex;
        set
        {
            _timeToApex = value;
            CalculatePhysics();
        }
    }
    private float _timeToApex = 0.17F;

    [Export]
    public float RunSpeed
    {
        get => _runSpeed;
        set
        {
            _runSpeed = value;
            CalculatePhysics();
        }
    }
    private float _runSpeed = 150F;

    [Export]
    public float GroundFrictionMult
    {
        get => _groundFrictionMult;
        set
        {
            _groundFrictionMult = value;
            CalculatePhysics();
        }
    }
    private float _groundFrictionMult = 20F;

    [Export]
    public float AirFrictionMult
    {
        get => _airFrictionMult;
        set
        {
            _airFrictionMult = value;
            CalculatePhysics();
        }
    }
    private float _airFrictionMult = 0.8F;
    
    [Export] public int PushForce { get; set; } = 50;

    public float Gravity { get; private set; }
    public float JumpSpeed { get; private set; }
    public float ApexGravity { get; private set; }
    public float GroundFriction { get; private set; }
    public float AirFriction { get; private set; }

    [ExportSubgroup("Jump Buffers")]
    [Export(PropertyHint.None, "suffix:seconds")]
    public double EarlyJumpBuffer { get; set; } = 0.1;

    [Export(PropertyHint.None, "suffix:seconds")]
    public double CoyoteTimeBuffer { get; set; } = 0.1;

    public double CoyoteTimeElapsed { get; set; }
    public bool CoyoteTimeExpired { get; set; }
    
    [ExportGroup("Node References")]
    [Export]
    public CollisionShape2D PlayerCollision { get; set; }

    [Export]
    public Camera2D Camera { get; set; }


    #region Fields

    private PlayerState _currentState;
    private string _currentStateName;
    private double _timeSinceStartHoldingJump;
    private double _timeSinceLeftGround;
    private AnimatedSprite2D _sprite;
    private bool _isFacingLeft;
    private RayCast2D _posBonkCheck;
    private RayCast2D _posBonkBuffer;
    private RayCast2D _negBonkCheck;
    private RayCast2D _negBonkBuffer;

    #endregion
    
    #region Classes/Enums

    public class InputInfo
    {
        public Vector2 InputDirection { get; init; }
        public bool IsPushingJump { get; init; }
        public bool IsPushingCrouch { get; init; }
        public bool IsPushingDash { get; init; }
        public bool IsPushingGrapple { get; init; }
        public bool IsPushingMelee { get; init; }
    }

    public enum JumpType
    {
        None,
        Normal,
        CoyoteTime,
        BoostJump,
    }

    #endregion
    
    
    #region Override Methods

    public override void _Ready()
    {
        CalculatePhysics();

        // These should probably be moved to actual node reference exports like there is for PlayerCollision and Camera
        _sprite = GetNode<AnimatedSprite2D>("Sprite"); 
        _posBonkCheck = GetNode<RayCast2D>("Sprite/PosBonkCheck");
        _posBonkBuffer = GetNode<RayCast2D>("Sprite/PosBonkBuffer");
        _negBonkCheck = GetNode<RayCast2D>("Sprite/NegBonkCheck");
        _negBonkBuffer = GetNode<RayCast2D>("Sprite/NegBonkBuffer");

        _currentState = new IdleState(this);

        PlayerCollision.Disabled = false;
    }

    public override void _Process(double delta)
    {
    }

    public override void _PhysicsProcess(double delta)
    {
        var inputs = GetInputs();

        if (!inputs.IsPushingJump)
            _timeSinceStartHoldingJump = 0;
        else
            _timeSinceStartHoldingJump += delta;

        if (IsOnFloor())
            _timeSinceLeftGround = 0;
        else
            _timeSinceLeftGround += delta;

        var newState = _currentState.HandleInput(this, inputs, delta);

        if (newState != null)
            ChangeState(newState);

        MoveAndSlide();
    }

    #endregion
    
    #region Public Methods

    private void ToggleHitboxes(bool turnOn)
    {
        PlayerCollision.Disabled = !turnOn;
    }

    public JumpType CanJump()
    {
        if (!IsOnFloor() && !CoyoteTimeExpired && _timeSinceStartHoldingJump < _timeSinceLeftGround)
            return JumpType.CoyoteTime;

        if (IsOnFloor() && _timeSinceStartHoldingJump < EarlyJumpBuffer)
            return JumpType.Normal;
        return JumpType.None;
    }

    public void ResetJumpBuffers()
    {
        CoyoteTimeExpired = false;
        CoyoteTimeElapsed = 0;
    }

    public void NudgePlayer(int nudgeAmount, Vector2 nudgeEnterVelocity)
    {
        var playerPos = GlobalPosition;
        Velocity = nudgeEnterVelocity;
        GlobalPosition = new Vector2(playerPos.X + nudgeAmount, playerPos.Y);
    }

    public void ChangeAnimation(string animation)
    {
        if (_sprite.Animation != animation)
            _sprite.Play(animation);
    }

    // public void AddHealth() => Health += 1;

    public void FaceLeft() => SetFaceDirection(true);

    public void FaceRight() => SetFaceDirection(false);

    public bool ShouldNudgePositive() =>
        _negBonkCheck.IsColliding() && !_negBonkBuffer.IsColliding();

    public bool ShouldNudgeNegative() =>
        _posBonkCheck.IsColliding() && !_posBonkBuffer.IsColliding();

    public void ChangeColor(Color color) => _sprite.Modulate = color;

    #endregion

    #region Private Methods

    private void CalculatePhysics()
    {
        // Jump Physics
        Gravity = (float)(2 * MaxJumpHeight / Math.Pow(TimeToApex, 2));
        ApexGravity = Gravity / 2;
        JumpSpeed = (float)Math.Sqrt(2 * MaxJumpHeight * Gravity);

        ProjectSettings.SetSetting("physics/2d/default_gravity", Gravity); // Sync w/ whole project

        // Movement Physics
        GroundFriction = RunSpeed * GroundFrictionMult;
        AirFriction = GroundFriction * AirFrictionMult;
    }

    private void ChangeState(PlayerState newState)
    {
        _currentState = newState;
        _currentStateName = newState.Name;
    }

    private static InputInfo GetInputs()
    {
        var inputInfo = new InputInfo
        {
            InputDirection = Input.GetVector("move_left", "move_right", "move_up", "move_down"),
            IsPushingJump = Input.IsActionPressed("jump"),
            IsPushingCrouch = Input.IsActionPressed("move_down"),
        };

        return inputInfo;
    }

    private void SetFaceDirection(bool faceLeft)
    {
        _isFacingLeft = faceLeft;
        _sprite.FlipH = !_isFacingLeft;
    }

    #endregion
}