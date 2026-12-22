namespace EscapeFromDuckovCoopMod;

[Rpc(Op.HOME_VISIT, DeliveryMethod.ReliableOrdered, RpcDirection.Bidirectional)]
public struct HomeVisitRpc : IRpcMessage
{
    public byte Kind;
    public int RequestId;
    public string SourcePid;
    public string SourceName;
    public string TargetPid;
    public byte[] Data;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(Kind);
        writer.Put(RequestId);
        writer.Put(SourcePid ?? string.Empty);
        writer.Put(SourceName ?? string.Empty);
        writer.Put(TargetPid ?? string.Empty);
        CorpsePayload.Write(writer, Data);
    }

    public void Deserialize(NetPacketReader reader)
    {
        Kind = reader.GetByte();
        RequestId = reader.GetInt();
        SourcePid = reader.GetString();
        SourceName = reader.GetString();
        TargetPid = reader.GetString();
        Data = CorpsePayload.Read(reader);
    }
}
