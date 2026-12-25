using MainframeEngine;

// Neon: a first-person walk round a loft apartment (GameHost flags: --scene, --max-frames, --hidden, --fixed-fps,
// --no-vsync, --editor-port, --screenshot; game flags after ++: NeonDev). `--write-menu <file>` regenerates the pause menu's document.
if (args is ["--write-menu", var file])
{
    File.WriteAllText(file, Neon.NeonMenu.BuildRml());
    return 0;
}

// A sized run (a capture at a resolution) opens windowed: a maximized window would resize asynchronously.
var game = Array.IndexOf(args, "++");
if (game >= 0 && args.Skip(game + 1).Contains("--resolution") && !args.Contains("--windowed"))
    args = [.. args[..game], "--windowed", .. args[game..]];
return GameHost.Run(args, Neon.NeonGame.Setup, typeof(Neon.NeonGame).Assembly);
