using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// 夜の休憩マップ。どこへも道の続かない平らな野営地で、両端を岩と丸太で塞ぎ、中央に焚き火を置く。
/// 地面と森は <see cref="Stage3D"/> が作り、ここでは囲い・焚き火・野営の小物だけを足す。
/// </summary>
public partial class RestCamp3D : Node3D
{
    /// <summary>移動できる範囲の両端と、プレイヤー・焚き火・カカシの位置(s)。</summary>
    public const float MinS = 20f;
    public const float MaxS = 38f;
    public const float PlayerS = 23.5f;
    public const float CampfireS = 29f;
    public const float ScarecrowS = 34.5f;

    /// <summary>月が見えるよう、奥の木を植えない範囲(s)。</summary>
    internal const float MoonGapMinS = 28.2f;
    internal const float MoonGapMaxS = 35.5f;

    /// <summary>焚き火のメニューを開ける、焚き火からの距離(m)。</summary>
    private const float CampfireReach = 2.4f;

    /// <summary>焚き火は、前を通れるようラインより奥に置く。</summary>
    private const float CampfireLateral = -1.75f;

    private const float FireLightEnergy = 5.2f;

    private static readonly Color FireColor = new("ff9440");
    private static readonly Color PromptColor = new("ffe2a0");
    private static readonly Color Log = new("a8784e");
    private static readonly Color LogEnd = new("d3a56c");
    private static readonly Color CampStone = new("9a917f");
    private static readonly Color Canvas = new("b9855a");

    private const string FlameCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

        global uniform float freeze_dim;

        uniform vec3 base_color : source_color = vec3(1.0, 0.35, 0.08);
        uniform vec3 tip_color : source_color = vec3(1.0, 0.7, 0.2);
        uniform float brightness = 1.6;
        uniform float phase = 0.0;

        varying float height;

        void vertex() {
            // 根元は動かさず、先端ほど大きく揺らして伸び縮みさせる。
            height = clamp(VERTEX.y, 0.0, 1.0);
            float t = TIME * 5.2 + phase;
            float sway = height * height;
            VERTEX.y *= 1.0 + 0.16 * sin(t * 1.7) + 0.09 * sin(t * 2.9 + 1.3);
            VERTEX.x += (sin(t + height * 4.0) * 0.13 + sin(t * 2.3 + height * 7.0) * 0.06) * sway;
            VERTEX.z += cos(t * 1.2 + height * 5.0) * 0.1 * sway;
            VERTEX.xz *= 1.0 + 0.1 * sin(t * 2.6 - height * 6.0) * height;
        }

        void fragment() {
            ALBEDO = mix(base_color, tip_color, height) * brightness * mix(0.25, 1.0, freeze_dim);
        }
        """;

    private static Shader? _flameShader;
    private static ArrayMesh? _flameMesh;

    /// <summary>月と星の塗りと、暗転していないときの色。</summary>
    private readonly List<(StandardMaterial3D Material, Color Color)> _skyMaterials = [];

    private OmniLight3D? _light;
    private Label3D? _prompt;
    private float _time;
    private float _promptShown;

    /// <summary>焚き火の上に出す操作案内の、キーの表示名。</summary>
    public string PromptKey { get; set; } = string.Empty;

    /// <summary>プレイヤーが近くにいて、案内を出すか。</summary>
    public bool PromptVisible { get; set; }

    /// <summary>足場のない、休憩マップだけの地形。</summary>
    public static LineMap CreateMap(LineMap stage) => stage.WithPlatforms([], null, []).WithBounds(MinS, MaxS);

    public static bool IsNearCampfire(float s) => Mathf.Abs(s - CampfireS) <= CampfireReach;

    /// <summary>今のステージの曲がりに沿って、野営地を組み直して表示する。</summary>
    public void Build(Stage3D stage)
    {
        Clear();
        Visible = true;
        var paint = SceneryShader.CreateMaterial(stage.Theme, colorDepth: 1.22f);
        BuildBarrier(this, stage, paint, MinS, -1);
        BuildBarrier(this, stage, paint, MaxS, 1);

        // 天幕の裏は空けておく。
        BuildBackFence(this, stage, paint, 23.4f, 26.6f);
        BuildCampProps(stage, paint);
        BuildCampfire(stage, paint);
        BuildSky(stage);
    }

    /// <summary>野営地を片付ける。休憩マップ以外のステージへ移るときに呼ぶ。</summary>
    public void Clear()
    {
        Visible = false;
        PromptVisible = false;
        _promptShown = 0f;
        _light = null;
        _prompt = null;
        _skyMaterials.Clear();
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
    }

    /// <summary>スキル暗転に合わせて、月と星を空と一緒に暗くする。</summary>
    /// <param name="dim">背景の明るさ（0〜1）。</param>
    public void SetDim(float dim)
    {
        foreach (var (material, color) in _skyMaterials)
        {
            material.AlbedoColor = (color * dim) with { A = 1f };
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || _light is null || _prompt is null)
        {
            return;
        }

        // 周期の違う波を重ねて、不規則に見える炎の揺らぎにする。
        _time = Mathf.PosMod(_time + (float)delta, 1000f);
        var flicker = 1f + (0.1f * Mathf.Sin(_time * 7.3f)) + (0.07f * Mathf.Sin((_time * 13.7f) + 1.1f)) + (0.05f * Mathf.Sin((_time * 23.9f) + 2.4f));
        _light.LightEnergy = FireLightEnergy * flicker;
        _promptShown = Mathf.MoveToward(_promptShown, PromptVisible ? 1f : 0f, (float)delta * 6f);
        ShowPrompt(_prompt, $"[{PromptKey}] 焚き火メニュー", _promptShown);
    }

    /// <summary>操作案内の文字。表示は <see cref="ShowPrompt"/> で切り替える。</summary>
    internal static Label3D CreatePrompt(Vector3 position) => new()
    {
        Name = "Prompt",
        Position = position,
        FontSize = 72,
        OutlineSize = 22,
        PixelSize = 0.0046f,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        NoDepthTest = true,
        RenderPriority = 3,
        OutlineRenderPriority = 2,
        Visible = false,
    };

    /// <param name="shown">濃さ（0〜1）。</param>
    internal static void ShowPrompt(Label3D prompt, string text, float shown)
    {
        prompt.Visible = shown > 0.01f;
        if (!prompt.Visible)
        {
            return;
        }

        if (prompt.Text != text)
        {
            prompt.Text = text;
            ViewParts.FitFocus(prompt);
        }

        prompt.Modulate = PromptColor with { A = shown };
        prompt.OutlineModulate = new Color(0.05f, 0.03f, 0.02f, shown * 0.9f);
    }

    /// <summary>端を塞ぐ囲い。手前から順に、尖らせた丸太の柵・石垣・重なる大岩を、通路の幅いっぱいに並べる。</summary>
    /// <param name="end">移動範囲の端(s)。</param>
    /// <param name="outward">外側の向き。</param>
    /// <param name="lit">内側の松明に火を灯すか。</param>
    internal static void BuildBarrier(Node3D parent, Stage3D stage, Material paint, float end, int outward, bool lit = true)
    {
        var b = CreateWoodBuilder(840 + outward);
        for (var i = 0; i < 7; i++)
        {
            // 内側へ尖った先を向けて、斜めに立てた丸太。
            var z = 1.35f - (i * 0.8f);
            var lean = 0.5f + (i % 3 * 0.12f);
            AddLog(b, new Vector3(1.15f * outward, -0.2f, z + 0.1f), new Vector3((1.15f - lean) * outward, 1.5f + (i % 2 * 0.28f), z - 0.06f), 0.13f, sharp: true);
        }

        AddLog(b, new Vector3(1.02f * outward, 0.55f, 1.75f), new Vector3(1.02f * outward, 0.62f, -4f), 0.1f, sharp: false);
        AddLog(b, new Vector3(0.86f * outward, 1.05f, 1.7f), new Vector3(0.86f * outward, 0.98f, -4f), 0.09f, sharp: false);
        Place(parent, stage, "Barricade", b.Build(), paint, end, 0f);

        ReadOnlySpan<(float Out, float Lateral, float Scale, float Lift)> rocks =
        [
            (2.3f, 0.7f, 1.05f, 0f), (2.5f, -1.1f, 1.35f, 0f), (2.4f, -3.1f, 1.5f, 0f), (4f, 0.2f, 1.6f, 0f), (4.2f, -2.2f, 1.95f, 0f),
            (3.4f, -4.8f, 1.7f, 0f), (5.9f, -0.4f, 2.1f, 0.1f), (6.1f, -3.6f, 2.5f, 0.1f), (8.2f, -1.6f, 2.8f, 0.1f), (8.6f, -5.2f, 2.7f, 0.1f),
        ];
        for (var i = 0; i < rocks.Length; i++)
        {
            var (distance, lateral, scale, lift) = rocks[i];
            var rock = Place(parent, stage, "Boulder", BuildRock(520 + (i % 4)), paint, end + (outward * distance), lateral, yaw: (i * 77f) + (outward * 40f), scale: scale);
            rock.Position += Vector3.Up * lift;
        }

        Place(parent, stage, "Wall", SceneryMeshes.BuildWall(540 + outward), paint, end + (outward * 1.75f), -3.9f, yaw: 78f * outward, scale: 1.2f);
        Place(parent, stage, "Rubble", SceneryMeshes.BuildRubble(232), paint, end + (outward * 1.5f), 0.9f, yaw: 30f, scale: 0.9f);

        // 囲いが闇に沈まないよう、内側に松明を1本立てる。
        var torch = CreateWoodBuilder(845);
        AddLog(torch, new Vector3(0f, -0.2f, 0f), new Vector3(0f, 1.5f, 0f), 0.07f, sharp: false);
        torch.Loft(7, new Color("4a3c38"), [new(1.42f, 0.09f, 0.09f), new(1.56f, 0.15f, 0.15f), new(1.6f, 0.1f, 0.1f)]);
        var post = Place(parent, stage, "Torch", torch.Build(), paint, end - (outward * 0.35f), -2.5f);
        if (lit)
        {
            AddFlame(post, new Vector3(0f, 1.55f, 0f), new Vector3(0.13f, 0.48f, 0.13f), new Color("ff6a18"), new Color("ffc04a"), 1.5f, outward * 2.3f);
            post.AddChild(new OmniLight3D
            {
                Name = "TorchLight", Position = new Vector3(0f, 1.9f, 0.7f), LightColor = FireColor, LightEnergy = 2.2f, LightSpecular = 0.1f, OmniRange = 5.5f, ShadowEnabled = false,
            });
        }

        // 岩の向こうの通路にも木を立て、先へ続く道を見せない。
        for (var i = 0; i < 6; i++)
        {
            var tree = i % 2 == 0 ? SceneryMeshes.BuildConifer(130 + i) : SceneryMeshes.BuildTree(110 + i);
            Place(parent, stage, "BarrierTree", tree, paint, end + (outward * (5.2f + (i * 1.5f))), (i % 3 * -1.7f) - 0.2f, yaw: i * 65f, scale: 1.05f + (i % 3 * 0.15f));
        }
    }

    /// <summary>広場の奥に沿って立てる、低い丸太の柵。</summary>
    /// <param name="gapMin">柵を立てずに空けておく範囲(s)の両端。</param>
    internal static void BuildBackFence(Node3D parent, Stage3D stage, Material paint, float gapMin, float gapMax)
    {
        const float lateral = -5.1f;
        var random = new Random(850);
        for (var s = MinS + 0.6f; s < MaxS - 1f; s += 1.9f)
        {
            if (s > gapMin && s < gapMax)
            {
                continue;
            }

            var b = CreateWoodBuilder(851 + (int)(s * 10f));
            var top = 0.95f + (random.NextSingle() * 0.25f);
            AddLog(b, new Vector3(0f, -0.3f, 0f), new Vector3(0.04f, top, 0f), 0.1f, sharp: true);
            AddLog(b, new Vector3(-0.15f, 0.36f, 0.1f), new Vector3(1.98f, 0.42f, 0.1f), 0.06f, sharp: false);
            AddLog(b, new Vector3(-0.15f, 0.72f, 0.1f), new Vector3(1.98f, 0.66f, 0.1f), 0.06f, sharp: false);
            Place(parent, stage, "Fence", b.Build(), paint, s, lateral);
        }
    }

    /// <summary>天幕・腰掛けの丸太・薪の山・カカシの根元の土盛り。</summary>
    private void BuildCampProps(Stage3D stage, Material paint)
    {
        var tent = CreateWoodBuilder(860);
        const float halfWidth = 1.35f;
        const float depth = 1.1f;
        const float ridge = 1.75f;
        foreach (var z in (ReadOnlySpan<float>)[-depth, depth])
        {
            AddLog(tent, new Vector3(-halfWidth, -0.1f, z), new Vector3(0.1f, ridge + 0.2f, z), 0.05f, sharp: false);
            AddLog(tent, new Vector3(halfWidth, -0.1f, z), new Vector3(-0.1f, ridge + 0.2f, z), 0.05f, sharp: false);
        }

        AddLog(tent, new Vector3(0f, ridge, -depth - 0.2f), new Vector3(0f, ridge, depth + 0.2f), 0.05f, sharp: false);
        tent.Surface = SurfaceKind.Smooth;
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            // 布は両面に張り、中央を少したるませる。
            Vector3 Point(float t, float z) => new(side * halfWidth * 0.97f * t, (ridge * (1f - t)) - (Mathf.Sin(t * Mathf.Pi) * 0.1f) + 0.02f, z);
            for (var i = 0; i < 4; i++)
            {
                var (from, to) = (i / 4f, (i + 1) / 4f);
                var color = i % 2 == 0 ? Canvas : Canvas.Lightened(0.1f);
                tent.Quad(Point(from, -depth), Point(to, -depth), Point(to, depth), Point(from, depth), color);
                tent.Quad(Point(from, depth), Point(to, depth), Point(to, -depth), Point(from, -depth), color.Darkened(0.25f));
            }
        }

        tent.Triangle(new(-halfWidth, 0f, -depth), new(halfWidth, 0f, -depth), new(0f, ridge, -depth), Canvas.Darkened(0.35f));
        tent.Triangle(new(halfWidth, 0f, -depth), new(-halfWidth, 0f, -depth), new(0f, ridge, -depth), Canvas.Darkened(0.35f));
        tent.Surface = SurfaceKind.Leaf;
        tent.Box(new Vector3(0f, 0.08f, 0.1f), new Vector3(1.3f, 0.16f, 1.8f), new Color("7d8f5c"), 0.05f);
        Place(stage, "Tent", tent.Build(), paint, 25f, -4f, yaw: 16f);

        // 焚き火を囲む腰掛け。
        foreach (var (offset, yaw) in (ReadOnlySpan<(float, float)>)[(-2f, 68f), (2f, -68f)])
        {
            var seat = CreateWoodBuilder(861);
            AddLog(seat, new Vector3(-0.75f, 0.2f, 0f), new Vector3(0.75f, 0.2f, 0f), 0.23f, sharp: false);
            Place(stage, "LogSeat", seat.Build(), paint, CampfireS + offset, CampfireLateral - 0.5f, yaw: yaw);
        }

        var pile = CreateWoodBuilder(862);
        for (var row = 0; row < 3; row++)
        {
            for (var i = 0; i < 4 - row; i++)
            {
                var center = new Vector3((i - ((3 - row) * 0.5f)) * 0.27f, 0.13f + (row * 0.23f), 0f);
                AddLog(pile, center + (Vector3.Back * 0.5f), center + (Vector3.Forward * 0.5f), 0.125f, sharp: false);
            }
        }

        Place(stage, "Woodpile", pile.Build(), paint, 32f, -3.8f, yaw: -12f);

        var mound = new LowPolyMeshBuilder(863) { ValueJitter = 0.09f, Wobble = 0.03f, Surface = SurfaceKind.Soil };
        mound.Loft(10, new Color("7e624a"), [new(-0.05f, 0.62f, 0.55f), new(0.08f, 0.45f, 0.4f), new(0.15f, 0.2f, 0.18f)]);
        mound.Surface = SurfaceKind.Rock;
        for (var i = 0; i < 7; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Tau / 7f);
            mound.Icosphere(new Vector3(cos * 0.5f, 0.05f, sin * 0.44f), new Vector3(0.14f, 0.11f, 0.12f), CampStone, 1);
        }

        Place(stage, "ScarecrowMound", mound.Build(), paint, ScarecrowS, 0f);
    }

    /// <summary>石の輪・組んだ薪・揺れる炎・火の粉・暖色の光。</summary>
    private void BuildCampfire(Stage3D stage, Material paint)
    {
        var root = new Node3D { Name = "Campfire", Transform = GetFrame(stage, CampfireS, CampfireLateral) };
        AddChild(root);

        var stones = new LowPolyMeshBuilder(870) { ValueJitter = 0.1f, Wobble = 0.03f, Surface = SurfaceKind.Rock };
        for (var i = 0; i < 11; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Tau / 11f);
            stones.Icosphere(new Vector3(cos * 0.72f, 0.09f, sin * 0.72f), new Vector3(0.2f, 0.15f + (i % 3 * 0.025f), 0.17f), CampStone.Darkened(i % 2 * 0.08f), 1);
        }

        stones.Surface = SurfaceKind.Soil;
        stones.Wobble = 0f;
        stones.Loft(12, new Color("3b2f2b"), [new(-0.05f, 0.7f, 0.7f), new(0.035f, 0.62f, 0.62f)]);
        ViewParts.AddMesh(root, "Stones", stones.Build(), paint, Vector3.Zero);

        // 中心へ立て掛けて組んだ薪。
        var wood = CreateWoodBuilder(871);
        for (var i = 0; i < 6; i++)
        {
            var (sin, cos) = Mathf.SinCos((i * Mathf.Tau / 6f) + 0.3f);
            AddLog(wood, new Vector3(cos * 0.52f, 0.05f, sin * 0.52f), new Vector3(cos * -0.08f, 0.62f, sin * -0.08f), 0.075f, sharp: false);
        }

        ViewParts.AddMesh(root, "Firewood", wood.Build(), paint, Vector3.Zero);

        // 外側の赤から内側の白熱まで、層ごとに揺れをずらす。
        ReadOnlySpan<(Vector3 Position, Vector3 Size, Color Base, Color Tip, float Brightness)> layers =
        [
            (new(0f, 0.12f, -0.08f), new(0.4f, 1.3f, 0.36f), new("e8380f"), new("ff6a1c"), 1.25f),
            (new(-0.2f, 0.1f, 0.02f), new(0.22f, 0.8f, 0.22f), new("f0480f"), new("ff8424"), 1.35f),
            (new(0.21f, 0.1f, 0.02f), new(0.22f, 0.92f, 0.22f), new("f0480f"), new("ff8424"), 1.35f),
            (new(0.02f, 0.12f, 0.16f), new(0.27f, 0.92f, 0.22f), new("ff7a18"), new("ffb02e"), 1.5f),
            (new(-0.01f, 0.13f, 0.27f), new(0.17f, 0.58f, 0.14f), new("ffd35a"), new("fff0b0"), 1.7f),
        ];
        for (var i = 0; i < layers.Length; i++)
        {
            var (position, size, baseColor, tipColor, brightness) = layers[i];
            AddFlame(root, position, size, baseColor, tipColor, brightness, i * 1.9f);
        }

        root.AddChild(CreateEmbers());
        _light = new OmniLight3D
        {
            Name = "FireLight",
            Position = new Vector3(0f, 1.25f, 0.85f),
            LightColor = FireColor,
            LightEnergy = FireLightEnergy,
            LightSpecular = 0.2f,
            OmniRange = 10.5f,
            OmniAttenuation = 1.05f,
            ShadowEnabled = true,
            ShadowBlur = 1.6f,
        };
        root.AddChild(_light);

        _prompt = CreatePrompt(new Vector3(0f, 2.35f, 0.3f));
        root.AddChild(_prompt);
    }

    /// <param name="phase">揺れをずらす量。</param>
    internal static void AddFlame(Node3D parent, Vector3 position, Vector3 size, Color baseColor, Color tipColor, float brightness, float phase)
    {
        var material = new ShaderMaterial { Shader = _flameShader ??= new Shader { Code = FlameCode } };
        material.SetShaderParameter("base_color", baseColor);
        material.SetShaderParameter("tip_color", tipColor);
        material.SetShaderParameter("brightness", brightness);
        material.SetShaderParameter("phase", phase);
        var mesh = ViewParts.AddMesh(parent, "Flame", _flameMesh ??= BuildFlame(), material, position);
        mesh.Scale = size;
        mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>苔のない、角張った岩。大小3つを寄せる。半径は約1m。</summary>
    private static ArrayMesh BuildRock(int seed)
    {
        var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.13f, Wobble = 0.17f, Surface = SurfaceKind.Rock };
        b.Icosphere(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1.05f, 0.9f), CampStone, 1);
        b.Wobble = 0.1f;
        b.Icosphere(new Vector3(0.68f, 0.18f, 0.45f), new Vector3(0.48f, 0.5f, 0.42f), CampStone.Lightened(0.12f), 1);
        b.Icosphere(new Vector3(-0.66f, 0.1f, 0.5f), new Vector3(0.38f, 0.34f, 0.36f), CampStone.Darkened(0.1f), 1);
        return b.Build();
    }

    /// <summary>木々の切れ間に浮かぶ、月と星。</summary>
    private void BuildSky(Stage3D stage)
    {
        var random = new Random(880);
        var middle = GetFrame(stage, CampfireS, 0f);
        var stars = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = GlowMeshes.CreateDisc(), InstanceCount = 150 };
        for (var i = 0; i < stars.InstanceCount; i++)
        {
            var at = middle * new Vector3(Mathf.Lerp(-62f, 62f, random.NextSingle()), Mathf.Lerp(4f, 27f, random.NextSingle()), -72f);
            stars.SetInstanceTransform(i, new Transform3D(middle.Basis.ScaledLocal(Vector3.One * Mathf.Lerp(0.1f, 0.32f, random.NextSingle())), at));
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "Stars", Multimesh = stars, MaterialOverride = CreateSkyMaterial(new Color(1.1f, 1.25f, 1.6f)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        ReadOnlySpan<(float Size, float Alpha)> layers = [(8.5f, 0.3f), (2.7f, 1.25f)];
        foreach (var (size, alpha) in layers)
        {
            var moon = ViewParts.AddMesh(
                this, "Moon", size > 5f ? GlowMeshes.CreateDisc() : new SphereMesh { Radius = 1f, Height = 2f }, CreateSkyMaterial(new Color(0.62f, 0.75f, 1f) * alpha), Vector3.Zero);
            moon.Transform = new Transform3D(middle.Basis.ScaledLocal(Vector3.One * size), middle * new Vector3(8f, 15.5f, -66f));
            moon.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
    }

    private StandardMaterial3D CreateSkyMaterial(Color color)
    {
        var material = ViewParts.CreateGlowMaterial();
        material.AlbedoColor = color with { A = 1f };
        material.DisableFog = true;
        _skyMaterials.Add((material, material.AlbedoColor));
        return material;
    }

    /// <summary>高さ1・半径1の、しずく形の炎。</summary>
    private static ArrayMesh BuildFlame()
    {
        var b = new LowPolyMeshBuilder(872) { ValueJitter = 0f, HueJitter = 0f };
        b.Loft(7, Colors.White, [new(0f, 0.55f, 0.55f), new(0.16f, 1f, 1f), new(0.38f, 0.86f, 0.86f), new(0.66f, 0.46f, 0.46f), new(1f, 0.02f, 0.02f)]);
        return b.Build();
    }

    private static GpuParticles3D CreateEmbers()
    {
        var material = ViewParts.CreateGlowMaterial();
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles;
        material.BillboardKeepScale = true;
        material.AlbedoColor = new Color(2.4f, 2.4f, 2.4f);
        var embers = GlowMeshes.CreateDisc();
        embers.SurfaceSetMaterial(0, material);
        return new GpuParticles3D
        {
            Name = "Embers",
            Position = new Vector3(0f, 0.6f, 0.1f),
            Amount = 34,
            Lifetime = 2.6f,
            Preprocess = 2.6f,
            Randomness = 0.5f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-3f, -1f, -3f), new Vector3(6f, 7f, 6f)),
            DrawPass1 = embers,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.32f,
                Direction = Vector3.Up,
                Spread = 16f,
                InitialVelocityMin = 0.7f,
                InitialVelocityMax = 1.7f,
                Gravity = new Vector3(0.12f, 0.25f, 0f),
                ScaleMin = 0.03f,
                ScaleMax = 0.075f,
                TurbulenceEnabled = true,
                TurbulenceNoiseStrength = 0.9f,
                TurbulenceNoiseScale = 2.4f,
                TurbulenceInfluenceMin = 0.05f,
                TurbulenceInfluenceMax = 0.14f,
                ColorRamp = new GradientTexture1D
                {
                    Gradient = new Gradient
                    {
                        Offsets = [0f, 0.4f, 1f],
                        Colors = [new Color("ffe08a"), new Color("ff8a2c"), new Color(0.8f, 0.15f, 0.03f, 0f)],
                    },
                },
            },
        };
    }

    internal static LowPolyMeshBuilder CreateWoodBuilder(int seed) => new(seed) { ValueJitter = 0.09f, HueJitter = 0.012f, Surface = SurfaceKind.Bark };

    /// <summary>2点の間に渡す丸太。</summary>
    /// <param name="sharp">終点側を、杭のように尖らせるか。</param>
    internal static void AddLog(LowPolyMeshBuilder b, Vector3 from, Vector3 to, float radius, bool sharp)
    {
        var axis = (to - from).Normalized();
        var side = (Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Cross(axis).Normalized();
        var length = from.DistanceTo(to);
        b.Transform = new Transform3D(new Basis(side, axis, side.Cross(axis)), from);
        b.Loft(
            7, Log,
            sharp
                ? [new(0f, radius, radius), new(length - (radius * 3.2f), radius * 0.94f, radius * 0.94f), new(length, 0.012f, 0.012f, Color: LogEnd)]
                : [new(0f, radius * 0.86f, radius * 0.86f, Color: LogEnd), new(0.02f, radius, radius), new(length - 0.02f, radius * 0.95f, radius * 0.95f), new(length, radius * 0.82f, radius * 0.82f)]);
        b.AtOrigin();
    }

    /// <summary>位置 s の、ラインに沿った向き。X が右、Z が手前。</summary>
    internal static Transform3D GetFrame(Stage3D stage, float s, float lateral)
    {
        var frame = stage.SampleMainExtendedFrame(s);
        return new Transform3D(
            new Basis(frame.Tangent, Vector3.Up, frame.Lateral), frame.Position + (frame.Lateral * lateral) + (Vector3.Up * stage.Map.GetGroundY(s)));
    }

    private MeshInstance3D Place(
        Stage3D stage, string name, Mesh mesh, Material material, float s, float lateral, float yaw = 0f, float scale = 1f) =>
        Place(this, stage, name, mesh, material, s, lateral, yaw, scale);

    /// <summary>ラインに沿った位置に、地面へ立てて置く。</summary>
    /// <param name="yaw">手前を向いた状態からの回転（度）。</param>
    internal static MeshInstance3D Place(
        Node3D parent, Stage3D stage, string name, Mesh mesh, Material material, float s, float lateral, float yaw = 0f, float scale = 1f)
    {
        var instance = ViewParts.AddMesh(parent, name, mesh, material, Vector3.Zero);
        var frame = GetFrame(stage, s, lateral);
        var turn = new Basis(Vector3.Up, Mathf.DegToRad(yaw));
        instance.Transform = new Transform3D((frame.Basis * turn).ScaledLocal(Vector3.One * scale), frame.Origin);
        return instance;
    }
}
