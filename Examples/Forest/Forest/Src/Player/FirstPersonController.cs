using System.Numerics;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The Forest's first-person walker (docs/design/forest.md): a capsule <see cref="Character3D"/> with its origin at the feet, a head attached to it at eye height
/// (top − 0.12 m) and the <see cref="CameraView"/> attached to the head. These are its knobs; <see cref="Walker"/> is its state.
/// </summary>
/// <remarks>
/// <para><b>Look:</b> the mouse while it is captured (<see cref="MouseLook"/>) and the right stick (<c>look_*</c> actions, 0.15 radial deadzone, squared response). Yaw and
/// pitch both turn the head, not the body: the body's transform is physics interpolated (ADR 0024). The mouse is captured at start (<see cref="CaptureMouse"/>);
/// <c>pause</c> (Escape / Start) releases it and a click recaptures it (with a <see cref="PauseMenu"/>, the menu opens instead, <see cref="PlayerControl"/>).</para>
/// <para><b>Move:</b> <c>move_*</c> in the head's yaw frame, accelerating to walk, sprint (<c>sprint</c> held or <c>sprint_toggle</c>) or crouch (<c>crouch</c> held or
/// <c>crouch_toggle</c>) speed, scaled by <see cref="WaterQueries.WadeSpeedScale"/> and pushed by the water's flow; gravity, a jump with coyote time and a jump
/// buffer. The engine moves the character after the step's systems. Deeper than <see cref="MaxWadeImmersion"/> is a soft wall.</para>
/// <para><b>Head bob and footsteps:</b> the walked distance drives a vertical bob at the stride frequency and a sideways one at half of it, and sends a
/// <see cref="Footstep"/> once per <see cref="StrideLength"/> with the surface under the feet: <c>"water"</c> when wading, else the floor's
/// <see cref="FootstepSurface"/>, else the tag of the terrain's layer there, else <see cref="DefaultSurface"/>.</para>
/// </remarks>
[Component]
public struct FirstPersonController()
{
    /// <summary>Radial deadzone of the look stick.</summary>
    public const float LookDeadzone = 0.15f;

    /// <summary>Eye height below the top of the capsule, in metres.</summary>
    public const float EyeBelowTop = 0.12f;

    internal const float CrouchTransitionSeconds = 0.15f;

    /// <summary>Seconds off the floor before touching down again counts as a landing footstep.</summary>
    public const float LandingAirTime = 0.2f;

    /// <summary>Walk speed in m/s.</summary>
    public float WalkSpeed = 2.5f;

    public float SprintSpeed = 5f;

    public float CrouchSpeed = 1.3f;

    /// <summary>Acceleration towards the target speed on the floor, m/s².</summary>
    public float Acceleration = 14f;

    /// <summary>Fraction of <see cref="Acceleration"/> available in the air.</summary>
    public float AirControl = 0.3f;

    /// <summary>Upward speed of a jump (≈ 0.9 m at 9.81 m/s²).</summary>
    public float JumpVelocity = 4.2f;

    public float Gravity = 9.81f;

    /// <summary>Seconds after leaving a ledge a jump still works; also how long a jump press is buffered before landing.</summary>
    public float CoyoteTime = 0.1f;

    public float StandingHeight = 1.75f;

    public float CrouchHeight = 1.1f;

    public float Radius = 0.3f;

    /// <summary>Degrees per mouse count.</summary>
    public float MouseSensitivity = 0.1f;

    /// <summary>Degrees per second at full right-stick deflection.</summary>
    public float GamepadLookSpeed = 140f;

    public bool InvertY;

    /// <summary>Horizontal field of view in degrees; the camera's vertical FOV follows from the viewport's aspect.</summary>
    public float HorizontalFov = 90f;

    /// <summary>Capture the mouse when ready (the <c>++ --no-capture</c> game argument turns it off).</summary>
    public bool CaptureMouse = true;

    /// <summary>Head bob on or off (off for players prone to motion sickness).</summary>
    public bool HeadBob = true;

    /// <summary>Vertical bob in metres at walk speed (sideways is half).</summary>
    public float HeadBobAmount = 0.035f;

    /// <summary>Metres walked per footstep.</summary>
    public float StrideLength = 0.75f;

    /// <summary>Surface name when nothing under the feet names one.</summary>
    public StringName DefaultSurface = "default";

    /// <summary>Water column under the feet from which footsteps are <c>"water"</c>, in metres.</summary>
    public float WadeFootstepDepth = 0.05f;

    /// <summary>Immersion in metres the player cannot go beyond (no swimming): deeper water is a soft wall.</summary>
    public float MaxWadeImmersion = 1.2f;

    /// <summary>How much of the water's flow pushes the player.</summary>
    public float FlowPush = 0.3f;

    /// <summary>The camera's vertical FOV in degrees for a horizontal FOV at an aspect ratio (width / height).</summary>
    public static float VerticalFov(float horizontalDegrees, float aspect) =>
        float.RadiansToDegrees(2f * MathF.Atan(MathF.Tan(float.DegreesToRadians(horizontalDegrees) * 0.5f) / MathF.Max(aspect, 1e-3f)));

    /// <summary>The look stick's response: a 0.15 radial deadzone, then a squared curve (0..1 magnitude).</summary>
    public static Vector2 LookCurve(Vector2 stick)
    {
        var length = stick.Length();
        if (length <= LookDeadzone)
            return Vector2.Zero;
        var scaled = MathF.Min((length - LookDeadzone) / (1f - LookDeadzone), 1f);
        return stick / length * (scaled * scaled);
    }

    /// <summary>Applies persisted player settings (FOV, sensitivity, invert Y, pad look speed, head bob).</summary>
    public void ApplySettings(ForestSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        HorizontalFov = Math.Clamp(settings.HorizontalFov, 60f, 110f);
        MouseSensitivity = settings.MouseSensitivity;
        InvertY = settings.InvertY;
        GamepadLookSpeed = settings.GamepadLookSpeed;
        HeadBob = settings.HeadBob;
    }
}

/// <summary>One step of a <see cref="FirstPersonController"/>: an event, once per stride on the floor and on landing.</summary>
/// <param name="Walker">Who.</param>
/// <param name="Surface">What is under the feet (<see cref="ForestSoundBank"/>).</param>
public readonly record struct Footstep(Entity Walker, StringName Surface);

/// <summary>What a <see cref="FirstPersonController"/> is doing. <see cref="FirstPersonControllerSystems"/> adds it.</summary>
public struct Walker : IEntityReferences
{
    /// <summary>The head and the camera attached to it.</summary>
    public Entity Head, Camera;

    /// <summary>The view in radians: yaw 0 looks along −Z and positive turns left, positive pitch looks up, within ±89°.</summary>
    public float Yaw, Pitch;

    /// <summary>Whether it crouches, and sprints.</summary>
    public bool Crouching, Sprinting;

    /// <summary>Immersion of the feet in water at the last step (≤ 0 when dry), and the wading speed multiplier it gives (1 when dry).</summary>
    public float Immersion, WadeScale;

    /// <summary>Metres walked on the floor (drives the head bob and footsteps).</summary>
    public float Distance;

    /// <summary>The steps so far, and what the last one was on.</summary>
    public int Footsteps;

    public StringName LastSurface;

    internal bool CrouchToggled, SprintToggled, WasOnFloor;
    internal float HeadHeight, Coyote, JumpBuffer, AirTime, BobAmplitude;
    internal Vector3 Horizontal, LastPlace;
    internal bool Started;

    /// <summary>The view in degrees.</summary>
    public readonly float YawDegrees => float.RadiansToDegrees(Yaw);

    /// <summary>The view in degrees.</summary>
    public readonly float PitchDegrees => float.RadiansToDegrees(Pitch);

    /// <summary>Turns the view by <paramref name="yawDegrees"/> (positive: left) and <paramref name="pitchDegrees"/> (positive: up).</summary>
    public void AddLook(float yawDegrees, float pitchDegrees)
    {
        Yaw = MathF.IEEERemainder(Yaw + float.DegreesToRadians(yawDegrees), MathF.Tau);
        Pitch = Math.Clamp(Pitch + float.DegreesToRadians(pitchDegrees), float.DegreesToRadians(-89f), float.DegreesToRadians(89f));
    }

    /// <summary>The head's rotation.</summary>
    public readonly Quaternion Look => Quaternion.CreateFromYawPitchRoll(Yaw, Pitch, 0f);

    public void VisitEntities(EntityVisitor visitor)
    {
        visitor.Visit(ref Head);
        visitor.Visit(ref Camera);
    }
}

/// <summary>Walks and looks around with <see cref="FirstPersonController"/>s.</summary>
public static partial class FirstPersonControllerSystems
{
    private static readonly StringName s_water = "water";
    private static readonly List<Entity> s_overlaps = new(8);
    private static readonly CapsuleShape3D s_standProbe = new();

    /// <summary>Finds a new controller's head and camera; the head's authored rotation is the starting view.</summary>
    [System]
    private static void Prepare(World world, ResMut<InputState> input, Res<PlayerControl> control)
    {
        Entity player = default;
        foreach (var chunk in world.Query<FirstPersonController>())
            if (!chunk.Has<Walker>())
                player = chunk.Entities[0];
        if (player.IsNull)
            return;
        ref var controller = ref world.Get<FirstPersonController>(player);
        var walker = new Walker { WadeScale = 1f, AirTime = 1f, HeadHeight = controller.StandingHeight - FirstPersonController.EyeBelowTop };
        foreach (var chunk in world.Query<CameraView, Parent>()) // the camera is attached to the head, and the head to the player
        {
            var parents = chunk.ReadColumn<Parent>();
            for (var i = 0; i < chunk.Count; i++)
            {
                if (!world.TryGet<Parent>(parents[i].Value, out var body) || body.Value != player)
                    continue;
                walker.Head = parents[i].Value;
                walker.Camera = chunk.Entities[i];
            }
        }

        if (walker.Head.IsNull)
            throw new InvalidOperationException("The player has no head with a camera attached to it.");
        var forward = Vector3.Transform(-Vector3.UnitZ, world.Get<LocalTransform>(walker.Head).Rotation);
        walker.Yaw = MathF.Atan2(-forward.X, -forward.Z);
        walker.Pitch = MathF.Asin(Math.Clamp(forward.Y, -1f, 1f));
        if (GameHost.Project is not null)
            controller.ApplySettings(ForestSettings.LoadOrDefault(ForestSettings.DefaultPath));
        if (controller.CaptureMouse && control.Value.MayCapture)
            input.Value.MouseMode = MouseMode.Captured;
        world.Get<Collider3D>(player).Shape = ResourceHandle.Of<Shape3D>(Capsule(controller.Radius, controller.StandingHeight));
        world.Add(player, walker);
    }

    /// <summary>Turns the head, bobs it, and fits the field of view to the window.</summary>
    [System]
    [After(typeof(FirstPersonControllerSystems), nameof(Prepare))]
    private static void Look(in FirstPersonController controller, ref Walker walker, in Character3D character, in BodyVelocity3D body, LookupMut<LocalTransform> places, LookupMut<CameraView> cameras,
        ResMut<InputState> input, Res<MouseLook> mouse, Res<PlayerControl> control, Res<ScheduleTime> time, Res<ForestGame> game)
    {
        var delta = time.Value.Delta;
        if (control.Value.Enabled)
        {
            var flip = controller.InvertY ? -1f : 1f;
            if (input.Value.MouseMode == MouseMode.Captured)
            {
                walker.AddLook(-mouse.Value.Moved.X * controller.MouseSensitivity, -mouse.Value.Moved.Y * controller.MouseSensitivity * flip);
                if (control.Value.ReleaseMouseOnPause && input.Value.IsActionJustPressed("pause"))
                    input.Value.MouseMode = MouseMode.Visible;
            }
            else if (controller.CaptureMouse && control.Value.MayCapture && mouse.Value.Clicked)
            {
                input.Value.MouseMode = MouseMode.Captured;
            }

            var stick = FirstPersonController.LookCurve(input.Value.GetVector("look_left", "look_right", "look_up", "look_down"));
            if (stick != Vector2.Zero)
                walker.AddLook(-stick.X * controller.GamepadLookSpeed * delta, -stick.Y * controller.GamepadLookSpeed * delta * flip);
        }

        // Crouch: the head eases to the new eye height.
        var targetHead = (walker.Crouching ? controller.CrouchHeight : controller.StandingHeight) - FirstPersonController.EyeBelowTop;
        var rate = MathF.Abs(controller.StandingHeight - controller.CrouchHeight) / FirstPersonController.CrouchTransitionSeconds;
        walker.HeadHeight = MoveToward(walker.HeadHeight, targetHead, rate * delta);

        // Head bob: amplitude follows the horizontal speed and eases out when stopping.
        var speed = new Vector2(body.Linear.X, body.Linear.Z).Length();
        var targetAmplitude = character.OnFloor ? controller.HeadBobAmount * MathF.Min(speed / MathF.Max(controller.WalkSpeed, 0.1f), 1.5f) : 0f;
        walker.BobAmplitude = controller.HeadBob ? walker.BobAmplitude + (targetAmplitude - walker.BobAmplitude) * (1f - MathF.Exp(-10f * delta)) : 0f;
        if (places.Has(walker.Head))
        {
            ref var head = ref places[walker.Head];
            head.Rotation = walker.Look;
            head.Translation = new Vector3(0f, walker.HeadHeight, 0f);
        }

        if (!cameras.Has(walker.Camera))
            return;
        // Lowest at each footstep (whole strides), sideways at half the stride frequency.
        var phase = walker.Distance / controller.StrideLength * MathF.PI;
        places[walker.Camera].Translation = new Vector3(walker.BobAmplitude * 0.5f * MathF.Sin(phase), -walker.BobAmplitude * (0.5f + 0.5f * MathF.Cos(2f * phase)), 0f);
        var fov = FirstPersonController.VerticalFov(controller.HorizontalFov, game.Value.Tree.Root.Size is { X: > 0f, Y: > 0f } size ? size.X / size.Y : 16f / 9f);
        ref var camera = ref cameras[walker.Camera];
        if (camera.Fov != fov)
            camera.Fov = fov;
    }

    /// <summary>One step of the walk: what the engine's move of the last step came to, then where to now.</summary>
    [System(Schedule.FixedUpdate)]
    private static void Walk(Entity entity, in FirstPersonController controller, ref Walker walker, ref BodyVelocity3D body, ref Collider3D collider, in Character3D character, in LocalTransform place,
        in Body3D solid, Lookup<FootstepSurface> surfaces, Res<InputState> input, Res<WaterQueries> waters, ResMut<PhysicsDirectSpaceState3D> space, Res<Valley> valley, Res<PlayerControl> control,
        Res<ScheduleTime> time, EventWriter<Footstep> footsteps)
    {
        if (!valley.Value.IsThere && !valley.Value.Source.IsNull)
        {
            body.Linear = default; // no ground yet
            return;
        }

        var delta = time.Value.Delta;
        var feet = place.Translation;
        var water = waters.Value;
        if (walker.Started)
            Settle(entity, controller, ref walker, character, feet, surfaces, water, space.Value, valley.Value, delta, footsteps);
        walker.Started = true;
        walker.LastPlace = feet;
        if (!control.Value.Enabled)
        {
            body.Linear = default; // it stands still where it is
            walker.Horizontal = default;
            return;
        }

        var keys = input.Value;
        var move = keys.GetVector("move_left", "move_right", "move_forward", "move_back");

        // Crouch (held or toggled); standing up needs headroom.
        if (keys.IsActionJustPressed("crouch_toggle"))
            walker.CrouchToggled = !walker.CrouchToggled;
        var wantCrouch = keys.IsActionPressed("crouch") ^ walker.CrouchToggled;
        if (wantCrouch != walker.Crouching && (wantCrouch || CanStand(controller, feet, entity, space.Value, solid.Mask)))
        {
            walker.Crouching = wantCrouch;
            var height = wantCrouch ? controller.CrouchHeight : controller.StandingHeight;
            collider.Shape = ResourceHandle.Of<Shape3D>(Capsule(controller.Radius, height));
            collider.Offset = new Vector3(0f, MathF.Max(height, controller.Radius * 2f) * 0.5f, 0f);
        }

        // Sprint (held, or toggled until the stick is released).
        if (keys.IsActionJustPressed("sprint_toggle"))
            walker.SprintToggled = !walker.SprintToggled;
        if (move.LengthSquared() < 0.01f)
            walker.SprintToggled = false;
        walker.Sprinting = (keys.IsActionPressed("sprint") || walker.SprintToggled) && !walker.Crouching && move.LengthSquared() > 0.01f;
        var speed = walker.Crouching ? controller.CrouchSpeed : walker.Sprinting ? controller.SprintSpeed : controller.WalkSpeed;

        // Wish direction in the head's yaw frame (yaw 0 looks along −Z).
        var (sin, cos) = MathF.SinCos(walker.Yaw);
        var wish = new Vector3(cos, 0f, -sin) * move.X - new Vector3(-sin, 0f, -cos) * move.Y;

        // Water: wading slows, flow pushes, too deep is a soft wall.
        walker.Immersion = water.ImmersionAt(feet);
        walker.WadeScale = WaterQueries.WadeSpeedScale(walker.Immersion);
        var target = wish * speed * walker.WadeScale;
        if (target.LengthSquared() > 1e-6f)
        {
            var probe = feet + Vector3.Normalize(target) * (controller.Radius + 0.15f);
            var ahead = MathF.Max(water.ImmersionAt(probe), water.WaterDepthAt(probe));
            if (ahead > controller.MaxWadeImmersion && ahead > walker.Immersion)
                target = Vector3.Zero;
        }

        target += water.FlowAt(feet) * controller.FlowPush;

        // Accelerate the intended horizontal velocity towards the target. It is kept here rather than read back from
        // the body: the move removes the part going into a slope, which would bleed speed on every uphill step.
        var onFloor = character.OnFloor;
        walker.Horizontal = MoveToward(walker.Horizontal, target, controller.Acceleration * (onFloor ? 1f : controller.AirControl) * delta);

        // Gravity, coyote time and the jump buffer.
        walker.Coyote = onFloor ? controller.CoyoteTime : walker.Coyote - delta;
        walker.JumpBuffer = keys.IsActionJustPressed("jump") ? controller.CoyoteTime : walker.JumpBuffer - delta;
        var motion = walker.Horizontal;
        var vertical = body.Linear.Y;
        if (walker.JumpBuffer > 0f && walker.Coyote > 0f && !walker.Crouching)
        {
            vertical = controller.JumpVelocity;
            walker.JumpBuffer = 0f;
            walker.Coyote = 0f;
        }
        else if (onFloor)
        {
            // Walk along the floor plane at the intended speed (Godot's floor_constant_speed).
            vertical = 0f;
            var normal = character.FloorNormal;
            var intended = walker.Horizontal.Length();
            if (normal.Y > 0.1f && intended > 1e-4f)
            {
                var tangent = walker.Horizontal - normal * Vector3.Dot(walker.Horizontal, normal);
                var length = tangent.Length();
                if (length > 1e-6f)
                    motion = tangent * (intended / length);
                vertical = motion.Y;
            }
        }
        else
        {
            vertical -= controller.Gravity * delta;
        }

        body.Linear = new Vector3(motion.X, vertical, motion.Z);
    }

    /// <summary>After the engine moved the character: walls stop the intent going into them, and the way walked makes footsteps.</summary>
    private static void Settle(Entity entity, in FirstPersonController controller, ref Walker walker, in Character3D character, Vector3 feet, Lookup<FootstepSurface> surfaces, WaterQueries water,
        PhysicsDirectSpaceState3D space, Valley valley, float delta, EventWriter<Footstep> footsteps)
    {
        if (character.OnWall)
        {
            var flat = new Vector3(character.WallNormal.X, 0f, character.WallNormal.Z);
            var length = flat.Length();
            if (length > 1e-4f)
            {
                flat /= length;
                var into = Vector3.Dot(walker.Horizontal, flat);
                if (into < 0f)
                    walker.Horizontal -= flat * into;
            }
        }

        var onFloor = character.OnFloor;
        if (onFloor)
        {
            var before = (int)(walker.Distance / controller.StrideLength);
            walker.Distance += new Vector2(feet.X - walker.LastPlace.X, feet.Z - walker.LastPlace.Z).Length();
            // A landing is a step only after a real fall or jump: bumpy ground loses the floor for a frame or two.
            if ((int)(walker.Distance / controller.StrideLength) != before || (!walker.WasOnFloor && walker.AirTime > FirstPersonController.LandingAirTime))
            {
                walker.LastSurface = SurfaceUnder(entity, controller, feet, surfaces, water, space, valley);
                walker.Footsteps++;
                footsteps.Send(new Footstep(entity, walker.LastSurface));
            }

            walker.AirTime = 0f;
        }
        else
        {
            walker.AirTime += delta;
        }

        walker.WasOnFloor = onFloor;
    }

    /// <summary>The surface name under the feet (see <see cref="FirstPersonController"/> for the order).</summary>
    private static StringName SurfaceUnder(Entity entity, in FirstPersonController controller, Vector3 feet, Lookup<FootstepSurface> surfaces, WaterQueries water,
        PhysicsDirectSpaceState3D space, Valley valley)
    {
        if (water.WaterDepthAt(feet) >= controller.WadeFootstepDepth)
            return s_water;
        if (space.RayCast(feet + new Vector3(0f, 0.2f, 0f), feet - new Vector3(0f, 0.4f, 0f), out var hit, exclude: entity) && surfaces.TryGet(hit.Entity, out var surface))
            return surface.Name;
        return valley.LayerAt(feet) is { } layer && FootstepSurface.OfLayer(layer) is { } name ? name : controller.DefaultSurface;
    }

    // A standing capsule a little above the floor and a little thinner than the body: anything there blocks.
    private static bool CanStand(in FirstPersonController controller, Vector3 feet, Entity self, PhysicsDirectSpaceState3D space, uint mask)
    {
        s_standProbe.Radius = controller.Radius * 0.95f;
        s_standProbe.Height = MathF.Max(controller.StandingHeight - 0.1f, s_standProbe.Radius * 2f);
        var at = Transform3D.FromTrs(feet + new Vector3(0f, 0.05f + s_standProbe.Height * 0.5f, 0f), Quaternion.Identity, Vector3.One);
        s_overlaps.Clear();
        space.IntersectShape(s_standProbe, at, s_overlaps, mask);
        foreach (var other in s_overlaps)
            if (other != self)
                return false;
        return true;
    }

    private static readonly Dictionary<(float, float), CapsuleShape3D> s_capsules = [];

    /// <summary>One capsule for each size: crouching and standing up again makes nothing new.</summary>
    private static CapsuleShape3D Capsule(float radius, float height)
    {
        height = MathF.Max(height, radius * 2f);
        if (!s_capsules.TryGetValue((radius, height), out var capsule))
            s_capsules[(radius, height)] = capsule = new CapsuleShape3D { Radius = radius, Height = height };
        return capsule;
    }

    private static float MoveToward(float from, float to, float maxDelta) =>
        MathF.Abs(to - from) <= maxDelta ? to : from + MathF.Sign(to - from) * maxDelta;

    private static Vector3 MoveToward(Vector3 from, Vector3 to, float maxDelta)
    {
        var d = to - from;
        var length = d.Length();
        return length <= maxDelta || length < 1e-6f ? to : from + d / length * maxDelta;
    }
}
