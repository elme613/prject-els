namespace Els.Sim;

/// <summary>対戦の構成（不変）。ステージと、各プレイヤーの性能・陣営を持つ。</summary>
public sealed class PvpRules
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 4;

    /// <summary>開始の合図のティック数。</summary>
    public const int CountdownTicks = 90;

    private readonly FighterSpec[] _specs;
    private readonly byte[] _teams;

    /// <param name="map">対戦するステージ。一部だけを使うなら <see cref="LineMap.WithBounds"/> で狭めて渡す。</param>
    /// <param name="playerSpecs">各プレイヤーの性能。長さがそのまま人数になる。</param>
    /// <param name="teams">各プレイヤーの陣営。省略すると全員が敵同士になる。</param>
    public PvpRules(LineMap map, ReadOnlySpan<FighterSpec> playerSpecs, ReadOnlySpan<byte> teams = default)
    {
        if (playerSpecs.Length is < MinPlayers or > MaxPlayers)
        {
            throw new ArgumentException($"プレイヤーは {MinPlayers}〜{MaxPlayers} 人である必要があります: {playerSpecs.Length}", nameof(playerSpecs));
        }

        Map = map;
        _specs = new FighterSpec[playerSpecs.Length];
        _teams = new byte[playerSpecs.Length];
        for (var i = 0; i < _specs.Length; i++)
        {
            // 倒れた人は、決着するまで起き上がらない。
            _specs[i] = playerSpecs[i] with { VanishesOnDefeat = true };
            _teams[i] = (byte)i;
        }

        if (teams.IsEmpty)
        {
            return;
        }

        if (teams.Length != playerSpecs.Length || !teams.ContainsAnyExcept(teams[0]))
        {
            throw new ArgumentException("陣営は人数分必要で、2つ以上に分かれている必要があります。", nameof(teams));
        }

        teams.CopyTo(_teams);
    }

    public LineMap Map { get; }

    public int PlayerCount => _specs.Length;

    /// <summary>各プレイヤーの性能。</summary>
    public ReadOnlySpan<FighterSpec> Specs => _specs;

    /// <summary>各プレイヤーの陣営。</summary>
    public ReadOnlySpan<byte> Teams => _teams;

    /// <summary>開始位置。番号順に左から、ステージの中央を軸に左右対称で等間隔に並ぶ。</summary>
    public float GetSpawnS(int playerIndex)
    {
        var center = (Map.MinS + Map.MaxS) * 0.5f;
        var spacing = (Map.MaxS - Map.MinS) / (PlayerCount + 1);
        return center + (GetSpawnSlot(playerIndex) * spacing);
    }

    /// <summary>開始時の向き。ステージの中央を向く。</summary>
    public int GetSpawnFacing(int playerIndex) => GetSpawnSlot(playerIndex) > 0f ? -1 : 1;

    /// <summary>中央から何人分ずれるか。左が負。</summary>
    private float GetSpawnSlot(int playerIndex) => playerIndex - ((PlayerCount - 1) * 0.5f);
}
