namespace EscapeFromDuckovCoopMod;

internal enum RescueAction : byte
{
    Join, Welcome, Snapshot, Fall, GiveUp, Begin, Cancel, Finish, Drag, Release, Kit, FullKit, Leave, FinishBody
}

internal enum RescuePhase : byte { Standing, Down, Body, Dead }

[Rpc(Op.RESCUE, DeliveryMethod.ReliableOrdered, RpcDirection.Bidirectional)]
internal struct RescueRpc : IRpcMessage
{
    internal RescueAction Action;
    internal int Round, Life;
    internal string Target, ReconnectKey;
    internal RescuePhase Phase;
    internal byte Loss;
    internal float Remaining;
    internal string Helper;
    internal bool Dragging;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put((byte)Action);
        writer.Put(Round);
        writer.Put(Life);
        writer.Put(Target ?? "");
        if (Action == RescueAction.Join) writer.Put(ReconnectKey ?? "");
        if (Action != RescueAction.Snapshot) return;
        writer.Put((byte)Phase);
        writer.Put(Loss);
        writer.Put(Remaining);
        writer.Put(Helper ?? "");
        writer.Put(Dragging);
    }

    public void Deserialize(NetPacketReader reader)
    {
        Action = (RescueAction)reader.GetByte();
        Round = reader.GetInt();
        Life = reader.GetInt();
        Target = reader.GetString();
        if (Action == RescueAction.Join) ReconnectKey = reader.GetString();
        if (Action != RescueAction.Snapshot) return;
        Phase = (RescuePhase)reader.GetByte();
        Loss = reader.GetByte();
        Remaining = reader.GetFloat();
        Helper = reader.GetString();
        Dragging = reader.GetBool();
    }
}
