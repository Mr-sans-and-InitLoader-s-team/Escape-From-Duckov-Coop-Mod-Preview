namespace EscapeFromDuckovCoopMod;

[Rpc(Op.BUNKER_VISIBILITY, DeliveryMethod.ReliableOrdered, RpcDirection.ServerToClient)]
public struct BunkerVisibilityRpc : IRpcMessage
{
    public bool Hidden;

    public void Serialize(NetDataWriter writer) => writer.Put(Hidden);
    public void Deserialize(NetPacketReader reader) => Hidden = reader.GetBool();
}
