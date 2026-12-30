using System.Collections.Generic;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// スキルアイコン（<c>res://Textures/SkillIcons/{MoveId}.png</c>）と、ツールチップに出す説明文。
/// アイコンがなければ null を返し、呼び出し側は技名表示に切り替える。
/// </summary>
public static class SkillIcons
{
    private const string Directory = "res://Textures/SkillIcons";

    private static readonly Dictionary<MoveId, Texture2D?> Cache = [];

    public static Texture2D? GetIcon(MoveId moveId)
    {
        if (!Cache.TryGetValue(moveId, out var texture))
        {
            texture = Load(moveId);
            Cache[moveId] = texture;
        }

        return texture;
    }

    /// <summary>暗転（相手の時間を止める演出）のあるスキルか。</summary>
    public static bool IsFreezeSkill(SkillDef skill) =>
        MoveTable.Default[skill.MoveId].SkillFreezeTicks > 0;

    /// <summary>暗転のあるスキルかで分けた区分名。</summary>
    public static string Category(SkillDef skill) => IsFreezeSkill(skill) ? "暗転スキル" : "通常スキル";

    /// <summary>スキル枠の色。暗転スキルは黄色、通常スキルはオレンジ。</summary>
    public static Color FrameColor(SkillDef skill) =>
        IsFreezeSkill(skill) ? new Color("ffd940") : new Color("ff8a2a");

    /// <summary>アイコンにカーソルを合わせたときに出す、名前・区分・説明・消費と再使用待ち。</summary>
    public static string Tooltip(SkillDef skill)
    {
        var move = MoveTable.Default[skill.MoveId];
        var cooldown = skill.CooldownTicks / (float)FighterSim.TicksPerSecond;
        return $"{move.Name}（{skill.DisplayName}）\n"
            + $"{Category(skill)}　MP{skill.MpCost:0}　CD{cooldown:0.#}秒{(skill.AllowAir ? "　空中可" : "")}\n"
            + skill.Description;
    }

    /// <summary>Godotに取り込む前の、置いただけのPNGも読めるようにする。</summary>
    private static Texture2D? Load(MoveId moveId)
    {
        var path = $"{Directory}/{moveId}.png";
        if (ResourceLoader.Exists(path))
        {
            return ResourceLoader.Load<Texture2D>(path);
        }

        if (!FileAccess.FileExists(path) || Image.LoadFromFile(ProjectSettings.GlobalizePath(path)) is not { } image)
        {
            return null;
        }

        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
