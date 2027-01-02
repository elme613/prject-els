using System;
using Godot;

namespace Els.Game.Data;

/// <summary><see cref="GameOptions"/> の画面とグラフィックの設定を、ウインドウと描画へ反映する。</summary>
public static class DisplaySettings
{
    /// <summary>最後に反映した、設定の上でのウインドウの状態。画質だけを変えたときに、手で動かしたウインドウを中央へ戻さないために覚えておく。</summary>
    private static (DisplayMode Mode, Vector2I Resolution)? _applied;

    /// <summary>
    /// 起動直後に、保存してある設定を反映する。起動引数で表示のしかたが指定されていれば、表示モードはそちらを優先する。
    /// </summary>
    /// <remarks>
    /// --windowed などはエンジンが取り除くので <see cref="OS.GetCmdlineArgs"/> には現れず、プロジェクト設定の全画面にも負ける。
    /// そのため元の引数を読み、ウインドウ表示への切り替えもここで行う。
    /// </remarks>
    public static void ApplyAtStartup(Window window, GameOptions options)
    {
        if (!HasWindow())
        {
            return;
        }

        var args = System.Environment.GetCommandLineArgs();

        // 「--」より後ろは、エンジンではなくゲームへの引数。
        var end = Array.FindIndex(args, arg => arg is "--" or "++");
        var engineArgs = end < 0 ? args : args[..end];
        var isFixed = Array.Exists(engineArgs, arg => arg is "-f" or "--fullscreen" or "-m" or "--maximized");
        var resolution = ParseResolution(engineArgs);
        if (!isFixed && (resolution is not null || Array.Exists(engineArgs, arg => arg is "-w" or "--windowed")))
        {
            ApplyWindow(DisplayMode.Windowed, resolution ?? GetResolution(options));
        }
        else if (!isFixed)
        {
            ApplyWindow(options.DisplayMode, GetResolution(options));
        }

        // 引数で決めた表示は保存済みの設定と違っていても、表示モードか解像度を選び直すまで保つ。
        _applied = (options.DisplayMode, GetResolution(options));

        ApplyGraphics(window, options);
    }

    /// <summary>設定をその場で反映する。画面のないヘッドレス実行では何もしない。</summary>
    public static void Apply(Window window, GameOptions options)
    {
        if (!HasWindow())
        {
            return;
        }

        var wanted = (options.DisplayMode, GetResolution(options));
        if (_applied != wanted)
        {
            ApplyWindow(options.DisplayMode, GetResolution(options));
            _applied = wanted;
        }

        ApplyGraphics(window, options);
    }

    private static bool HasWindow() => DisplayServer.GetName() != "headless";

    private static Vector2I GetResolution(GameOptions options) => new(options.ResolutionWidth, options.ResolutionHeight);

    private static void ApplyWindow(DisplayMode mode, Vector2I resolution)
    {
        // エディターの中に埋め込まれた画面は、大きさも表示モードもエディターが決める。
        if (Engine.IsEmbeddedInEditor())
        {
            return;
        }

        var windowMode = mode switch
        {
            DisplayMode.Windowed => DisplayServer.WindowMode.Windowed,
            DisplayMode.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
            _ => DisplayServer.WindowMode.Fullscreen,
        };
        if (DisplayServer.WindowGetMode() != windowMode)
        {
            DisplayServer.WindowSetMode(windowMode);
        }

        if (mode == DisplayMode.Windowed)
        {
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
            PlaceWindow(resolution);
        }
    }

    /// <summary>タイトルバーとタスクバーを除いた範囲に収まる大きさにして、画面の中央へ置く。収まらなければ縦横比を保って縮める。</summary>
    private static void PlaceWindow(Vector2I resolution)
    {
        var area = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
        var frame = DisplayServer.WindowGetSizeWithDecorations() - DisplayServer.WindowGetSize();
        var frameOffset = DisplayServer.WindowGetPosition() - DisplayServer.WindowGetPositionWithDecorations();
        var room = area.Size - frame;
        var size = resolution;
        if (room.X > 0 && room.Y > 0)
        {
            var scale = Mathf.Min(1f, Mathf.Min(room.X / (float)resolution.X, room.Y / (float)resolution.Y));
            size = new Vector2I(Mathf.FloorToInt(resolution.X * scale), Mathf.FloorToInt(resolution.Y * scale));
        }

        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetPosition(area.Position + ((room - size) / 2) + frameOffset);
    }

    private static void ApplyGraphics(Window window, GameOptions options)
    {
        DisplayServer.WindowSetVsyncMode(options.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        var (msaa, scale, shadowSize, shadowQuality) = options.GraphicsQuality switch
        {
            GraphicsQuality.Low => (Viewport.Msaa.Disabled, 0.75f, 1024, RenderingServer.ShadowQuality.Hard),
            GraphicsQuality.Medium => (Viewport.Msaa.Msaa2X, 0.9f, 2048, RenderingServer.ShadowQuality.SoftLow),
            _ => (Viewport.Msaa.Msaa4X, 1f, 4096, RenderingServer.ShadowQuality.SoftMedium),
        };
        window.Msaa3D = msaa;
        window.Scaling3DScale = scale;
        RenderingServer.DirectionalShadowAtlasSetSize(shadowSize, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(shadowQuality);
    }

    /// <summary>「--resolution 1280x720」の大きさ。なければ null。</summary>
    private static Vector2I? ParseResolution(string[] args)
    {
        var index = Array.IndexOf(args, "--resolution");
        return index >= 0 && index + 1 < args.Length
            && args[index + 1].Split('x') is [var width, var height]
            && int.TryParse(width, out var x) && int.TryParse(height, out var y) && x > 0 && y > 0
            ? new Vector2I(x, y)
            : null;
    }
}
