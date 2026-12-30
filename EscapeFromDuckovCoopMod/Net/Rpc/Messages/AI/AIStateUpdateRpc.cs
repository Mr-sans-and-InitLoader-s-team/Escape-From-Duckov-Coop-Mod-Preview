using System.IO;
using LiteNetLib;
using LiteNetLib.Utils;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

[Rpc(Op.AI_STATE_UPDATE, DeliveryMethod.Unreliable, RpcDirection.ServerToClient)]
public struct AIStateUpdateRpc : IRpcMessage
{
    public int Id;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Velocity;
    public float CurrentHealth;
    public AIStatus StatusOverride;
    public float MoveSpeed;
    public float MoveDirX;
    public float MoveDirY;
    public bool IsDashing;
    public bool IsAttacking;
    public int HandState;
    public bool GunReady;
    public int ActiveWeaponTypeId;
    public int VehicleType;
    public int StateHash;
    public float NormTime;
    public double Timestamp;
    public bool RightHandOut;

    // A complete pose, never a delta against an earlier unreliable datagram.
    internal bool CanPack => StatusOverride == AIStatus.Active && VehicleType == 0 &&
        Rotation.x == 0f && Rotation.z == 0f && (uint)HandState <= 15 && (uint)ActiveWeaponTypeId <= ushort.MaxValue;

    public void Serialize(NetDataWriter writer) => WriteState(writer, false);

    internal void WriteState(NetDataWriter writer, bool packed)
    {
        writer.Put(Id);
        if (packed) writer.Put(AIPacketPacking.Version);
        writer.PutVector3(Position);
        if (packed)
        {
            var rotation = NetDataExtensions.NormalizeSafe(Rotation);
            writer.Put(rotation.y);
            writer.Put(rotation.w);
        }
        else writer.PutQuaternion(Rotation);
        writer.PutVector3(Velocity);
        writer.Put(CurrentHealth);
        if (!packed) writer.Put((byte)StatusOverride);
        writer.Put(MoveSpeed);
        writer.Put(MoveDirX);
        writer.Put(MoveDirY);
        if (packed)
        {
            writer.Put((byte)((HandState << 4) | (IsDashing ? 1 : 0) | (IsAttacking ? 2 : 0) |
                              (GunReady ? 4 : 0) | (RightHandOut ? 8 : 0)));
            writer.Put((ushort)ActiveWeaponTypeId);
        }
        else
        {
            writer.Put(IsDashing);
            writer.Put(IsAttacking);
            writer.Put(HandState);
            writer.Put(GunReady);
            writer.Put(ActiveWeaponTypeId);
            writer.Put(VehicleType);
        }
        writer.Put(StateHash);
        writer.Put(NormTime);
        writer.Put(Timestamp);
        if (!packed) writer.Put(RightHandOut);
    }

    internal const int PackedSize = 72;

    public void Deserialize(NetPacketReader reader) => ReadState(reader, reader.AvailableBytes == PackedSize);

    internal void ReadState(NetPacketReader reader, bool packed)
    {
        Id = reader.GetInt();
        if (packed && reader.GetByte() != AIPacketPacking.Version)
            throw new InvalidDataException("Invalid packed AI pose.");
        Position = reader.GetVector3();
        Rotation = packed
            ? NetDataExtensions.NormalizeSafe(new Quaternion(0f, reader.GetFloat(), 0f, reader.GetFloat()))
            : reader.GetQuaternion();
        Velocity = reader.GetVector3();
        CurrentHealth = reader.GetFloat();
        StatusOverride = packed ? AIStatus.Active : (AIStatus)reader.GetByte();
        MoveSpeed = reader.GetFloat();
        MoveDirX = reader.GetFloat();
        MoveDirY = reader.GetFloat();
        if (packed)
        {
            var flags = reader.GetByte();
            IsDashing = (flags & 1) != 0;
            IsAttacking = (flags & 2) != 0;
            GunReady = (flags & 4) != 0;
            RightHandOut = (flags & 8) != 0;
            HandState = flags >> 4;
            ActiveWeaponTypeId = reader.GetUShort();
            VehicleType = 0;
        }
        else
        {
            IsDashing = reader.GetBool();
            IsAttacking = reader.GetBool();
            HandState = reader.GetInt();
            GunReady = reader.GetBool();
            ActiveWeaponTypeId = reader.GetInt();
            VehicleType = reader.GetInt();
        }
        StateHash = reader.GetInt();
        NormTime = reader.GetFloat();
        Timestamp = reader.GetDouble();
        if (packed) return;
        if (reader.AvailableBytes < 1)
            throw new EndOfStreamException("AI state update is missing trailing RightHandOut.");
        RightHandOut = reader.GetBool();
    }
}
