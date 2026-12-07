using System.IO;
using LiteNetLib;
using LiteNetLib.Utils;

namespace EscapeFromDuckovCoopMod;

[Rpc(Op.AI_SPAWN, DeliveryMethod.ReliableOrdered, RpcDirection.ServerToClient)]
public struct AISpawnRpc : IRpcMessage
{
    public AISnapshotEntry Entry;

    public void Serialize(NetDataWriter writer)
    {
        Entry.Serialize(writer);
        Entry.WriteBuffLayers(writer);
        Entry.WriteAnimation(writer);
    }

    public void Deserialize(NetPacketReader reader)
    {
        Entry.Deserialize(reader);
        Entry.ReadBuffLayers(reader);
        if (reader.AvailableBytes != 40)
            throw new EndOfStreamException("Invalid AI spawn animation trailer length.");
        Entry.ReadAnimation(reader);
    }
}
