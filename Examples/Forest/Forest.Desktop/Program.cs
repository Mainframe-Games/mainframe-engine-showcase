using MainframeEngine;

// The Forest: a first-person walk (GameHost flags: --scene, --max-frames, --hidden, --fixed-fps, --no-vsync,
// --editor-port, --screenshot; game flags after ++: ForestDev). `--write-menu <file>` regenerates the pause menu's document.
if (args is ["--write-menu", var file])
{
    File.WriteAllText(file, Forest.PauseMenu.BuildRml());
    return 0;
}

// A sized run (a benchmark, a capture at a resolution) opens windowed: a maximized window would resize asynchronously.
var game = Array.IndexOf(args, "++");
if (game >= 0 && args.Skip(game + 1).Any(a => a is "--resolution" or "--benchmark") && !args.Contains("--windowed"))
    args = [.. args[..game], "--windowed", .. args[game..]];
return GameHost.Run(args, Forest.ForestGame.Setup, typeof(Forest.ForestGame).Assembly);
