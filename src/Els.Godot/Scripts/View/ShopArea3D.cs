using System;
using System.Collections.Generic;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.View;

/// <summary>
/// ショップの3Dマップ。休憩マップと同じ平らな広場に、布屋根の屋台と、椅子に腰掛けたフードの店員を置く。
/// 空と森の色は <see cref="Stage3D"/> がチャプターの時間帯に合わせて作り、ここでは囲い・屋台・店員・明かりだけを足す。
/// </summary>
public partial class ShopArea3D : Node3D
{
    /// <summary>店員の位置(s)。</summary>
    public const float KeeperS = 30.4f;

    /// <summary>ショップを開ける、店員からの距離(m)。</summary>
    private const float KeeperReach = 2.4f;

    /// <summary>店員と屋台は、前を通れるようラインより奥に置く。</summary>
    private const float KeeperLateral = -1.8f;
    private const float StallS = 27.3f;
    private const float StallLateral = -3f;

    /// <summary>屋台の幅の半分・柱の奥行きの半分・カウンターの高さ(m)。</summary>
    private const float StallHalfWidth = 1.95f;
    private const float StallHalfDepth = 0.95f;
    private const float CounterHeight = 0.92f;

    private static readonly Color PostWood = new("94663f");
    private static readonly Color PlankWood = new("b98754");
    private static readonly Color DarkWood = new("7a5234");
    private static readonly Color Iron = new("4b4650");
    private static readonly Color Brass = new("d8a848");
    private static readonly Color LampColor = new("ffb45a");

    /// <summary>揺らぐ明かりと、揺らがないときの明るさ。</summary>
    private readonly List<(OmniLight3D Light, float Energy)> _lamps = [];

    private Node3D? _body;
    private Node3D? _head;
    private Label3D? _prompt;
    private float _time;
    private float _promptShown;

    /// <summary>店員の頭上に出す操作案内の、キーの表示名。</summary>
    public string PromptKey { get; set; } = string.Empty;

    /// <summary>プレイヤーが近くにいて、案内を出すか。</summary>
    public bool PromptVisible { get; set; }

    public static bool IsNearKeeper(float s) => Mathf.Abs(s - KeeperS) <= KeeperReach;

    /// <summary>今のステージの曲がりに沿って、ショップを組み直して表示する。</summary>
    public void Build(Stage3D stage, ShopTimeOfDay time)
    {
        Clear();
        Visible = true;
        var paint = SceneryShader.CreateMaterial(stage.Theme, colorDepth: 1.22f);
        var lit = time != ShopTimeOfDay.Day;
        RestCamp3D.BuildBarrier(this, stage, paint, RestCamp3D.MinS, -1, lit);
        RestCamp3D.BuildBarrier(this, stage, paint, RestCamp3D.MaxS, 1, lit);
        RestCamp3D.BuildBackFence(this, stage, paint, StallS - 2.9f, StallS + 1.6f);
        BuildStall(stage, paint, time);
        BuildKeeper(stage, paint);
        BuildProps(stage, paint, time);
    }

    /// <summary>ショップを片付ける。ほかのステージへ移るときに呼ぶ。</summary>
    public void Clear()
    {
        Visible = false;
        PromptVisible = false;
        _promptShown = 0f;
        (_body, _head, _prompt) = (null, null, null);
        _lamps.Clear();
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || _body is null || _head is null || _prompt is null)
        {
            return;
        }

        _time = Mathf.PosMod(_time + (float)delta, 1000f);

        // 肩がわずかに上下する呼吸と、周期をずらしたフードのゆっくりした揺れ。
        var breath = Mathf.Sin(_time * 1.5f);
        _body.Scale = new Vector3(1f + (breath * 0.006f), 1f + (breath * 0.011f), 1f + (breath * 0.012f));
        _head.Position = ShopKeeperMeshes.Neck + (Vector3.Up * (breath * 0.015f));
        _head.Rotation = new Vector3(0.09f + (Mathf.Sin((_time * 1.5f) - 0.7f) * 0.022f), Mathf.Sin(_time * 0.43f) * 0.1f, Mathf.Sin(_time * 0.61f) * 0.035f);

        for (var i = 0; i < _lamps.Count; i++)
        {
            var (light, energy) = _lamps[i];
            light.LightEnergy = energy * (1f + (0.06f * Mathf.Sin((_time * 6.1f) + (i * 1.7f))) + (0.04f * Mathf.Sin((_time * 13.3f) + (i * 2.9f))));
        }

        _promptShown = Mathf.MoveToward(_promptShown, PromptVisible ? 1f : 0f, (float)delta * 6f);
        RestCamp3D.ShowPrompt(_prompt, $"[{PromptKey}] ショップを開く", _promptShown);
    }

    /// <summary>店員・椅子・敷物。呼吸と揺れのため、体とフードを別の節にする。</summary>
    private void BuildKeeper(Stage3D stage, Material paint)
    {
        var chair = RestCamp3D.Place(this, stage, "Chair", ShopKeeperMeshes.BuildChair(), paint, KeeperS, KeeperLateral, yaw: -20f, scale: 1.12f);
        _body = ViewParts.AddMesh(chair, "KeeperBody", ShopKeeperMeshes.BuildBody(), paint, Vector3.Zero);
        _head = ViewParts.AddMesh(chair, "KeeperHood", ShopKeeperMeshes.BuildHood(), paint, ShopKeeperMeshes.Neck);
        var darkness = ViewParts.AddMesh(_head, "HoodVoid", ShopKeeperMeshes.BuildVoid(), ShopKeeperMeshes.CreateVoidMaterial(), Vector3.Zero);
        darkness.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        // 拡大した椅子の子にすると、文字とピントを合わせる面の大きさがずれるので、直接置く。
        _prompt = RestCamp3D.CreatePrompt(RestCamp3D.GetFrame(stage, KeeperS, KeeperLateral) * new Vector3(0f, 2.58f, 0.2f));
        AddChild(_prompt);

        var rug = new LowPolyMeshBuilder(930) { ValueJitter = 0.05f, Surface = SurfaceKind.Leaf };
        ReadOnlySpan<(float Radius, Color Color)> bands = [(1.25f, new Color("9c3f3c")), (1.1f, Brass), (0.98f, new Color("7c3040"))];
        for (var i = 0; i < bands.Length; i++)
        {
            var (radius, color) = bands[i];
            rug.Loft(20, color, [new(-0.05f, radius, radius * 0.72f), new(0.02f + (i * 0.006f), radius, radius * 0.72f)]);
        }

        RestCamp3D.Place(this, stage, "Rug", rug.Build(), paint, KeeperS - 0.05f, KeeperLateral + 0.25f, yaw: -8f);
    }

    /// <summary>縞模様の布屋根・カウンター・奥の棚と、その上の商品。</summary>
    private void BuildStall(Stage3D stage, Material paint, ShopTimeOfDay time)
    {
        var b = new LowPolyMeshBuilder(920) { ValueJitter = 0.08f, HueJitter = 0.01f, Surface = SurfaceKind.Wood };
        const float frontY = 2.42f;
        const float backY = 2.95f;
        foreach (var x in (ReadOnlySpan<float>)[-StallHalfWidth, StallHalfWidth])
        {
            ShopKeeperMeshes.AddBar(b, new Vector3(x, -0.25f, StallHalfDepth), new Vector3(x, frontY, StallHalfDepth), 0.12f, PostWood);
            ShopKeeperMeshes.AddBar(b, new Vector3(x, -0.25f, -StallHalfDepth), new Vector3(x, backY, -StallHalfDepth), 0.12f, PostWood);
            ShopKeeperMeshes.AddBar(b, new Vector3(x, backY - 0.03f, -StallHalfDepth - 0.1f), new Vector3(x, frontY - 0.1f, StallHalfDepth + 0.35f), 0.08f, DarkWood);
        }

        ShopKeeperMeshes.AddBar(b, new Vector3(-StallHalfWidth - 0.1f, frontY - 0.05f, StallHalfDepth), new Vector3(StallHalfWidth + 0.1f, frontY - 0.05f, StallHalfDepth), 0.09f, DarkWood);

        // カウンター。前板は縦に並べる。
        const float counterZ = StallHalfDepth - 0.1f;
        for (var i = 0; i < 12; i++)
        {
            var x = (i - 5.5f) * 0.305f;
            ShopKeeperMeshes.AddBar(b, new Vector3(x, -0.2f, counterZ), new Vector3(x, CounterHeight - 0.05f, counterZ), 0.29f, i % 3 == 1 ? PlankWood.Darkened(0.12f) : PlankWood);
        }

        foreach (var z in (ReadOnlySpan<float>)[-0.17f, 0.17f])
        {
            ShopKeeperMeshes.AddBar(b, new Vector3(-1.94f, CounterHeight, counterZ + z), new Vector3(1.94f, CounterHeight, counterZ + z), 0.1f, DarkWood.Lightened(0.1f));
        }

        b.GrainAxis = Vector3.Right;
        SceneryMeshes.AddBlock(b, new Vector3(0f, CounterHeight + 0.02f, counterZ), new Vector3(3.95f, 0.07f, 0.62f), PostWood.Lightened(0.08f), 0.02f);

        // 奥の棚。
        foreach (var y in (ReadOnlySpan<float>)[1.3f, 1.85f])
        {
            SceneryMeshes.AddBlock(b, new Vector3(0f, y, -StallHalfDepth + 0.12f), new Vector3(3.8f, 0.06f, 0.34f), DarkWood, 0.015f);
        }

        b.GrainAxis = Vector3.Zero;
        b.Surface = SurfaceKind.Smooth;
        BuildRoof(b, time, frontY, backY);
        BuildGoods(b, counterZ);
        var stall = RestCamp3D.Place(this, stage, "Stall", b.Build(), paint, StallS, StallLateral);

        // 時間帯の色に光る結晶も、商品として並べる。
        var crystals = CrystalShader.CreateMaterial(stage.Theme);
        foreach (var (position, scale, seed) in (ReadOnlySpan<(Vector3, float, int)>)
            [(new(-0.35f, CounterHeight + 0.05f, counterZ), 0.34f, 921), (new(1.3f, 1.33f, -StallHalfDepth + 0.14f), 0.26f, 922)])
        {
            ViewParts.AddMesh(stall, "Crystal", SceneryMeshes.BuildCrystals(seed, stage.Theme.Crystal), crystals, position).Scale = Vector3.One * scale;
        }

        AddLantern(stall, paint, new Vector3(-1.5f, frontY - 0.13f, StallHalfDepth + 0.02f), time, 2.4f);
        AddLantern(stall, paint, new Vector3(1.5f, frontY - 0.13f, StallHalfDepth + 0.02f), time, 2.4f);
        if (time == ShopTimeOfDay.Evening)
        {
            AddSaleBoard(stall, paint, new Vector3(0f, frontY - 0.1f, StallHalfDepth + 0.1f));
        }
    }

    /// <summary>手前へ下る縞の布屋根と、山形に切った前垂れ。色は時間帯で変える。</summary>
    private static void BuildRoof(LowPolyMeshBuilder b, ShopTimeOfDay time, float frontY, float backY)
    {
        const int stripes = 9;
        var (main, sub) = time switch
        {
            ShopTimeOfDay.Evening => (new Color("d8642e"), new Color("f6dca4")),
            ShopTimeOfDay.Night => (new Color("704a92"), new Color("bfa6d2")),
            _ => (new Color("c04a44"), new Color("f4e6c8")),
        };
        var width = (StallHalfWidth + 0.3f) * 2f / stripes;
        for (var i = 0; i < stripes; i++)
        {
            var left = -StallHalfWidth - 0.3f + (i * width);
            var right = left + width;
            var color = i % 2 == 0 ? main : sub;
            Vector3 Point(float x, float t) => new(
                x, Mathf.Lerp(backY + 0.06f, frontY - 0.02f, t) - (Mathf.Sin(t * Mathf.Pi) * 0.07f), Mathf.Lerp(-StallHalfDepth - 0.2f, StallHalfDepth + 0.42f, t));
            for (var step = 0; step < 4; step++)
            {
                var (from, to) = (step / 4f, (step + 1) / 4f);
                b.Quad(Point(left, from), Point(right, from), Point(right, to), Point(left, to), color);
            }

            var (a, c) = (Point(left, 1f), Point(right, 1f));
            var drop = Vector3.Down * 0.2f;
            b.Quad(a, c, c + drop, a + drop, color.Darkened(0.06f));
            b.Triangle(a + drop, c + drop, ((a + c) * 0.5f) + (Vector3.Down * 0.33f), color.Darkened(0.06f));
        }
    }

    /// <summary>棚とカウンターの小物。薬瓶・本・巻物・硬貨。</summary>
    private static void BuildGoods(LowPolyMeshBuilder b, float counterZ)
    {
        Color[] glass = [new("e0524e"), new("4f8fe0"), new("59b873"), new("e8b23e"), new("b064d0")];
        var random = new Random(925);
        for (var i = 0; i < 7; i++)
        {
            AddBottle(b, new Vector3(-1.65f + (i * 0.31f), 1.88f, -StallHalfDepth + 0.13f), glass[i % glass.Length], 0.9f + (random.NextSingle() * 0.35f));
        }

        for (var i = 0; i < 3; i++)
        {
            AddBottle(b, new Vector3(0.95f + (i * 0.24f), CounterHeight + 0.055f, counterZ + (i % 2 * 0.08f)), glass[(i * 2) % glass.Length], 1f + (i % 2 * 0.25f));
        }

        // 棚に立てた本と、寝かせて重ねた本。
        for (var i = 0; i < 9; i++)
        {
            var height = 0.28f + (random.NextSingle() * 0.1f);
            b.Box(new Vector3(-1.66f + (i * 0.1f), 1.33f + (height * 0.5f), -StallHalfDepth + 0.13f), new Vector3(0.085f, height, 0.22f), glass[(i * 3) % glass.Length].Darkened(0.3f), 0.01f);
        }

        for (var i = 0; i < 3; i++)
        {
            b.At(new Vector3(-1.5f, CounterHeight + 0.09f + (i * 0.075f), counterZ), new Vector3(0f, (i * 17f) - 12f, 0f));
            b.Box(Vector3.Zero, new Vector3(0.36f, 0.07f, 0.27f), glass[(i + 1) % glass.Length].Darkened(0.28f), 0.01f);
            b.AtOrigin();
        }

        // 巻いて重ねた巻物。
        var paper = new Color("e9d8b0");
        foreach (var (x, y) in (ReadOnlySpan<(float, float)>)[(0f, 0f), (0.13f, 0f), (0.065f, 0.11f)])
        {
            b.At(new Vector3(0.3f + x, 1.39f + y, -StallHalfDepth + 0.02f), new Vector3(90f, 0f, 0f));
            b.Loft(8, paper, [new(0f, 0.06f, 0.06f), new(0.3f, 0.06f, 0.06f)]);
            b.AtOrigin();
        }

        // 小皿に積んだ硬貨。
        b.Loft(10, DarkWood, [new(CounterHeight + 0.055f, 0.1f, 0.1f, 0.3f, counterZ + 0.05f), new(CounterHeight + 0.09f, 0.17f, 0.17f, 0.3f, counterZ + 0.05f)]);
        for (var i = 0; i < 9; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * 2.4f);
            var radius = 0.035f * Mathf.Sqrt(i);
            b.Ellipsoid(new Vector3(0.3f + (cos * radius), CounterHeight + 0.13f - (radius * 0.35f), counterZ + 0.05f + (sin * radius)), new Vector3(0.045f, 0.018f, 0.045f), Brass, 8, 3);
        }
    }

    private static void AddBottle(LowPolyMeshBuilder b, Vector3 position, Color color, float scale)
    {
        b.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), position);
        b.Loft(
            8, color,
            [new(0f, 0.065f, 0.065f), new(0.03f, 0.09f, 0.09f), new(0.13f, 0.085f, 0.085f), new(0.19f, 0.035f, 0.035f, Color: color.Lightened(0.35f)), new(0.25f, 0.035f, 0.035f, Color: PlankWood), new(0.285f, 0.028f, 0.028f)]);
        b.AtOrigin();
    }

    /// <summary>セールの札。屋根の前から鎖で吊るす。</summary>
    private static void AddSaleBoard(Node3D stall, Material paint, Vector3 top)
    {
        var b = new LowPolyMeshBuilder(926) { ValueJitter = 0.05f, Surface = SurfaceKind.Wood };
        foreach (var x in (ReadOnlySpan<float>)[-0.7f, 0.7f])
        {
            ShopKeeperMeshes.AddBar(b, new Vector3(x, 0f, 0f), new Vector3(x, -0.36f, 0f), 0.03f, Iron);
        }

        b.GrainAxis = Vector3.Right;
        SceneryMeshes.AddBlock(b, new Vector3(0f, -0.56f, 0f), new Vector3(1.86f, 0.46f, 0.07f), DarkWood, 0.03f);
        SceneryMeshes.AddBlock(b, new Vector3(0f, -0.56f, 0.02f), new Vector3(1.74f, 0.36f, 0.06f), new Color("a83226"), 0.02f);
        var board = ViewParts.AddMesh(stall, "SaleBoard", b.Build(), paint, top);
        board.AddChild(new Label3D
        {
            Name = "SaleText",
            Text = $"SALE {100 - ShopCatalog.GetPricePercent(ShopTimeOfDay.Evening)}% OFF",
            Position = new Vector3(0f, -0.56f, 0.06f),
            FontSize = 64,
            OutlineSize = 14,
            PixelSize = 0.0041f,
            Modulate = new Color("ffe9a0"),
            OutlineModulate = new Color("4a1208"),
            Shaded = true,
            AlphaCut = Label3D.AlphaCutMode.OpaquePrepass,
        });
    }

    /// <summary>看板の柱・樽・木箱・麻袋。</summary>
    private void BuildProps(Stage3D stage, Material paint, ShopTimeOfDay time)
    {
        // 硬貨を描いた看板と、ランタンを吊るした柱。
        var sign = new LowPolyMeshBuilder(931) { ValueJitter = 0.08f, Surface = SurfaceKind.Wood };
        ShopKeeperMeshes.AddBar(sign, new Vector3(0f, -0.3f, 0f), new Vector3(0f, 2.75f, 0f), 0.13f, PostWood);
        ShopKeeperMeshes.AddBar(sign, new Vector3(-0.75f, 2.55f, 0f), new Vector3(0.75f, 2.55f, 0f), 0.09f, DarkWood);
        foreach (var x in (ReadOnlySpan<float>)[0.24f, 0.62f])
        {
            ShopKeeperMeshes.AddBar(sign, new Vector3(x, 2.52f, 0f), new Vector3(x, 2.3f, 0f), 0.025f, Iron);
        }

        sign.GrainAxis = Vector3.Right;
        SceneryMeshes.AddBlock(sign, new Vector3(0.43f, 2.05f, 0f), new Vector3(0.66f, 0.54f, 0.07f), PlankWood, 0.03f);
        sign.GrainAxis = Vector3.Zero;
        sign.Surface = SurfaceKind.Smooth;
        sign.At(new Vector3(0.43f, 2.05f, 0.03f), new Vector3(90f, 0f, 0f));
        sign.Loft(16, Brass, [new(0f, 0.19f, 0.19f), new(0.03f, 0.19f, 0.19f), new(0.045f, 0.165f, 0.165f)]);
        sign.AtOrigin();
        sign.At(new Vector3(0.43f, 2.05f, 0.08f), new Vector3(0f, 0f, 45f));
        sign.Box(Vector3.Zero, new Vector3(0.13f, 0.13f, 0.02f), Brass.Darkened(0.4f), 0.005f);
        sign.AtOrigin();
        var post = RestCamp3D.Place(this, stage, "SignPost", sign.Build(), paint, KeeperS + 2.1f, KeeperLateral - 0.5f, yaw: -6f);
        AddLantern(post, paint, new Vector3(-0.62f, 2.5f, 0f), time, 3f);

        foreach (var (s, lateral, yaw, seed) in (ReadOnlySpan<(float, float, float, int)>)[(24.55f, -2.9f, 12f, 932), (34f, -3.1f, -14f, 933)])
        {
            var b = new LowPolyMeshBuilder(seed) { ValueJitter = 0.09f, Surface = SurfaceKind.Wood };
            AddCrate(b, new Vector3(-0.35f, 0.36f, 0f), 0.8f);
            AddCrate(b, new Vector3(-0.28f, 1.02f, -0.04f), 0.56f);
            AddBarrel(b, new Vector3(0.5f, -0.06f, 0.1f));
            b.Surface = SurfaceKind.Leaf;
            var sack = new Color("cdb07c");
            b.Loft(9, sack, [new(-0.04f, 0.24f, 0.22f, 0.05f, 0.62f), new(0.14f, 0.3f, 0.27f, 0.05f, 0.62f), new(0.36f, 0.22f, 0.2f, 0.05f, 0.6f), new(0.45f, 0.07f, 0.07f, 0.05f, 0.58f, Brass), new(0.54f, 0.13f, 0.12f, 0.05f, 0.58f)]);
            RestCamp3D.Place(this, stage, "Cargo", b.Build(), paint, s, lateral, yaw: yaw);
        }
    }

    private static void AddCrate(LowPolyMeshBuilder b, Vector3 center, float size)
    {
        b.GrainAxis = Vector3.Right;
        SceneryMeshes.AddBlock(b, center, Vector3.One * (size * 0.93f), PlankWood, 0.02f);
        b.GrainAxis = Vector3.Zero;
        var half = size * 0.5f;
        foreach (var x in (ReadOnlySpan<float>)[-half, half])
        {
            ShopKeeperMeshes.AddBar(b, center + new Vector3(x, -half, half - 0.02f), center + new Vector3(x, half, half - 0.02f), 0.08f, DarkWood);
            ShopKeeperMeshes.AddBar(b, center + new Vector3(-half, x, half - 0.02f), center + new Vector3(half, x, half - 0.02f), 0.08f, DarkWood);
        }

        ShopKeeperMeshes.AddBar(b, center + new Vector3(-half, -half, half - 0.02f), center + new Vector3(half, half, half - 0.02f), 0.06f, DarkWood);
    }

    private static void AddBarrel(LowPolyMeshBuilder b, Vector3 position)
    {
        b.Transform = new Transform3D(Basis.Identity, position);
        b.Loft(
            12, PostWood,
            [
                new(0f, 0.29f, 0.29f), new(0.14f, 0.335f, 0.335f, Color: Iron), new(0.21f, 0.35f, 0.35f), new(0.45f, 0.365f, 0.365f),
                new(0.69f, 0.35f, 0.35f, Color: Iron), new(0.76f, 0.335f, 0.335f), new(0.9f, 0.29f, 0.29f),
            ]);
        b.AtOrigin();
    }

    /// <summary>吊り下げたランタン。昼は火を灯さず、夕方と夜は暖かく光らせる。</summary>
    /// <param name="hook">吊るす位置。</param>
    /// <param name="energy">夜の明るさ。</param>
    private void AddLantern(Node3D parent, Material paint, Vector3 hook, ShopTimeOfDay time, float energy)
    {
        var b = new LowPolyMeshBuilder(940) { ValueJitter = 0.05f, Surface = SurfaceKind.Smooth };
        b.Loft(5, Iron, [new(-0.17f, 0.012f, 0.012f), new(0f, 0.012f, 0.012f)]);
        b.Loft(6, Iron, [new(-0.27f, 0.13f, 0.13f), new(-0.21f, 0.09f, 0.09f), new(-0.15f, 0.025f, 0.025f)]);
        b.Loft(6, Iron, [new(-0.56f, 0.09f, 0.09f), new(-0.52f, 0.115f, 0.115f), new(-0.5f, 0.1f, 0.1f)]);
        for (var i = 0; i < 6; i++)
        {
            var (sin, cos) = Mathf.SinCos(i * Mathf.Tau / 6f);
            b.Box(new Vector3(sin * 0.1f, -0.385f, cos * 0.1f), new Vector3(0.016f, 0.25f, 0.016f), Iron);
        }

        var lantern = ViewParts.AddMesh(parent, "Lantern", b.Build(), paint, hook);
        if (time == ShopTimeOfDay.Day)
        {
            return;
        }

        RestCamp3D.AddFlame(lantern, new Vector3(0f, -0.49f, 0f), new Vector3(0.062f, 0.19f, 0.062f), new Color("ff8a2a"), new Color("ffe09a"), 2.2f, _lamps.Count * 2.1f);
        var light = new OmniLight3D
        {
            Name = "LanternLight",
            Position = new Vector3(0f, -0.4f, 0.35f),
            LightColor = LampColor,
            LightSpecular = 0.15f,
            OmniRange = 6f,
            OmniAttenuation = 1.1f,
            ShadowEnabled = false,
        };
        lantern.AddChild(light);
        _lamps.Add((light, time == ShopTimeOfDay.Evening ? energy * 0.6f : energy));
    }
}
