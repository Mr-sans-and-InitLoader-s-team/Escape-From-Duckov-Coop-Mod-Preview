using System.IO;

namespace EscapeFromDuckovCoopMod;

[Rpc(Op.AI_SPAWNER_TRIGGER_REQUEST, DeliveryMethod.ReliableOrdered, RpcDirection.ClientToServer)]
public struct AISpawnerTriggerRequestRpc : IRpcMessage
{
    public int SpawnerGuid;
    public Vector3 Position;
    public string SceneId;
    public byte TargetKind;
    public string ComponentPath;
    public byte Flags;
    public Vector3 TriggerPosition;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(SpawnerGuid);
        writer.PutVector3(Position);
        writer.Put(SceneId ?? string.Empty);
        writer.Put(TargetKind);
        writer.Put(ComponentPath ?? string.Empty);
        writer.Put(Flags);
        if ((Flags & 2) != 0)
            writer.PutVector3(TriggerPosition);
    }

    public void Deserialize(NetPacketReader reader)
    {
        SpawnerGuid = reader.GetInt();
        Position = reader.GetVector3();
        SceneId = reader.GetString();
        TargetKind = reader.GetByte();
        ComponentPath = reader.GetString();
        Flags = reader.AvailableBytes >= 1 ? reader.GetByte() : (byte)0;
        TriggerPosition = Vector3.zero;
        if ((Flags & 2) != 0)
        {
            if (reader.AvailableBytes < 12)
                throw new EndOfStreamException("Truncated AI spawner activation trigger position.");
            TriggerPosition = reader.GetVector3();
        }
    }
}
