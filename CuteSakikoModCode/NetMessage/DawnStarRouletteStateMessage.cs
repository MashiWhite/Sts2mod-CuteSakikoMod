using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace CuteSakikoMod.CuteSakikoModCode.NetMessage;

/// <summary>房主 → 全体客户端的黎明之星轮盘权威快照。</summary>
public sealed class DawnStarRouletteStateMessage : INetMessage
{
    public string Payload { get; set; } = string.Empty;

    public NetTransferMode Mode => NetTransferMode.Reliable;

    public LogLevel LogLevel => LogLevel.Info;

    public bool ShouldBuffer => false;

    public bool ShouldBroadcast => true;

    public void Serialize(PacketWriter writer) => writer.WriteString(Payload ?? string.Empty);

    public void Deserialize(PacketReader reader) => Payload = reader.ReadString();
}
