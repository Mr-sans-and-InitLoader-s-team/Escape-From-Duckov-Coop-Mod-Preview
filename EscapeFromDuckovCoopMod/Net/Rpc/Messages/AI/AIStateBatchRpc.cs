using System.Collections.Generic;
using System.IO;

namespace EscapeFromDuckovCoopMod;

[Rpc(Op.AI_STATE_BATCH, DeliveryMethod.Unreliable, RpcDirection.ServerToClient)]
internal struct AIStateBatchRpc : IRpcMessage
{
    // Even the uncompressed datagram fits below 1 KiB. No pose depends on a previous frame.
    internal const int Limit = 13;
    private const int Minimum = 4 * AIStateUpdateRpc.PackedSize;
    internal IReadOnlyList<AIStateUpdateRpc> States;
    private int _bytes;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put((byte)States.Count);
        for (var i = 0; i < States.Count; i++) States[i].WriteState(writer, true);
        AIPacketPacking.Compress(writer, Minimum);
    }

    public void Deserialize(NetPacketReader reader)
    {
        _bytes = reader.AvailableBytes + 1;
        reader = AIPacketPacking.Read(reader, Minimum, 1 + Limit * AIStateUpdateRpc.PackedSize);
        var count = reader.GetByte();
        if (count == 0 || count > Limit || reader.AvailableBytes != count * AIStateUpdateRpc.PackedSize)
            throw new InvalidDataException("Invalid AI state batch size.");
        var states = new AIStateUpdateRpc[count];
        for (var i = 0; i < count; i++) states[i].ReadState(reader, true);
        States = states;
    }

    internal static void Handle(RpcContext context, AIStateBatchRpc message)
    {
        if (context.IsServer) return;
        AITraffic.RecordState(context.Sender, message._bytes, message.States.Count);
        for (var i = 0; i < message.States.Count; i++) COOPManager.AI?.Client_HandleState(message.States[i]);
    }
}
