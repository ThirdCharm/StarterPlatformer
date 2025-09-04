using System;
using Godot;

namespace StarterPlatformer.Scenes.Player;

public abstract class PlayerState
{
    public abstract string Name { get; }
    public abstract PlayerState HandleInput(Player player, Player.InputInfo inputs, double delta);

    private const float ApexGravityVelRange = 5F;

    protected static Vector2 GenericPositionUpdates(
        Player player,
        Player.InputInfo inputs,
        double delta
    )
    {
        var velocity = player.Velocity;

        if (inputs.InputDirection.X != 0)
        {
            // If you're in the air, keeps your velocity steady
            // Needs to be changed to allow better air control
            if (player.Velocity.X != 0 && !player.IsOnFloor())
                velocity.X = player.Velocity.X;
            else
                velocity.X = inputs.InputDirection.X < 0 ? -player.RunSpeed : player.RunSpeed;
            if (inputs.InputDirection.X < 0 && velocity.X < 0)
                player.FaceLeft();
            else
                player.FaceRight();
        }
        else
        {
            var drag = player.IsOnFloor() ? player.GroundFriction : player.AirFriction;
            velocity.X = Mathf.MoveToward(velocity.X, 0, drag * (float)delta);
        }

        if (player.IsOnFloor())
            return velocity;

        var grav = Math.Abs(velocity.Y) < ApexGravityVelRange ? player.ApexGravity : player.Gravity;
        velocity.Y += grav * (float)delta;
        return velocity;
    }
}

public class IdleState : PlayerState
{
    public override string Name => "Idle";

    public IdleState(Player player)
    {
        player.ChangeAnimation("idle");
    }

    public override PlayerState HandleInput(Player player, Player.InputInfo inputs, double delta)
    {
        player.Velocity = GenericPositionUpdates(player, inputs, delta);

        if (inputs.IsPushingJump)
        {
            var jumpType = player.CanJump();
            if (jumpType != Player.JumpType.None)
                return new JumpState(player, jumpType);
        }

        if (!player.IsOnFloor())
            return new FallState(player);

        // ReSharper disable once ConvertIfStatementToReturnStatement
        if (inputs.InputDirection.X == 0)
            return null;

        return new RunState(player);
    }
}

public class JumpState : PlayerState
{
    public override string Name => "Jump";

    private Vector2 _nudgeEnterVel = Vector2.Inf;
    private const int NudgeAmount = 6;

    private const float BoostJumpVertMult = 0.8F;
    private const float BoostJumpHorzMult = 1.1F;

    public JumpState(Player player, Player.JumpType jumpType)
    {
        player.ChangeAnimation("jump");

        var jumpSpeed = player.JumpSpeed;
        var horizSpeed = player.Velocity.X;

        // ReSharper disable once ConvertIfStatementToSwitchStatement
        if (jumpType == Player.JumpType.BoostJump)
        {
            jumpSpeed *= BoostJumpVertMult;
            horizSpeed *= BoostJumpHorzMult;
            player.ResetJumpBuffers();
            player.CoyoteTimeExpired = true; // So you can't infinitely jump up
            player.Velocity = new Vector2(horizSpeed, -jumpSpeed);
            return;
        }

        // If this was a CT jump, add additional jump speed proportional to how long the player has spent in CT
        if (jumpType == Player.JumpType.CoyoteTime)
            jumpSpeed += (float)(player.JumpSpeed * player.CoyoteTimeElapsed);

        player.ResetJumpBuffers();
        player.CoyoteTimeExpired = true; // So you can't infinitely jump up
        player.Velocity = new Vector2(horizSpeed, -jumpSpeed);
    }

    public override PlayerState HandleInput(Player player, Player.InputInfo inputs, double delta)
    {
        var velocity = GenericPositionUpdates(player, inputs, delta);

        player.Velocity = velocity;

        if (player.IsOnCeiling())
        {
            if (player.ShouldNudgeNegative())
            {
                player.NudgePlayer(-NudgeAmount, _nudgeEnterVel);
                return null;
            }

            if (player.ShouldNudgePositive())
            {
                player.NudgePlayer(NudgeAmount, _nudgeEnterVel);
                return null;
            }
        }

        _nudgeEnterVel = player.Velocity;

        if (player.Velocity.Y > 0)
            return new FallState(player);

        if (player.IsOnFloor())
            return player.Velocity == Vector2.Zero ? new IdleState(player) : new RunState(player);

        return null;
    }
}

public class FallState : PlayerState
{
    public override string Name => "Fall";

    public FallState(Player player)
    {
        player.ChangeAnimation("fall");
    }

    public override PlayerState HandleInput(Player player, Player.InputInfo inputs, double delta)
    {
        player.Velocity = GenericPositionUpdates(player, inputs, delta);

        if (!player.CoyoteTimeExpired)
        {
            if (player.CoyoteTimeElapsed >= player.CoyoteTimeBuffer)
            {
                player.CoyoteTimeElapsed = 0;
                player.CoyoteTimeExpired = true;
            }
            else
            {
                player.CoyoteTimeElapsed += delta;
            }
        }

        if (inputs.IsPushingJump)
        {
            var jumpType = player.CanJump();
            if (jumpType != Player.JumpType.None)
            {
                player.ResetJumpBuffers();
                return new JumpState(player, jumpType);
            }
        }

        if (!player.IsOnFloor())
            return null;

        player.ResetJumpBuffers();
        return player.Velocity == Vector2.Zero ? new IdleState(player) : new RunState(player);
    }
}

public class RunState : PlayerState
{
    public override string Name => "Run";

    public RunState(Player player)
    {
        player.ChangeAnimation("run");
    }

    public override PlayerState HandleInput(Player player, Player.InputInfo inputs, double delta)
    {
        player.Velocity = GenericPositionUpdates(player, inputs, delta);

        if (inputs.IsPushingJump)
        {
            var jumpType = player.CanJump();
            if (jumpType != Player.JumpType.None)
                return new JumpState(player, jumpType);
        }

        if (!player.IsOnFloor())
            return new FallState(player);

        if (inputs.InputDirection == Vector2.Zero & player.Velocity == Vector2.Zero)
            return new IdleState(player);

        return null;
    }
}
