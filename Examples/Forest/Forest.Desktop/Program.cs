using MainframeEngine;

// The Forest: a first-person walk (GameHost flags: --scene, --max-frames, --hidden, --fixed-fps, --no-vsync,
// --editor-port, --screenshot; game flags after ++: ForestDev). `--write-menu <file>` regenerates the pause menu's document,
// `--write-lut <file>` the colour grade's table.
if (args is ["--write-menu", var file])
{
    File.WriteAllText(file, Forest.PauseMenu.BuildRml());
    return 0;
}

if (args is ["--write-lut", var lut])
{
    Forest.ForestGrade.CreateLut().Save(lut);
    return 0;
}

// `--write-land` makes the coarse map of the 8 km land from its sketch and recipe (ForestLand), in the folder of the project.
if (args is ["--write-land"])
{
    Forest.ForestLand.Write();
    return 0;
}

// A sized run (a benchmark, a capture at a resolution) opens windowed: a maximized window would resize asynchronously.
var game = Array.IndexOf(args, "++");
if (game >= 0 && args.Skip(game + 1).Any(a => a is "--resolution" or "--benchmark") && !args.Contains("--windowed"))
    args = [.. args[..game], "--windowed", .. args[game..]];

// The autowalk measures what a player gets: land comes in on workers, as in normal play, although --fixed-fps would load it on the main thread.
game = Array.IndexOf(args, "++");
if (game >= 0 && args.Skip(game + 1).Any(a => a is "--autowalk" or "--autowalk-lap") && !args[..game].Contains("--async-cells"))
    args = [.. args[..game], "--async-cells", .. args[game..]];
return GameHost.Run(args, Forest.ForestGame.Setup, typeof(Forest.ForestGame).Assembly);
