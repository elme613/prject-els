using Godot;

namespace Els.Game.Character;

/// <summary>
/// キャラクター・武器・敵・飛び道具用のシェーダー。中身は <see cref="LowPolyShaderCode"/> にある。背景には <see cref="View.SceneryShader"/> を使う。
/// 面の材質は、頂点カラーのアルファに入れた <see cref="PartKind"/> で見分ける。
/// </summary>
/// <remarks>シェーダーは全マテリアルで1つを共有する。</remarks>
internal static class LowPolyShader
{
    private static readonly StringName HeatColor = "heat_color";
    private static readonly StringName HeatAmount = "heat_amount";
    private static readonly StringName FlashColor = "flash_color";
    private static readonly StringName FlashAmount = "flash_amount";
    private static readonly StringName FaceTexture = "face_texture";
    private static readonly StringName PaintScale = "paint_scale";
    private static readonly StringName OutlineAmount = "outline_amount";
    private static readonly StringName OutlineColor = "outline_color";
    private static readonly StringName OutlineWidth = "outline_width";
    private static readonly StringName DimExempt = "dim_exempt";
    private static readonly StringName GlitchAmount = "glitch_amount";
    private static readonly StringName GlitchTime = "glitch_time";
    private static readonly StringName GlitchOrigin = "glitch_origin";

    private static Shader? _shader;
    private static Shader? _outlineShader;

    /// <param name="paintScale">塗りムラの細かさ。遠くに置く大きな物ほど下げて、ちらつかない大きな筆致にする。</param>
    /// <param name="dimExempt">暗転で暗くしないか。キャラクターと飛び道具は true、背景は false。</param>
    public static ShaderMaterial CreateMaterial(float paintScale = 1f, bool dimExempt = false)
    {
        _shader ??= new Shader { Code = LowPolyShaderCode.Surface };
        _outlineShader ??= new Shader { Code = LowPolyShaderCode.Outline };
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter(PaintScale, paintScale);
        material.SetShaderParameter(DimExempt, dimExempt ? 1f : 0f);
        material.NextPass = new ShaderMaterial { Shader = _outlineShader };
        return material;
    }

    /// <summary>スーパーアーマーなどの太い輪郭線を出す。0 のときは、極細の色付きの線に戻る。</summary>
    /// <param name="material"><see cref="CreateMaterial"/> で作ったマテリアル。</param>
    /// <param name="amount">太い輪郭線の強さ（0で通常の極細の線）。</param>
    /// <param name="width">輪郭線の太さ(m)。</param>
    public static void SetOutline(ShaderMaterial material, float amount, float width = 0.026f, Color? color = null)
    {
        var outline = (ShaderMaterial)material.NextPass;
        outline.SetShaderParameter(OutlineAmount, amount);
        outline.SetShaderParameter(OutlineWidth, width);
        outline.SetShaderParameter(OutlineColor, color ?? new Color(1f, 0.14f, 0.08f));
    }

    /// <param name="heat">急降下の発色の強さ（0〜1）。</param>
    /// <param name="flash">被弾フラッシュの強さ（0〜1）。</param>
    public static void SetGlow(ShaderMaterial material, Color heatColor, float heat, Color flashColor, float flash)
    {
        material.SetShaderParameter(HeatColor, heatColor);
        material.SetShaderParameter(HeatAmount, heat);
        material.SetShaderParameter(FlashColor, flashColor);
        material.SetShaderParameter(FlashAmount, flash);
    }

    /// <summary>デジタル転送の乱れを設定する。シアンとマゼンタに割れながら縦に伸び、1 で完全に消える。</summary>
    /// <param name="amount">乱れの強さ（0〜1）。0 なら通常の見た目になる。</param>
    /// <param name="time">乱れを動かす時刻(秒)。</param>
    /// <param name="origin">足元のワールド座標。体のすべての部品へ同じ値を渡す。</param>
    public static void SetGlitch(ShaderMaterial material, float amount, float time, Vector3 origin = default)
    {
        material.SetShaderParameter(GlitchAmount, amount);
        material.SetShaderParameter(GlitchTime, time);
        material.SetShaderParameter(GlitchOrigin, origin);
        ((ShaderMaterial)material.NextPass).SetShaderParameter(GlitchAmount, amount);
    }

    public static void SetFace(ShaderMaterial material, Texture2D face) => material.SetShaderParameter(FaceTexture, face);
}
