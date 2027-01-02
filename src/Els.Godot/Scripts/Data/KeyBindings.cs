using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Els.Game.Data;

/// <summary>
/// 戦闘操作のキー割り当て。操作方式（WASD / 十字キー）ごとに変更を覚え、<see cref="InputMap"/> への反映と保存を受け持つ。
/// </summary>
public sealed class KeyBindings
{
    private const string ConfigPath = "user://controls.cfg";
    private const string SchemeSection = "controls";
    private const string SchemeKey = "wasd_scheme";

    /// <summary>変更できる操作と、操作方式ごとの既定のキー。並びはそのまま設定画面の表示順になる。</summary>
    private static readonly Entry[] Entries =
    [
        new("move_left", "左移動", [Key.A], [Key.Left]),
        new("move_right", "右移動", [Key.D], [Key.Right]),
        new("move_up", "上 / ジャンプ", [Key.W], [Key.Up]),
        new("move_down", "下 / 急降下", [Key.S], [Key.Down]),
        new("jump", "ジャンプ", [Key.Space, Key.C], [Key.Space, Key.C]),
        new("dash", "ダッシュ（押しっぱなし）", [Key.Shift], [Key.Shift]),
        new("attack_z", "攻撃 Z", [Key.J], [Key.Z]),
        new("attack_x", "攻撃 X", [Key.K], [Key.X]),
        new("skill_1", "スキル 1", [Key.U], [Key.A]),
        new("skill_2", "スキル 2", [Key.I], [Key.S]),
        new("skill_3", "スキル 3", [Key.O], [Key.D]),
        new("skill_4", "スキル 4", [Key.P], [Key.F]),
    ];

    /// <summary>カードやルートなどのメニューの選択に使うキー。選んだ拍子に技が出ないよう、戦闘操作には割り当てさせない。</summary>
    private static readonly Key[] MenuKeys = [Key.Key1, Key.Key2, Key.Key3];

    private readonly Dictionary<StringName, Key[]> _wasdKeys = CreateDefaults(wasdScheme: true);
    private readonly Dictionary<StringName, Key[]> _arrowKeys = CreateDefaults(wasdScheme: false);

    /// <summary>割り当てか操作方式が変わった。</summary>
    public event Action? Changed;

    /// <summary>変更できる操作の、アクション名と表示名。</summary>
    public static IEnumerable<(StringName Action, string Title)> Actions => Entries.Select(entry => (entry.Action, entry.Title));

    /// <summary>true なら WASD移動+JK攻撃+UIOPスキル、false なら十字キー移動+ZX攻撃+ASDFスキルを既定とする。</summary>
    public bool WasdScheme { get; private set; } = true;

    public string SchemeName => WasdScheme ? "WASD方式" : "十字キー方式";

    private Dictionary<StringName, Key[]> Current => WasdScheme ? _wasdKeys : _arrowKeys;

    /// <summary>保存済みの割り当てを読み込み、<see cref="InputMap"/> へ反映する。</summary>
    public void Load()
    {
        var config = new ConfigFile();
        if (config.Load(ConfigPath) == Error.Ok)
        {
            WasdScheme = config.GetValue(SchemeSection, SchemeKey, true).AsBool();
            LoadKeys(config, wasdScheme: true);
            LoadKeys(config, wasdScheme: false);
        }

        Apply();
    }

    /// <summary>操作方式を切り替える。変更したキーは方式ごとに残る。</summary>
    public void SetScheme(bool wasdScheme)
    {
        if (WasdScheme == wasdScheme)
        {
            return;
        }

        WasdScheme = wasdScheme;
        Commit();
    }

    /// <summary>今の操作方式の割り当てを、すべて既定に戻す。</summary>
    public void ResetToDefaults()
    {
        foreach (var entry in Entries)
        {
            Current[entry.Action] = entry.GetDefaults(WasdScheme);
        }

        Commit();
    }

    /// <summary>
    /// 操作のキーを <paramref name="key"/> だけに変える。他の戦闘操作が使っていたキーは譲ってもらい、
    /// 相手のキーがなくなるときは、元のキーと入れ替える。
    /// </summary>
    /// <returns>ミュートやデバッグなど、変更できない機能が使っているキーなら、何も変えずに false。</returns>
    public bool TryRebind(StringName action, Key key)
    {
        if (IsReserved(key))
        {
            return false;
        }

        var replaced = Current[action][0];
        foreach (var entry in Entries)
        {
            if (entry.Action != action && Current[entry.Action].Contains(key))
            {
                var rest = Current[entry.Action].Where(other => other != key).ToArray();
                Current[entry.Action] = rest.Length > 0 ? rest : [replaced];
            }
        }

        Current[action] = [key];
        Commit();
        return true;
    }

    /// <summary>操作に割り当てたキーの表示名。複数あれば「 / 」で並べる。</summary>
    public string GetLabel(StringName action) => string.Join(" / ", Current[action].Select(GetKeyLabel));

    /// <summary>物理キーの表示名。使っているキーボードの配列での刻印に直す。</summary>
    public static string GetKeyLabel(Key physicalKey)
    {
        switch (physicalKey)
        {
            case Key.Left: return "←";
            case Key.Right: return "→";
            case Key.Up: return "↑";
            case Key.Down: return "↓";
        }

        // ヘッドレス起動ではキーボードの配列を調べられない。
        var printed = DisplayServer.GetName() == "headless" ? Key.None : DisplayServer.KeyboardGetKeycodeFromPhysical(physicalKey);
        return OS.GetKeycodeString(printed == Key.None ? physicalKey : printed);
    }

    /// <summary>この設定では変えられない機能（メニューの選択・ミュート・リセット・デバッグ・オプションなど）が使っているキーか。</summary>
    private static bool IsReserved(Key key) => MenuKeys.Contains(key) || InputMap.GetActions().Any(action =>
        !action.ToString().StartsWith("ui_", StringComparison.Ordinal)
        && !action.ToString().StartsWith("spatial_editor", StringComparison.Ordinal)
        && Array.TrueForAll(Entries, entry => entry.Action != action)
        && InputMap.ActionGetEvents(action).Any(e => e is InputEventKey bound && bound.PhysicalKeycode == key));

    private static Dictionary<StringName, Key[]> CreateDefaults(bool wasdScheme) =>
        Entries.ToDictionary(entry => entry.Action, entry => entry.GetDefaults(wasdScheme));

    private static string GetKeySection(bool wasdScheme) => wasdScheme ? "keys_wasd" : "keys_arrows";

    private void Commit()
    {
        Apply();
        Save();
        Changed?.Invoke();
    }

    private void Apply()
    {
        foreach (var (action, keys) in Current)
        {
            InputMap.ActionEraseEvents(action);
            foreach (var key in keys)
            {
                InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
            }

            // 押したまま割り当てを外すと、離したことが伝わらず押しっぱなしになるため、ここで離した扱いにする。
            Input.ActionRelease(action);
        }
    }

    private void LoadKeys(ConfigFile config, bool wasdScheme)
    {
        var target = wasdScheme ? _wasdKeys : _arrowKeys;
        foreach (var entry in Entries)
        {
            var saved = config.GetValue(GetKeySection(wasdScheme), entry.Action, Array.Empty<int>());
            if (saved.VariantType == Variant.Type.PackedInt32Array && saved.AsInt32Array() is { Length: > 0 } keys)
            {
                target[entry.Action] = Array.ConvertAll(keys, key => (Key)key);
            }
        }
    }

    /// <summary>既定から変えたキーだけを保存する。</summary>
    private void Save()
    {
        var config = new ConfigFile();
        config.SetValue(SchemeSection, SchemeKey, WasdScheme);
        foreach (var wasdScheme in (ReadOnlySpan<bool>)[true, false])
        {
            var keys = wasdScheme ? _wasdKeys : _arrowKeys;
            foreach (var entry in Entries)
            {
                if (!keys[entry.Action].SequenceEqual(entry.GetDefaults(wasdScheme)))
                {
                    config.SetValue(GetKeySection(wasdScheme), entry.Action, Array.ConvertAll(keys[entry.Action], key => (int)key));
                }
            }
        }

        if (config.Save(ConfigPath) is var error and not Error.Ok)
        {
            GD.PushWarning($"キー設定を保存できませんでした: {error}");
        }
    }

    private sealed record Entry(StringName Action, string Title, Key[] Wasd, Key[] Arrows)
    {
        public Key[] GetDefaults(bool wasdScheme) => wasdScheme ? Wasd : Arrows;
    }
}
