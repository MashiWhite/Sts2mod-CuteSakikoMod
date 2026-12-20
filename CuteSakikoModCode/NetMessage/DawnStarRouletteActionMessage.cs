using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace CuteSakikoMod.CuteSakikoModCode.NetMessage;

/// <summary>客户端 → 房主的黎明之星轮盘操作请求（仅房主处理，不再广播）。</summary>
public sealed class DawnStarRouletteActionMessage : INetMessage
{
    public string Payload { get; set; } = string.Empty;

    public NetTransferMode Mode => NetTransferMode.Reliable;

    public LogLevel LogLevel => LogLevel.Info;

    public bool ShouldBuffer => false;

    public bool ShouldBroadcast => false;

    public void Serialize(PacketWriter writer) => writer.WriteString(Payload ?? string.Empty);

    public void Deserialize(PacketReader reader) => Payload = reader.ReadString();
}
