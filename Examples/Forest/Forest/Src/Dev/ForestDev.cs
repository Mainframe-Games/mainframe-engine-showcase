using System.Globalization;
using System.Numerics;
using System.Reflection;
using MainframeEngine;
using MainframeEngine.Ecs;

namespace Forest;

/// <summary>
/// The Forest's scripted runs and command-line switches, after <c>++</c>:
/// <list type="bullet">
/// <item><c>--autowalk</c>: walks the loop with synthetic input (<see cref="PathWalker"/>), fails when a measured frame allocates; <c>--autowalk-lap</c>: one whole lap,
/// fails when it gets stuck. <c>--warmup n</c>: the autowalk's warm-up frames.</item>
/// <item><c>--shot &lt;1-9|name&gt;</c>: a fixed camera at a reference shot (<see cref="ValleyLayout.Shots"/>);
/// <c>--view x,y,z,tx,ty,tz[,fov]</c>: a camera at a world position looking at a point (a y of 0: eye height above the ground; −h: h above it). Several with a <c>;</c> between them
/// are shown one after the other, <c>--view-frames n</c> each.</item>
/// <item><c>--benchmark [--frames n] [--out file.json] [--baseline file.json [--write-baseline]] [--frames-csv file.csv] [--trace file.json]</c>: <see cref="ForestBenchmark"/>
/// (exit code 1 when it allocated or is more than 10 % slower than the baseline).</item>
/// <item><c>--chop x,z[,degrees]</c>: a scripted player fells the tree nearest to a place (<see cref="ChopDemo"/>).</item>
/// <item><c>--set Name.Field=value</c>: tunes the look from the command line (<see cref="ApplyOverrides"/>).</item>
/// <item><c>--fullscreen</c>: opens in full screen at the desktop's resolution, whatever else asks for a window; <c>--resolution WxH</c>: resizes the window so the frame
/// is W × H pixels.</item>
/// <item><c>--scale s</c>: the 3D render scale (ADR 0174; 0.25–1): the project renders at 0.75 and TAAU upscales, <c>--scale 1</c> is native resolution.</item>
/// <item><c>--no-capture</c>: the controller does not capture the mouse (scripted runs, screenshots); <c>--no-fps</c>; <c>--show-fps</c>: the
/// readout also in a benchmark, to watch it.</item>
/// <item><c>--menu graphics|audio|controls|cameras</c>: opens the pause menu on a page; <c>--camera flyover|free|&lt;shot&gt;</c>: starts a camera of its Cameras page;
/// <c>--option key=value</c> sets a menu option (<see cref="ForestOptions"/>; switches 0/1, choices by index) for the run.</item>
/// </list>
/// The capture and measurement flags leave the player's saved settings out (<see cref="UsesPlayerSettings"/>).
/// </summary>
public sealed class ForestDev(SceneTree tree, IReadOnlyList<string> args)
{
    /// <summary>
    /// The autowalk's warm-up: 25 s, past the first jump, landing and sprint (the physics' contact lists grow to their
    /// working size the first time the character meets that many terrain triangles), so the window measures steady state.
    /// </summary>
    public const int DefaultWarmUpFrames = 1500;
    public const int WindowFrames = 600;

    /// <summary>Frames an <c>--autowalk-lap</c> may take before it counts as stuck (12 minutes at 60 fps).</summary>
    public const int LapFrameLimit = 60 * 60 * 12;

    private readonly bool _lap = args.Contains("--autowalk-lap");
    private readonly long[] _frameAllocations = new long[WindowFrames];
    private readonly int _warmUp = int.TryParse(Argument(args, "--warmup"), CultureInfo.InvariantCulture, out var frames) && frames > 0 ? frames : DefaultWarmUpFrames;
    private readonly ChopDemo? _chop = ChopDemo.From(args);
    private readonly FishDemo? _fish = FishDemo.From(args);
    private PathWalker? _walker;
    private ForestBenchmark? _benchmark;
    private bool _opened, _connected, _mapped = !args.Contains("--map");
    private readonly string[] _tour = Argument(args, "--view")?.Split(';') ?? [];
    private readonly int _tourFrames = int.TryParse(Argument(args, "--view-frames"), CultureInfo.InvariantCulture, out var each) && each > 0 ? each : 60;
    private Entity _view;
    private int _tourFrame;
    private int _frame, _collectionsBefore, _footstepsBefore;
    private long _allocatedBefore, _lastAllocated;

    /// <summary>True when the game was started with <c>++ --autowalk</c> or <c>--autowalk-lap</c>.</summary>
    public bool AutoWalk { get; } = args.Contains("--autowalk") || args.Contains("--autowalk-lap");

    /// <summary>One frame of the scripted runs.</summary>
    public void Update(float delta)
    {
        if (!_opened)
        {
            _opened = true;
            Open();
        }

        var valley = tree.World.Resource<Valley>();
        if (valley is not { IsThere: true, Ground: { } ground })
            return;
        if (!_connected)
        {
            _connected = true;
            ApplyOverrides(tree.World, valley, args);
            PlaceCamera(ground);
            AddMenu(tree.World);
        }

        // Measurements and the scripted walk start once the scene is on screen (ADR 0183: not behind the loading screen).
        if (tree.IsLoading)
            return;
        if (_benchmark is { Done: false } benchmark && benchmark.Update(tree, ground))
            tree.World.Resource<GameExit>().Quit(benchmark.ExitCode);
        if (AutoWalk)
            Walk(ground, delta);
        _chop?.Update(tree.World, ground, delta);
        _fish?.Update(tree.World, delta);
        if (!_mapped && tree.World.Resource<WorldMap>() is { } map) // --map: it is open from the start
        {
            _mapped = true;
            map.Show(true);
        }

        Tour(ground);
    }

    // The next view of --tour, every so many frames.
    private void Tour(ForestGround ground)
    {
        if (_tour.Length < 2 || _view.IsNull || ++_tourFrame % _tourFrames != 0 || _tourFrame / _tourFrames >= _tour.Length)
            return;
        var (eye, target, fov) = Pose(ground, _tour[_tourFrame / _tourFrames]);
        tree.World.Get<LocalTransform>(_view) = new LocalTransform(eye, ForestCameras.LookingAt(eye, target));
        tree.World.Get<CameraView>(_view).Fov = fov;
    }

    /// <summary>The window, the render scale and the benchmark, on the first frame.</summary>
    private void Open()
    {
        if (tree.Window is { } window)
        {
            if (args.Contains("--fullscreen"))
                window.Fullscreen = true;
            else if (Argument(args, "--resolution") is { } resolution && ParseResolution(resolution) is { } pixels)
                Resize(window, pixels);
        }

        if (Argument(args, "--scale") is { } scaleText)
        {
            if (ParseScale(scaleText) is { } scale && tree.Servers.Render?.Vulkan is { } vk)
            {
                vk.Scaling3DScale = scale;
                Log.Info($"[Forest] --scale {scale}: 3D render scale (the next frame).");
            }
            else
            {
                Log.Error($"[Forest] --scale {scaleText}: expected a number from 0.25 to 1.");
            }
        }

        if (args.Contains("--benchmark"))
            _benchmark = new ForestBenchmark(int.TryParse(Argument(args, "--frames"), CultureInfo.InvariantCulture, out var count) ? count : 1800, Argument(args, "--out"))
            {
                BaselinePath = Argument(args, "--baseline"),
                WriteBaseline = args.Contains("--write-baseline"),
                FramesCsvPath = Argument(args, "--frames-csv"),
                TracePath = Argument(args, "--trace"),
            };
        if (AutoWalk)
            Log.Info(_lap
                ? "[Forest] --autowalk-lap: walking the whole loop."
                : $"[Forest] --autowalk: {_warmUp} warm-up frames, then a {WindowFrames}-frame allocation window.");
    }

    /// <summary>
    /// Whether the player's saved settings apply: in normal play, not in screenshot, benchmark, autowalk or menu QA runs
    /// (<c>--shot</c>, <c>--view</c>, <c>--benchmark</c>, <c>--autowalk</c>, <c>--menu</c>, <c>--camera</c>), which must render the
    /// project's own look on every machine.
    /// </summary>
    public static bool UsesPlayerSettings(IReadOnlyCollection<string> args) =>
        !args.Contains("--shot") && !args.Contains("--view") && !args.Contains("--benchmark") && !args.Contains("--autowalk") &&
        !args.Contains("--autowalk-lap") && !args.Contains("--menu") && !args.Contains("--camera") && !args.Contains("--chop") && !args.Contains("--fish") && !args.Contains("--map") && !args.Contains("--at");

    /// <summary>
    /// Whether the frame-rate readout is shown: in normal play, not in screenshot, benchmark or autowalk runs (clean
    /// captures and allocation windows) or with <c>++ --no-fps</c>; <c>++ --show-fps</c> shows it whatever else is measured.
    /// </summary>
    public static bool ShowsFps(IReadOnlyCollection<string> args) => args.Contains("--show-fps") ||
        (!args.Contains("--no-fps") && !args.Contains("--shot") && !args.Contains("--view") && !args.Contains("--benchmark") &&
         !args.Contains("--autowalk") && !args.Contains("--autowalk-lap") && !args.Contains("--chop") && !args.Contains("--fish") && !args.Contains("--map") && !args.Contains("--at"));

    /// <summary>
    /// Adds the pause menu (ADR 0180) where there is a UI and a player. In normal play the player's saved graphics settings are applied and changes are saved; capture,
    /// measurement and QA runs (<see cref="UsesPlayerSettings"/>) keep the project's look.
    /// </summary>
    private void AddMenu(World world)
    {
        var play = UsesPlayerSettings(args) && GameHost.Project is not null;
        var options = new ForestWorld(world, RendererDisplay.Of(tree), play ? ForestSettings.LoadOrDefault(ForestSettings.DefaultPath) : new ForestSettings());
        options.Capture();
        options.ApplyAudio();
        if (play)
            options.ApplySaved();
        for (var i = 0; i < args.Count - 1; i++) // --option key=value: a menu option for this run (QA; not saved)
        {
            if (args[i] != "--option")
                continue;
            var eq = args[i + 1].IndexOf('=');
            if (eq > 0 && ForestOptions.Find(args[i + 1][..eq]) is { } option &&
                float.TryParse(args[i + 1][(eq + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                Log.Info($"[Forest] --option {option.Key} = {options.Apply(option, value)}");
            else
                Log.Error($"[Forest] --option {args[i + 1]}: expected an option key (ForestOptions) = a number.");
        }

        if (play && options.Settings.Graphics.Count > 0)
            Log.Info($"[Forest] Applied {options.Settings.Graphics.Count} saved graphics settings ({ForestSettings.DefaultPath}).");
        if (GameHost.IsHeadless || tree.Servers.Get<UiServer>() is null || !options.HasPlayer)
            return;
        var menu = new PauseMenu(world, options, world.Resource<ForestCameras>(), play ? ForestSettings.DefaultPath : null);
        world.SetResource(menu);
        if (Argument(args, "--menu") is { } page)
            menu.Open(page);
        if (Argument(args, "--camera") is { } view)
            StartCamera(menu.Cameras, view);
    }

    /// <summary><c>--camera flyover|free|&lt;1-9|shot name&gt;</c>: starts a camera of the Cameras page (QA).</summary>
    private static void StartCamera(ForestCameras cameras, string view)
    {
        if (view == "flyover")
            cameras.StartFlyOver();
        else if (view == "free")
            cameras.StartFreeFly();
        else if (FindShot(view) is { } shot)
            cameras.ShowShot(Array.IndexOf(ValleyLayout.Shots, shot));
        else
            Log.Error($"[Forest] --camera {view}: expected flyover, free or a shot.");
    }

    private void Walk(ForestGround ground, float delta)
    {
        var world = tree.World;
        var player = world.Resource<SceneEntities>().Find("Player");
        if (player.IsNull || !world.Has<Walker>(player))
            return;
        var position = world.Read<LocalTransform>(player).Translation;
        _walker ??= new PathWalker(ground.Trail.ToArray(), new Vector2(position.X, position.Z));
        _walker.Drive(tree.Input, ref world.Get<Walker>(player), world.Read<Character3D>(player), world.Read<BodyVelocity3D>(player), position, delta);
        ref readonly var walker = ref world.Read<Walker>(player);
        _frame++;
        if (_lap)
        {
            if (!_walker.LapComplete && _frame < LapFrameLimit)
                return;
            var ok = _walker.LapComplete;
            var message = $"[Forest] autowalk-lap: {(ok ? "back at the trailhead" : "stuck")} after {_frame / 60f:0.0} s, {_walker.Distance:0} m walked ({100f * _walker.FloorFrames / Math.Max(_walker.Frames, 1):0} % of frames on the floor), " +
                          $"{walker.Footsteps} footsteps, at {position}.";
            if (ok)
                Log.Info(message);
            else
                Log.Error(message);
            Finish(ok);
            return;
        }

        if (_frame > _warmUp && _frame <= _warmUp + WindowFrames)
        {
            var now = GC.GetAllocatedBytesForCurrentThread();
            _frameAllocations[_frame - _warmUp - 1] = now - _lastAllocated;
            _lastAllocated = now;
        }

        if (_frame == _warmUp)
        {
            _allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            _lastAllocated = _allocatedBefore;
            _collectionsBefore = GC.CollectionCount(0);
            _footstepsBefore = walker.Footsteps;
        }
        else if (_frame == _warmUp + WindowFrames)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread() - _allocatedBefore;
            var collections = GC.CollectionCount(0) - _collectionsBefore;
            var steps = walker.Footsteps - _footstepsBefore;
            if (allocated == 0)
            {
                Log.Info($"[Forest] autowalk: {WindowFrames} frames allocated 0 B ({steps} footsteps, last on {walker.LastSurface}, {collections} gen-0 GCs).");
            }
            else
            {
                Log.Error($"[Forest] autowalk: {WindowFrames} frames allocated {allocated} B ({steps} footsteps, {collections} gen-0 GCs).");
                var frames = string.Join(", ", _frameAllocations.Select((b, i) => (b, i)).Where(p => p.b != 0).Take(40).Select(p => $"{p.i + _warmUp + 1}:{p.b}"));
                Log.Error($"[Forest] autowalk: allocating frames (frame:bytes) {frames}");
            }

            Finish(allocated == 0);
        }
    }

    private void Finish(bool ok)
    {
        PathWalker.Release(tree.Input);
        tree.World.Resource<GameExit>().Quit(ok ? 0 : 1);
    }

    /// <summary>Puts a camera at the <c>--shot</c> or <c>--view</c> pose.</summary>
    private void PlaceCamera(ForestGround ground)
    {
        Vector3 eye, target;
        var view = new CameraView { Near = 0.05f, Far = 12_000f, Fov = 55f, Priority = ForestCameras.DevPriority };
        if (Argument(args, "--shot") is { } name)
        {
            if (FindShot(name) is not { } shot)
            {
                Log.Error($"[Forest] Unknown shot '{name}' (1–{ValleyLayout.Shots.Length} or a name).");
                return;
            }

            (eye, target) = ShotPose(shot, ground.HeightAt);
            view.Fov = shot.Fov;
            if (PhotoLens(shot) is { } lens)
                view.Attributes = ResourceHandle.Of(lens);
            Log.Info($"[Forest] Shot {shot.Name}: eye {eye}, target {target}.");
        }
        else if (Argument(args, "--view") is { } text)
        {
            (eye, target, view.Fov) = Pose(ground, text.Split(';')[0]);
        }
        else
        {
            return;
        }

        _view = tree.World.Spawn(new LocalTransform(eye, ForestCameras.LookingAt(eye, target)), view, default(WithScene));
    }

    // x,y,z,tx,ty,tz[,fov]. A y of 0 means eye height above the ground (1.65 m; 1.4 m for the target), a negative y that height above it.
    private static (Vector3 Eye, Vector3 Target, float Fov) Pose(ForestGround ground, string text)
    {
        var v = text.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        if (v.Length < 6)
            throw new FormatException($"--view {text}: it needs x,y,z,tx,ty,tz.");
        return (new Vector3(v[0], v[1] > 0f ? v[1] : ground.HeightAt(v[0], v[2]) + (v[1] < 0f ? -v[1] : 1.65f), v[2]),
            new Vector3(v[3], v[4] > 0f ? v[4] : ground.HeightAt(v[3], v[5]) + (v[4] < 0f ? -v[4] : 1.4f), v[5]), v.Length > 6 ? v[6] : 55f);
    }

    /// <summary>A reference shot's camera position and look-at point over the ground (<paramref name="groundHeight"/>).</summary>
    public static (Vector3 Eye, Vector3 Target) ShotPose(in ReferenceShot shot, Func<float, float, float> groundHeight)
    {
        var eye = new Vector3(shot.Eye.X, groundHeight(shot.Eye.X, shot.Eye.Y) + shot.EyeHeight, shot.Eye.Y);
        var targetY = shot.AbsoluteTarget ? shot.TargetHeight : groundHeight(shot.Target.X, shot.Target.Y) + shot.TargetHeight;
        return (eye, new Vector3(shot.Target.X, targetY, shot.Target.Y));
    }

    /// <summary>
    /// A photo shot's lens (ADR 0168): the Forest's film lens plus subtle, 32-tap depth of field (far blur from
    /// <see cref="ReferenceShot.BlurFarFrom"/>, or near blur up to <see cref="ReferenceShot.BlurNearUntil"/>); null for the
    /// other shots, which keep the environment's lens. Gameplay never has depth of field.
    /// </summary>
    public static CameraAttributesPractical? PhotoLens(in ReferenceShot shot)
    {
        if (!shot.HasDepthOfField)
            return null;
        var lens = ForestGrade.CreateLens();
        lens.DofQuality = DepthOfFieldQuality.High;
        lens.DofBlurAmount = shot.BlurAmount;
        if (shot.BlurFarFrom > 0f)
        {
            lens.DofBlurFarEnabled = true;
            lens.DofBlurFarDistance = shot.BlurFarFrom;
            lens.DofBlurFarTransition = shot.BlurFarFrom * 1.5f;
        }

        if (shot.BlurNearUntil > 0f)
        {
            lens.DofBlurNearEnabled = true;
            lens.DofBlurNearDistance = shot.BlurNearUntil;
            lens.DofBlurNearTransition = shot.BlurNearUntil * 0.5f;
        }

        return lens;
    }

    /// <summary>
    /// <c>--set Name.Field=value</c> (repeatable): sets a field of what has that name, before the first frame is shown, for tuning the look without editing the scene:
    /// <c>Environment</c> (also <c>Environment.Sky.Turbidity=8</c>), <c>Sun</c>, <c>Lighting</c>, <c>VoxelGi</c>, <c>Player</c>, <c>Terrain</c>, <c>Trees</c>, <c>Bushes</c>, <c>FarTrees</c>.
    /// Values: numbers, <c>true</c>/<c>false</c>, enum names and comma-separated vectors. <c>Valley.*</c> is set before the valley is made (<see cref="ApplyTo"/>).
    /// </summary>
    public static void ApplyOverrides(World world, Valley valley, IReadOnlyList<string> args)
    {
        var scene = world.Resource<SceneEntities>();
        foreach (var (name, members, text) in Overrides(args))
        {
            var ok = name switch
            {
                "Valley" => true, // before it was made
                "Environment" => world.Resource<SceneEnvironment>() is { } environment && Set(environment, members, text),
                "Sun" => SetIn<DirectionalLightSource>(world, scene.Find(name), members, text),
                "Lighting" => SetIn<LightProbes>(world, scene.Find(name), members, text),
                "VoxelGi" => SetIn<VoxelGi>(world, scene.Find("Lighting"), members, text),
                "Player" => SetIn<FirstPersonController>(world, scene.Find(name), members, text),
                "Terrain" => SetIn<Terrain>(world, valley.Find(name), members, text),
                "Trees" or "Bushes" or "FarTrees" => SetIn<MainframeEngine.Ecs.Forest>(world, valley.Find(name), members, text),
                _ => false,
            };
            Told(ok, name, members, text);
        }
    }

    /// <summary>The <c>--set Valley.*</c> of <paramref name="args"/>, applied to its knobs.</summary>
    public static T ApplyTo<T>(T valley, IReadOnlyList<string> args) where T : struct
    {
        object knobs = valley;
        foreach (var (name, members, text) in Overrides(args))
            if (name == "Valley")
                Told(Set(knobs, members, text), name, members, text);
        return (T)knobs;
    }

    /// <summary>Where the camera of <c>--view</c> will be, along X and Z: the land loads around it.</summary>
    internal static Vector2? ViewPlace(IReadOnlyList<string> args) =>
        Argument(args, "--view")?.Split(';')[0].Split(',') is { Length: >= 6 } view ? new Vector2(float.Parse(view[0], CultureInfo.InvariantCulture), float.Parse(view[2], CultureInfo.InvariantCulture)) : null;

    /// <summary>Where the player starts in the land when not where the scene has them: <c>--at &lt;place&gt;</c> (<see cref="LandPlaces"/>), or the jetty for <c>--fish</c>.</summary>
    internal static LandPlace? StartPlace(IReadOnlyList<string> args)
    {
        if (args.Contains("--fish"))
            return Array.Find(LandPlaces.All, static it => it.Kind == PlaceKind.Fishing);
        if (Argument(args, "--at") is not { } name)
            return null;
        var place = Array.Find(LandPlaces.All, it => it.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (place is null)
            Log.Error($"[Forest] --at {name}: expected one of {string.Join(", ", LandPlaces.All.Select(static it => it.Name))}.");
        return place;
    }

    private static void Told(bool ok, string name, string[] members, string text)
    {
        if (ok)
            Log.Info($"[Forest] --set {name}.{string.Join('.', members)}={text}");
        else
            Log.Error($"[Forest] --set {name}.{string.Join('.', members)}={text}: there is no such thing or field.");
    }

    private static IEnumerable<(string Name, string[] Members, string Value)> Overrides(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i] != "--set")
                continue;
            var assignment = args[i + 1];
            var eq = assignment.IndexOf('=');
            var dot = eq > 0 ? assignment.IndexOf('.') : -1;
            if (dot <= 0 || dot > eq)
                Log.Error($"[Forest] --set {assignment}: expected Name.Field=value.");
            else
                yield return (assignment[..dot], assignment[(dot + 1)..eq].Split('.'), assignment[(eq + 1)..]);
        }
    }

    private static bool SetIn<T>(World world, Entity entity, string[] members, string text) where T : unmanaged
    {
        if (entity.IsNull || !world.Has<T>(entity))
            return false;
        object component = world.Read<T>(entity);
        if (!Set(component, members, text))
            return false;
        world.Get<T>(entity) = (T)component;
        return true;
    }

    // Structs on the way to the last member are written back into what holds them.
    private static bool Set(object target, ReadOnlySpan<string> members, string text)
    {
        var type = target.GetType();
        MemberInfo? member = type.GetField(members[0]);
        member ??= type.GetProperty(members[0]);
        if (member is null)
            return false;
        var memberType = member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;
        object? value;
        if (members.Length == 1)
        {
            value = Parse(memberType, text);
        }
        else
        {
            value = member is FieldInfo f ? f.GetValue(target) : ((PropertyInfo)member).GetValue(target);
            if (value is null || !Set(value, members[1..], text))
                return false;
            if (!memberType.IsValueType)
                return true;
        }

        if (member is FieldInfo written)
            written.SetValue(target, value);
        else
            ((PropertyInfo)member).SetValue(target, value);
        return true;
    }

    private static object Parse(Type type, string text) => type switch
    {
        _ when type == typeof(float) => float.Parse(text, CultureInfo.InvariantCulture),
        _ when type == typeof(int) => int.Parse(text, CultureInfo.InvariantCulture),
        _ when type == typeof(bool) => bool.Parse(text),
        _ when type.IsEnum => Enum.Parse(type, text),
        _ when type == typeof(Vector3) => ParseVector3(text),
        _ => text,
    };

    private static Vector3 ParseVector3(string text)
    {
        var v = text.Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        return new Vector3(v[0], v[1], v[2]);
    }

    public static ReferenceShot? FindShot(string key)
    {
        if (int.TryParse(key, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= ValleyLayout.Shots.Length)
            return ValleyLayout.Shots[n - 1];
        foreach (var shot in ValleyLayout.Shots)
            if (shot.Name == key || shot.Name.StartsWith(key + "-", StringComparison.Ordinal))
                return shot;
        return null;
    }

    private void Resize(IWindowControl window, Vector2I pixels)
    {
        if (window.Size.X <= 0f)
            return;
        var scale = tree.Root.Size.X / window.Size.X;
        if (!(scale > 0f))
            scale = 1f;
        window.Size = new Vector2(pixels.X / scale, pixels.Y / scale);
        Log.Info($"[Forest] Window resized to {pixels.X}x{pixels.Y} px ({window.Size.X}x{window.Size.Y} pt).");
    }

    /// <summary>A <c>--scale</c> value: a render scale from 0.25 to 1, or null.</summary>
    public static float? ParseScale(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale) &&
        scale >= RenderScaling.MinScale && scale <= RenderScaling.MaxScale
            ? scale
            : null;

    public static Vector2I? ParseResolution(string text)
    {
        var parts = text.Split('x', 'X');
        return parts.Length == 2 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out var w) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var h) && w > 0 && h > 0
            ? new Vector2I(w, h)
            : null;
    }

    // The last occurrence wins, so `just forest-bench --resolution 2560x1440` overrides the script's default.
    internal static string? Argument(IReadOnlyList<string> args, string name)
    {
        for (var i = args.Count - 2; i >= 0; i--)
            if (args[i] == name)
                return args[i + 1];
        return null;
    }
}

/// <summary>Runs <see cref="ForestDev"/>.</summary>
public static partial class ForestDevSystems
{
    [System]
    [After(typeof(ForestValleySystems), "Connect")]
    private static void Run(World world) => world.Resource<ForestDev>().Update(world.Resource<ScheduleTime>().Delta);
}
