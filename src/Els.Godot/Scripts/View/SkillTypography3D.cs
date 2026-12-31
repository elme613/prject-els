using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 暗転スキル発動時にキャラクターの背後へ画面幅いっぱいの極太イタリック技名を浮かび上がらせる3D演出。
/// 出現時のマルチカラーフラッシュ、スキル色のグラデーション表示（非発光）、終了時の黒反転＋横グリッチ崩れをシェーダーで表現する。
/// </summary>
internal sealed partial class SkillTypography3D : Node3D
{
    private const int TextureWidth = 2048;
    private const int TextureHeight = 840;
    private const float TextureAspect = (float)TextureWidth / TextureHeight;

    private const int MaxSingleLineFontSize = 330;
    private const int MaxWipeoutFontSize = 560;
    private const int WrapThresholdFontSize = 230;
    private const int MaxTwoLineFontSize = 280;
    private const int MinFontSize = 96;
    private const float TargetTextWidth = 1820f;
    private const float WipeoutTargetTextWidth = 1920f;
    private const float TargetTwoLineHeight = 720f;

    /// <summary>発動終了（暗転明け）後、ホールドを保ってからグリッチ退場へ入るまでの猶予秒数。</summary>
    private const float HoldSeconds = 0.28f;
    private const float WipeoutHoldSeconds = 3.32f;

    /// <summary>黒反転＋横グリッチで千切れて消えるまでの秒数。</summary>
    private const float ExitSeconds = 0.24f;
    private const float WipeoutExitSeconds = 0.68f;

    /// <summary>キャラクター（ライン中央）よりどれだけ奥（カメラと逆方向）へ配置するか(m)。</summary>
    private const float BehindDepth = 2.25f;

    /// <summary>画面幅に対する文字クワッドの横幅割合。</summary>
    private const float ScreenWidthFill = 0.96f;
    private const float WipeoutScreenWidthFill = 0.74f;

    /// <summary>画面縦方向に対する配置オフセット（少し上寄りに置いてキャラの上半身〜頭と映える構図にする）。</summary>
    private const float VerticalScreenBias = 0.06f;

    private static readonly StringName TextTexParam = "text_tex";
    private static readonly StringName ColorTopParam = "color_top";
    private static readonly StringName ColorBottomParam = "color_bottom";
    private static readonly StringName ColorAccentParam = "color_accent";
    private static readonly StringName AgeParam = "age";
    private static readonly StringName ExitProgressParam = "exit_progress";
    private static readonly StringName SeedParam = "seed";

    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;

        uniform sampler2D text_tex : source_color, filter_linear, repeat_disable;
        uniform vec3 color_top : source_color = vec3(1.0, 0.92, 0.55);
        uniform vec3 color_bottom : source_color = vec3(1.0, 0.35, 0.08);
        uniform vec3 color_accent : source_color = vec3(0.35, 0.85, 1.0);
        uniform float age = 0.0;
        uniform float exit_progress : hint_range(0.0, 1.0) = 0.0;
        uniform float seed = 1.0;

        float hash11(float p) {
            p = fract(p * 0.1031);
            p *= p + 33.33;
            p *= p + p;
            return fract(p);
        }

        float sample_alpha(vec2 uv) {
            if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
                return 0.0;
            }
            return texture(text_tex, uv).a;
        }

        void fragment() {
            vec2 uv = UV;

            // 出現直後の衝撃グリッチと、退場時の横スライス崩れ
            float intro_flash = exp(-age * 26.0);
            float slice_id_fine = floor(uv.y * 54.0);
            float slice_id_coarse = floor(uv.y * 14.0);
            float step_time = floor(age * 42.0) + seed * 17.0;

            float n_fine = hash11(slice_id_fine * 13.7 + step_time);
            float n_coarse = hash11(slice_id_coarse * 29.3 + step_time * 0.7);

            float glitch_shift = 0.0;
            if (intro_flash > 0.04) {
                float intro_kick = step(0.62, n_coarse) * (n_fine - 0.5) * 0.055 * intro_flash;
                glitch_shift += intro_kick;
            }

            float exit_mask = 1.0;
            if (exit_progress > 0.001) {
                float tear = smoothstep(0.0, 0.85, exit_progress);
                float dir_fine = (n_fine - 0.5) * 2.0;
                float dir_coarse = (n_coarse - 0.5) * 2.0;
                glitch_shift += (dir_fine * 0.095 + dir_coarse * 0.065) * tear * tear;

                // 横スライス単位でランダムに千切れて消滅させる
                float band_cut = hash11(slice_id_fine * 7.13 + seed * 41.0);
                float block_cut = hash11(floor(uv.x * 18.0) * 5.7 + slice_id_fine * 19.1 + seed * 11.0);
                float dissolve_threshold = smoothstep(0.22, 0.98, exit_progress);
                float slice_alive = step(dissolve_threshold, mix(band_cut, block_cut, 0.45));
                exit_mask = slice_alive * (1.0 - smoothstep(0.86, 1.0, exit_progress));
            }

            vec2 base_uv = uv + vec2(glitch_shift, 0.0);

            // 出現直後と退場時にRGB色収差をかける
            float chroma = 0.002 + intro_flash * 0.022 + exit_progress * 0.014;
            float a_r = sample_alpha(base_uv + vec2(chroma, -chroma * 0.25));
            float a_g = sample_alpha(base_uv);
            float a_b = sample_alpha(base_uv + vec2(-chroma, chroma * 0.25));

            // 輪郭抽出（出現一瞬の白抜き枠＆退場時の縁ノイズ用）
            vec2 px = vec2(0.0022, 0.0055);
            float a_up = sample_alpha(base_uv + vec2(0.0, -px.y));
            float a_dn = sample_alpha(base_uv + vec2(0.0, px.y));
            float a_lt = sample_alpha(base_uv + vec2(-px.x, 0.0));
            float a_rt = sample_alpha(base_uv + vec2(px.x, 0.0));
            float edge = clamp(a_g - min(min(a_up, a_dn), min(a_lt, a_rt)), 0.0, 1.0);

            // 縦グラデーション＋微細走査線（ブルームが乗らないようLDR範囲に収める）
            float grad_t = smoothstep(0.14, 0.86, uv.y);
            vec3 grad_color = mix(color_top, color_bottom, grad_t);
            float scanline = 0.95 + 0.05 * sin(uv.y * 280.0);
            vec3 body_color = grad_color * scanline;

            // 出現一瞬のマルチカラーフラッシュ（紫・シアン・マゼンタ・白抜け）
            float multi_phase = smoothstep(0.085, 0.0, age);
            vec3 rainbow = mix(
                vec3(0.28, 0.85, 1.0),
                mix(vec3(0.95, 0.22, 0.92), color_accent, 0.5),
                fract(uv.x * 2.2 + age * 18.0 + seed)
            );
            vec3 chroma_fringe = vec3(a_r, a_g, a_b) * mix(body_color, rainbow, 0.72);
            vec3 col = mix(body_color, rainbow, multi_phase * 0.65);

            // 出現直後の0.055秒は白抜き輪郭を強調して弾けさせる
            float hollow_burst = smoothstep(0.055, 0.0, age);
            col = mix(col, vec3(1.0), edge * hollow_burst * 0.85);
            col = mix(col, chroma_fringe, intro_flash * 0.55);

            float alpha = max(a_g, max(a_r, a_b) * (0.35 + intro_flash * 0.65));

            // 退場フェーズ：一瞬で漆黒へ反転させつつ、エッジにスキル色のノイズを残す
            if (exit_progress > 0.001) {
                float invert = smoothstep(0.0, 0.24, exit_progress);
                vec3 dark_col = vec3(0.02, 0.02, 0.035) + color_bottom * edge * 0.45 * (1.0 - exit_progress);
                col = mix(col, dark_col, invert);
            }

            float final_alpha = clamp(alpha * exit_mask, 0.0, 1.0);
            if (final_alpha < 0.02) {
                discard;
            }

            // 発光（ブルーム）を発生させないよう 0〜1 にクランプ
            ALBEDO = clamp(col, vec3(0.0), vec3(1.0));
            ALPHA = final_alpha;
        }
        """;

    private SubViewport _viewport = null!;
    private Label _label = null!;
    private FontVariation _font = null!;
    private MeshInstance3D _quad = null!;
    private QuadMesh _quadMesh = null!;
    private ShaderMaterial _material = null!;

    private bool _active;
    private float _age;
    private float _holdRemaining;
    private float _exitElapsed;
    private float _exitDuration = ExitSeconds;
    private float _screenWidthFill = ScreenWidthFill;
    private float _seed;

    public override void _Ready()
    {
        BuildViewport();
        BuildQuad();
        Visible = false;
    }

    /// <summary>スキルの技名とイメージカラーでWIPEOUT風タイポグラフィ演出を開始する。</summary>
    public void Show(SkillDef skill, Color skillColor)
    {
        // スキル色から上側ハイライト・下側ビビッド・フラッシュ用アクセントを作る（非発光）
        var top = skillColor.Lerp(Colors.White, 0.38f);
        var bottom = skillColor.Darkened(0.16f);
        bottom.S = Mathf.Clamp(bottom.S * 1.15f, 0f, 1f);
        var accent = Color.FromHsv((skillColor.H + 0.42f) % 1f, 0.88f, 1f);

        ShowText(
            skill.DisplayName.ToUpperInvariant(),
            top, bottom, accent,
            HoldSeconds, ExitSeconds,
            MaxSingleLineFontSize, TargetTextWidth, ScreenWidthFill);
    }

    /// <summary>ステージ内の敵を一掃したときの「WIPEOUT」演出を再生する。</summary>
    public void ShowWipeout() =>
        ShowText(
            "WIPEOUT",
            new Color("ffe866"), new Color("ff5c18"), new Color("2ee6ff"),
            WipeoutHoldSeconds, WipeoutExitSeconds,
            MaxWipeoutFontSize, WipeoutTargetTextWidth, WipeoutScreenWidthFill);

    private void ShowText(
        string text, Color top, Color bottom, Color accent,
        float holdSeconds, float exitSeconds,
        int maxSingleLineFontSize, float targetWidth, float screenWidthFill)
    {
        ConfigureLabelText(text, maxSingleLineFontSize, targetWidth);

        _seed = Mathf.PosMod(_seed + 1.37f, 97f) + 1f;
        _material.SetShaderParameter(ColorTopParam, top);
        _material.SetShaderParameter(ColorBottomParam, bottom);
        _material.SetShaderParameter(ColorAccentParam, accent);
        _material.SetShaderParameter(AgeParam, 0f);
        _material.SetShaderParameter(ExitProgressParam, 0f);
        _material.SetShaderParameter(SeedParam, _seed);

        _active = true;
        _age = 0f;
        _holdRemaining = holdSeconds;
        _exitElapsed = 0f;
        _exitDuration = exitSeconds;
        _screenWidthFill = screenWidthFill;
        Visible = true;
    }

    /// <summary>暗転中は退場へ移らずホールド状態を維持する。</summary>
    public void Hold()
    {
        if (!_active)
        {
            return;
        }

        _holdRemaining = Mathf.Max(_holdRemaining, HoldSeconds);
        _exitElapsed = 0f;
    }

    /// <summary>即座に演出を消去する。</summary>
    public void Clear()
    {
        _active = false;
        _holdRemaining = 0f;
        _exitElapsed = 0f;
        Visible = false;
    }

    /// <summary>毎フレーム、カメラ正対かつ発動キャラ背後の3D位置へクワッドを配置し、アニメーションを進める。</summary>
    public void Render(Camera3D? camera, Vector3 focusWorldPos, float delta)
    {
        if (!_active || camera is null)
        {
            return;
        }

        _age += delta;
        float exitProgress;
        if (_holdRemaining > 0f)
        {
            _holdRemaining = Mathf.Max(_holdRemaining - delta, 0f);
            exitProgress = 0f;
        }
        else
        {
            _exitElapsed += delta;
            exitProgress = Mathf.Clamp(_exitElapsed / _exitDuration, 0f, 1f);
            if (_exitElapsed >= _exitDuration)
            {
                Clear();
                return;
            }
        }

        _material.SetShaderParameter(AgeParam, _age);
        _material.SetShaderParameter(ExitProgressParam, exitProgress);

        // カメラからキャラまでの奥行きを測り、キャラより BehindDepth だけ奥へカメラ正対で配置する
        var camXform = camera.GlobalTransform;
        var camPos = camXform.Origin;
        var camForward = -camXform.Basis.Z;
        var camUp = camXform.Basis.Y;

        var focusDepth = Mathf.Max((focusWorldPos - camPos).Dot(camForward), 3.5f);
        var planeDepth = focusDepth + BehindDepth;

        var viewportSize = camera.GetViewport().GetVisibleRect().Size;
        var screenAspect = viewportSize.Y > 1f ? viewportSize.X / viewportSize.Y : 16f / 9f;
        var visibleHeight = 2f * planeDepth * Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
        var visibleWidth = visibleHeight * screenAspect;

        // 出現時の強烈な叩きつけスケールイン＋ホールド中のじわっとした膨張
        var slam = Mathf.Exp(-_age * 30f);
        var drift = 1f + Mathf.Min(_age * 0.045f, 0.045f);
        var scaleX = (1f + (slam * 0.42f)) * drift;
        var scaleY = (1f + (slam * 0.24f)) * drift;

        var quadWidth = visibleWidth * _screenWidthFill * scaleX;
        var quadHeight = (visibleWidth * _screenWidthFill / TextureAspect) * scaleY;
        _quadMesh.Size = new Vector2(quadWidth, quadHeight);

        var center = camPos + (camForward * planeDepth) + (camUp * (visibleHeight * VerticalScreenBias));
        _quad.GlobalTransform = new Transform3D(camXform.Basis, center);
    }

    private void ConfigureLabelText(string text, int maxSingleLineFontSize, float targetWidth)
    {
        var singleMeasured = _font.GetStringSize(text, HorizontalAlignment.Left, -1f, maxSingleLineFontSize);
        var singleFitSize = singleMeasured.X > targetWidth
            ? (int)(maxSingleLineFontSize * (targetWidth / singleMeasured.X))
            : maxSingleLineFontSize;

        // 1行で大きく収まらない長い技名は、中央寄りのスペース（なければ半分）で2行に改行する
        if (singleFitSize < WrapThresholdFontSize && TrySplitTwoLines(text, out var line1, out var line2))
        {
            var w1 = _font.GetStringSize(line1, HorizontalAlignment.Left, -1f, MaxTwoLineFontSize).X;
            var w2 = _font.GetStringSize(line2, HorizontalAlignment.Left, -1f, MaxTwoLineFontSize).X;
            var maxLineWidth = Mathf.Max(w1, w2);
            var fitByWidth = maxLineWidth > targetWidth
                ? MaxTwoLineFontSize * (targetWidth / maxLineWidth)
                : MaxTwoLineFontSize;
            var fitByHeight = TargetTwoLineHeight / 2.05f;
            var fontSize = Mathf.Clamp((int)Mathf.Min(fitByWidth, fitByHeight), MinFontSize, MaxTwoLineFontSize);

            _label.AddThemeConstantOverride("line_spacing", -(int)(fontSize * 0.14f));
            _label.AddThemeFontSizeOverride("font_size", fontSize);
            _label.Text = $"{line1}\n{line2}";
        }
        else
        {
            var fontSize = Mathf.Clamp(singleFitSize, MinFontSize, maxSingleLineFontSize);
            _label.AddThemeConstantOverride("line_spacing", 0);
            _label.AddThemeFontSizeOverride("font_size", fontSize);
            _label.Text = text;
        }

        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private static bool TrySplitTwoLines(string text, out string line1, out string line2)
    {
        var trimmed = text.Trim();
        if (trimmed.Length < 4)
        {
            line1 = trimmed;
            line2 = string.Empty;
            return false;
        }

        // 中央に最も近いスペース位置を探して単語の切れ目で改行する
        var bestSpace = -1;
        var bestDist = int.MaxValue;
        var mid = trimmed.Length / 2;
        for (var i = 1; i < trimmed.Length - 1; i++)
        {
            if (trimmed[i] != ' ')
            {
                continue;
            }

            var dist = Mathf.Abs(i - mid);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestSpace = i;
            }
        }

        if (bestSpace > 0)
        {
            line1 = trimmed[..bestSpace].TrimEnd();
            line2 = trimmed[(bestSpace + 1)..].TrimStart();
            return line1.Length > 0 && line2.Length > 0;
        }

        line1 = trimmed[..mid];
        line2 = trimmed[mid..];
        return true;
    }

    private void BuildViewport()
    {
        var systemFont = new SystemFont
        {
            FontNames = ["Impact", "Arial Black", "Segoe UI Black", "Meiryo", "Yu Gothic UI"],
            FontWeight = 900,
            Antialiasing = TextServer.FontAntialiasing.Gray,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
        };

        _font = new FontVariation
        {
            BaseFont = systemFont,
            VariationTransform = new Transform2D(1f, 0f, -0.22f, 1f, 0f, 0f),
            SpacingGlyph = -6,
        };

        _viewport = new SubViewport
        {
            Name = "TypographyViewport",
            Size = new Vector2I(TextureWidth, TextureHeight),
            TransparentBg = true,
            Disable3D = true,
            HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        AddChild(_viewport);

        _label = new Label
        {
            Name = "SkillTitle",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Off,
            ClipText = false,
            Size = new Vector2(TextureWidth, TextureHeight),
        };
        _label.AddThemeFontOverride("font", _font);
        _label.AddThemeFontSizeOverride("font_size", MaxSingleLineFontSize);
        _label.AddThemeColorOverride("font_color", Colors.White);
        _viewport.AddChild(_label);
    }

    private void BuildQuad()
    {
        var shader = new Shader { Code = ShaderCode };
        _material = new ShaderMaterial
        {
            Shader = shader,
            RenderPriority = -2,
        };
        _material.SetShaderParameter(TextTexParam, _viewport.GetTexture());

        _quadMesh = new QuadMesh { Size = new Vector2(12f, 12f / TextureAspect) };
        _quad = new MeshInstance3D
        {
            Name = "TypographyQuad",
            Mesh = _quadMesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 40f,
        };
        AddChild(_quad);
    }
}