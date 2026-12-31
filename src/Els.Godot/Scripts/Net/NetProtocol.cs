using System;
using System.Buffers.Binary;
using System.Text;
using Els.Game.Character;
using Els.Sim;
using Godot;

namespace Els.Game.Net;

/// <summary>パケットの種類。先頭の1バイトに入る。</summary>
public enum NetMessageType : byte
{
    /// <summary>クライアント→ホスト。接続直後の挨拶。</summary>
    Hello = 1,

    /// <summary>ホスト→クライアント。ロビー全体の状態。</summary>
    LobbyState = 2,

    /// <summary>クライアント→ホスト。自分の設定の変更。</summary>
    PlayerUpdate = 3,

    /// <summary>ホスト→クライアント。試合の開始。</summary>
    StartMatch = 4,

    /// <summary>双方向。試合中の入力。</summary>
    InputBundle = 5,

    /// <summary>ホスト→クライアント。ロビーへの復帰。</summary>
    ReturnToLobby = 6,
}

/// <summary>ロビーの1枠。空き枠は既定値になる。</summary>
public readonly record struct LobbySlot(
    bool Occupied, int PeerId, string Name, WeaponKind Weapon, ChibiAppearance Appearance, SkillLoadout Loadout, bool Ready)
{
    public static readonly LobbySlot Empty = new(false, 0, "", default, ChibiPresets.Default, SkillLoadout.Default, false);
}

/// <summary>試合に参加する1人分の構成。並びがプレイヤー番号になる。</summary>
public readonly record struct MatchPlayer(WeaponKind Weapon, ChibiAppearance Appearance, SkillLoadout Loadout, string Name);

public sealed record HelloMessage(string Name, WeaponKind Weapon, ChibiAppearance Appearance, SkillLoadout Loadout);

public sealed record LobbyStateMessage(MatchMode Mode, int InputDelay, int YourSlot, LobbySlot[] Slots);

public sealed record PlayerUpdateMessage(WeaponKind Weapon, ChibiAppearance Appearance, SkillLoadout Loadout, bool Ready);

/// <param name="MatchId">試合ごとに変わる番号。前の試合の入力が遅れて届いたとき、捨てるために使う。</param>
public sealed record StartMatchMessage(byte MatchId, MatchMode Mode, int InputDelay, MatchPlayer[] Players);

/// <summary>連続したフレームの入力。<see cref="Inputs"/> は古い順で、最後が <see cref="LatestFrame"/> の入力。</summary>
public readonly ref struct InputBundle
{
    public byte MatchId { get; init; }

    public int PlayerIndex { get; init; }

    public int LatestFrame { get; init; }

    public ReadOnlySpan<InputFrame> Inputs { get; init; }

    /// <summary>同期の確認に使う、送り主の確定済みフレーム。なければ null。</summary>
    public FrameChecksum? Checksum { get; init; }

    public int FirstFrame => LatestFrame - Inputs.Length + 1;
}

/// <summary>確定したフレームの開始時点の状態のチェックサム。</summary>
public readonly record struct FrameChecksum(int Frame, uint Value);

/// <summary>
/// パケットの読み書き（リトルエンディアン）。読む側は相手を信用せず、長さや値が不正なら false を返す。
/// </summary>
public static class NetProtocol
{
    public const int MaxPlayers = 4;

    /// <summary>1つの <see cref="NetMessageType.InputBundle"/> に入る入力の数。</summary>
    public const int MaxBundleInputs = 8;

    public const int MaxInputDelay = 10;

    /// <summary>名前の最大の長さ（UTF-8のバイト数）。</summary>
    public const int MaxNameBytes = 48;

    /// <summary>どのパケットも収まる大きさ。</summary>
    public const int MaxPacketSize = 512;

    public static bool TryReadType(ReadOnlySpan<byte> packet, out NetMessageType type)
    {
        type = packet.IsEmpty ? default : (NetMessageType)packet[0];
        return Enum.IsDefined(type);
    }

    /// <summary>制御文字を除き、<see cref="MaxNameBytes"/> に収まるよう文字の境目で切り詰める。</summary>
    public static string SanitizeName(string name)
    {
        var result = new StringBuilder();
        var bytes = 0;
        foreach (var rune in name.Trim().EnumerateRunes())
        {
            if (Rune.IsControl(rune))
            {
                continue;
            }

            bytes += rune.Utf8SequenceLength;
            if (bytes > MaxNameBytes)
            {
                break;
            }

            result.Append(rune.ToString());
        }

        return result.ToString();
    }

    // --- 書き込み。戻り値は書いたバイト数 ---
    public static int Write(Span<byte> destination, HelloMessage message)
    {
        var writer = new PacketWriter(destination, NetMessageType.Hello);
        writer.WriteString(message.Name);
        writer.WriteByte((byte)message.Weapon);
        writer.WriteAppearance(message.Appearance);
        writer.WriteLoadout(message.Loadout);
        return writer.Length;
    }

    public static int Write(Span<byte> destination, LobbyStateMessage message)
    {
        var writer = new PacketWriter(destination, NetMessageType.LobbyState);
        writer.WriteByte((byte)message.Mode);
        writer.WriteByte((byte)message.InputDelay);
        writer.WriteByte((byte)message.YourSlot);
        foreach (var slot in message.Slots)
        {
            writer.WriteBool(slot.Occupied);
            if (!slot.Occupied)
            {
                continue;
            }

            writer.WriteInt32(slot.PeerId);
            writer.WriteString(slot.Name);
            writer.WriteByte((byte)slot.Weapon);
            writer.WriteAppearance(slot.Appearance);
            writer.WriteLoadout(slot.Loadout);
            writer.WriteBool(slot.Ready);
        }

        return writer.Length;
    }

    public static int Write(Span<byte> destination, PlayerUpdateMessage message)
    {
        var writer = new PacketWriter(destination, NetMessageType.PlayerUpdate);
        writer.WriteByte((byte)message.Weapon);
        writer.WriteAppearance(message.Appearance);
        writer.WriteLoadout(message.Loadout);
        writer.WriteBool(message.Ready);
        return writer.Length;
    }

    public static int Write(Span<byte> destination, StartMatchMessage message)
    {
        var writer = new PacketWriter(destination, NetMessageType.StartMatch);
        writer.WriteByte(message.MatchId);
        writer.WriteByte((byte)message.Mode);
        writer.WriteByte((byte)message.InputDelay);
        writer.WriteByte((byte)message.Players.Length);
        foreach (var player in message.Players)
        {
            writer.WriteByte((byte)player.Weapon);
            writer.WriteAppearance(player.Appearance);
            writer.WriteLoadout(player.Loadout);
            writer.WriteString(player.Name);
        }

        return writer.Length;
    }

    public static int Write(Span<byte> destination, in InputBundle bundle)
    {
        var writer = new PacketWriter(destination, NetMessageType.InputBundle);
        writer.WriteByte(bundle.MatchId);
        writer.WriteByte((byte)bundle.PlayerIndex);
        writer.WriteInt32(bundle.LatestFrame);
        writer.WriteByte((byte)bundle.Inputs.Length);
        foreach (var input in bundle.Inputs)
        {
            writer.WriteUInt32((uint)input.Buttons);
        }

        writer.WriteBool(bundle.Checksum.HasValue);
        if (bundle.Checksum is { } checksum)
        {
            writer.WriteInt32(checksum.Frame);
            writer.WriteUInt32(checksum.Value);
        }

        return writer.Length;
    }

    public static int WriteReturnToLobby(Span<byte> destination) => new PacketWriter(destination, NetMessageType.ReturnToLobby).Length;

    // --- 読み込み ---
    public static bool TryRead(ReadOnlySpan<byte> packet, out HelloMessage message)
    {
        var reader = new PacketReader(packet, NetMessageType.Hello);
        message = new HelloMessage(reader.ReadString(), reader.ReadWeapon(), reader.ReadAppearance(), reader.ReadLoadout());
        return reader.IsComplete;
    }

    public static bool TryRead(ReadOnlySpan<byte> packet, out LobbyStateMessage message)
    {
        var reader = new PacketReader(packet, NetMessageType.LobbyState);
        var mode = reader.ReadMode();
        var inputDelay = reader.ReadByte(MaxInputDelay);
        var yourSlot = reader.ReadByte(MaxPlayers - 1);
        var slots = new LobbySlot[MaxPlayers];
        for (var i = 0; i < slots.Length; i++)
        {
            slots[i] = reader.ReadBool()
                ? new LobbySlot(true, reader.ReadInt32(), reader.ReadString(), reader.ReadWeapon(), reader.ReadAppearance(), reader.ReadLoadout(), reader.ReadBool())
                : LobbySlot.Empty;
        }

        message = new LobbyStateMessage(mode, inputDelay, yourSlot, slots);
        return reader.IsComplete;
    }

    public static bool TryRead(ReadOnlySpan<byte> packet, out PlayerUpdateMessage message)
    {
        var reader = new PacketReader(packet, NetMessageType.PlayerUpdate);
        message = new PlayerUpdateMessage(reader.ReadWeapon(), reader.ReadAppearance(), reader.ReadLoadout(), reader.ReadBool());
        return reader.IsComplete;
    }

    public static bool TryRead(ReadOnlySpan<byte> packet, out StartMatchMessage message)
    {
        var reader = new PacketReader(packet, NetMessageType.StartMatch);
        var matchId = reader.ReadByte();
        var mode = reader.ReadMode();
        var inputDelay = reader.ReadByte(MaxInputDelay);
        var players = new MatchPlayer[reader.ReadByte(MaxPlayers)];
        for (var i = 0; i < players.Length; i++)
        {
            players[i] = new MatchPlayer(reader.ReadWeapon(), reader.ReadAppearance(), reader.ReadLoadout(), reader.ReadString());
        }

        message = new StartMatchMessage(matchId, mode, inputDelay, players);
        return reader.IsComplete && players.Length > 0;
    }

    /// <param name="packet">受け取ったパケット。</param>
    /// <param name="inputs">入力の置き場所。<see cref="MaxBundleInputs"/> 以上必要で、<paramref name="bundle"/> から参照される。</param>
    /// <param name="bundle">読んだ内容。</param>
    public static bool TryRead(ReadOnlySpan<byte> packet, Span<InputFrame> inputs, out InputBundle bundle)
    {
        var reader = new PacketReader(packet, NetMessageType.InputBundle);
        var matchId = reader.ReadByte();
        var playerIndex = reader.ReadByte(MaxPlayers - 1);
        var latestFrame = reader.ReadInt32();
        var count = reader.ReadByte(MaxBundleInputs);
        for (var i = 0; i < count; i++)
        {
            inputs[i] = new InputFrame((InputButtons)reader.ReadUInt32());
        }

        FrameChecksum? checksum = reader.ReadBool() ? new FrameChecksum(reader.ReadInt32(), reader.ReadUInt32()) : null;
        bundle = new InputBundle
        {
            MatchId = matchId,
            PlayerIndex = playerIndex,
            LatestFrame = latestFrame,
            Inputs = inputs[..count],
            Checksum = checksum,
        };
        return reader.IsComplete && count > 0 && latestFrame >= count - 1;
    }

    private ref struct PacketWriter
    {
        private readonly Span<byte> _buffer;

        public PacketWriter(Span<byte> buffer, NetMessageType type)
        {
            _buffer = buffer;
            WriteByte((byte)type);
        }

        public int Length { get; private set; }

        public void WriteByte(byte value) => _buffer[Length++] = value;

        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        public void WriteLoadout(SkillLoadout loadout)
        {
            WriteByte((byte)(loadout.Packed & 0xFF));
            WriteByte((byte)((loadout.Packed >> 8) & 0xFF));
        }

        /// <summary>着せ替えの全項目を35バイトで書く。並びは <see cref="PacketReader.ReadAppearance"/> と揃える。</summary>
        public void WriteAppearance(ChibiAppearance look)
        {
            WriteByte((byte)look.Hat);
            WriteByte((byte)look.Hair);
            WriteByte((byte)look.Outfit);
            WriteByte((byte)look.Glove);

            // 武器スキンは顔の上位4ビットに入れ、パケットの長さを変えない。スキンを知らない相手は、顔を既定のものに直して読む。
            WriteByte((byte)((int)look.Face | ((int)look.WeaponSkin << 4)));
            WriteColor(look.SkinColor);
            WriteColor(look.HairColor);
            WriteColor(look.HatColor);
            WriteColor(look.HatAccentColor);
            WriteColor(look.TopColor);
            WriteColor(look.BottomColor);
            WriteColor(look.ShoeColor);
            WriteColor(look.ShoeAccentColor);
            WriteColor(look.LaceColor);
            WriteColor(look.GloveColor);
        }

        /// <summary>RGBを1バイトずつ書く。着せ替えの色は不透明なので、アルファは送らない。</summary>
        private void WriteColor(Color color)
        {
            WriteByte((byte)Math.Clamp(color.R8, 0, byte.MaxValue));
            WriteByte((byte)Math.Clamp(color.G8, 0, byte.MaxValue));
            WriteByte((byte)Math.Clamp(color.B8, 0, byte.MaxValue));
        }

        public void WriteInt32(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(_buffer[Length..], value);
            Length += sizeof(int);
        }

        public void WriteUInt32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer[Length..], value);
            Length += sizeof(uint);
        }

        /// <summary>長さ（1バイト）に続けてUTF-8で書く。</summary>
        public void WriteString(string value)
        {
            var written = Encoding.UTF8.GetBytes(SanitizeName(value), _buffer[(Length + 1)..]);
            WriteByte((byte)written);
            Length += written;
        }
    }

    /// <summary>範囲外を読むか不正な値があれば、以後は 0 を返し続け、<see cref="IsComplete"/> が false になる。</summary>
    private ref struct PacketReader
    {
        private ReadOnlySpan<byte> _rest;
        private bool _failed;

        public PacketReader(ReadOnlySpan<byte> packet, NetMessageType type)
        {
            _rest = packet;
            Require(ReadByte() == (byte)type);
        }

        /// <summary>すべて正しく、余りなく読めたか。</summary>
        public readonly bool IsComplete => !_failed && _rest.IsEmpty;

        public byte ReadByte(int max = byte.MaxValue)
        {
            var bytes = Take(sizeof(byte));
            return !bytes.IsEmpty && Require(bytes[0] <= max) ? bytes[0] : (byte)0;
        }

        public bool ReadBool() => ReadByte(max: 1) != 0;

        public int ReadInt32() => (int)ReadUInt32();

        public uint ReadUInt32()
        {
            var bytes = Take(sizeof(uint));
            return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        }

        public string ReadString() => SanitizeName(Encoding.UTF8.GetString(Take(ReadByte(MaxNameBytes))));

        public WeaponKind ReadWeapon()
        {
            var weapon = (WeaponKind)ReadByte();
            return Require(Enum.IsDefined(weapon)) ? weapon : default;
        }

        public MatchMode ReadMode()
        {
            var mode = (MatchMode)ReadByte();
            return Require(Enum.IsDefined(mode)) ? mode : default;
        }

        /// <summary>着せ替えの全項目。並びは <see cref="PacketWriter.WriteAppearance"/> と揃える。</summary>
        public ChibiAppearance ReadAppearance()
        {
            var (hat, hair, outfit, glove) = (ReadStyle<HatStyle>(), ReadStyle<HairStyle>(), ReadStyle<OutfitStyle>(), ReadStyle<GloveStyle>());
            var faceAndSkin = ReadByte();
            return new ChibiAppearance
            {
                Hat = hat,
                Hair = hair,
                Outfit = outfit,
                Glove = glove,
                Face = ToStyle<FaceStyle>(faceAndSkin & 0x0F),
                WeaponSkin = ToStyle<WeaponSkin>(faceAndSkin >> 4),

                // 初期化子は書いた順に評価される。
                SkinColor = ReadColor(),
                HairColor = ReadColor(),
                HatColor = ReadColor(),
                HatAccentColor = ReadColor(),
                TopColor = ReadColor(),
                BottomColor = ReadColor(),
                ShoeColor = ReadColor(),
                ShoeAccentColor = ReadColor(),
                LaceColor = ReadColor(),
                GloveColor = ReadColor(),
            };
        }

        /// <summary>パーツの種類（0からの連番）。見た目だけのことで参加を断らないよう、知らない種類は先頭のものに直す。</summary>
        private T ReadStyle<T>()
            where T : struct, Enum => ToStyle<T>(ReadByte());

        private static T ToStyle<T>(int index)
            where T : struct, Enum
        {
            var styles = Enum.GetValues<T>();
            return index < styles.Length ? styles[index] : default;
        }

        private Color ReadColor() => Color.Color8(ReadByte(), ReadByte(), ReadByte());

        /// <summary>スキル配置。不正な配置は初期配置に直す。</summary>
        public SkillLoadout ReadLoadout() => SkillLoadout.FromPacked(ReadByte() | (ReadByte() << 8));

        private bool Require(bool condition)
        {
            _failed |= !condition;
            return condition;
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (_failed || !Require(count <= _rest.Length))
            {
                return default;
            }

            var taken = _rest[..count];
            _rest = _rest[count..];
            return taken;
        }
    }
}
