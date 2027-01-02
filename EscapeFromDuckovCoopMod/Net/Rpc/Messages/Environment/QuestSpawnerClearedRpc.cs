namespace EscapeFromDuckovCoopMod;

[Rpc(Op.QUEST_SPAWNER_CLEARED, DeliveryMethod.ReliableOrdered, RpcDirection.ServerToClient)]
public struct QuestSpawnerClearedRpc : IRpcMessage
{
    public string SceneId;
    public int SpawnerGuid;
    public string EventKey;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(SceneId);
        writer.Put(SpawnerGuid);
        writer.Put(EventKey);
    }

    public void Deserialize(NetPacketReader reader)
    {
        SceneId = reader.GetString();
        SpawnerGuid = reader.GetInt();
        EventKey = reader.GetString();
    }
}
