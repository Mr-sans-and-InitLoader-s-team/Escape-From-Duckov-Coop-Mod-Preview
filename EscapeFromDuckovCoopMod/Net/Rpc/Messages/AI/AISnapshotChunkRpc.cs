using System;
using System.Collections.Generic;
using System.IO;
using LiteNetLib;
using LiteNetLib.Utils;
using UnityEngine;

namespace EscapeFromDuckovCoopMod;

[Rpc(Op.AI_SNAPSHOT_CHUNK, DeliveryMethod.ReliableOrdered, RpcDirection.ServerToClient)]
public struct AISnapshotChunkRpc : IRpcMessage
{
    public bool Reset;
    public AISnapshotEntry[] Entries;
    public IReadOnlyList<AISnapshotEntry> EntryList;
    public int EntryCount;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(Reset);
        var list = EntryList;
        var count = list != null
            ? (EntryCount > 0 ? Math.Min(EntryCount, list.Count) : list.Count)
            : Entries?.Length ?? 0;
        writer.Put((ushort)count);
        if (list != null)
        {
            for (var i = 0; i < count; i++)
                list[i].Serialize(writer);
        }
        else
        {
            for (var i = 0; i < count; i++)
                Entries[i].Serialize(writer);
        }
        // Keep the legacy inline entries intact; optional layers follow the entire chunk.
        for (var i = 0; i < count; i++)
            (list != null ? list[i] : Entries[i]).WriteBuffLayers(writer);
        for (var i = 0; i < count; i++)
            (list != null ? list[i] : Entries[i]).WriteAnimation(writer);
    }

    public void Deserialize(NetPacketReader reader)
    {
        reader = AIPacketPacking.ReadSnapshot(reader);
        Reset = reader.GetBool();
        var count = reader.GetUShort();
        Entries = count > 0 ? new AISnapshotEntry[count] : Array.Empty<AISnapshotEntry>();
        EntryList = null;
        EntryCount = count;
        for (var i = 0; i < count; i++)
        {
            Entries[i].Deserialize(reader);
        }
        for (var i = 0; i < count && reader.AvailableBytes > 0; i++)
            Entries[i].ReadBuffLayers(reader);
        if (reader.AvailableBytes != count * 40)
            throw new EndOfStreamException("Invalid AI snapshot animation trailer length.");
        for (var i = 0; i < count; i++)
            Entries[i].ReadAnimation(reader);
    }
}

public struct AISnapshotEntry
{
    // Local receipt order survives the deferred snapshot queue; it is not serialized.
    internal long HealthReceiveOrder;
    internal long BuffReceiveOrder;
    internal long ActivationReceiveOrder;
    public int Id;
    public int SceneBuildIndex;
    public string ScenePath;
    public Vector3 SpawnPosition;
    public Quaternion SpawnRotation;
    public string ModelName;
    public string CustomFaceJson;
    public string CharacterPresetKey;
    public string HideIfFoundEnemyName;
    public AIStatus Status;
    public bool Activated;
    public Teams Team;
    public float MaxHealth;
    public float CurrentHealth;
    public float BodyArmor;
    public float HeadArmor;
    public bool ShowHealthBar;
    public bool IsVehicle;
    public int VehicleAnimationType;
    public float VehicleWalkSpeed;
    public float VehicleRunSpeed;
    public Vector3 LastKnownPosition;
    public Quaternion LastKnownRotation;
    public Vector3 LastKnownVelocity;
    public double LastKnownRemoteTime;
    public string[] EquipmentSlots;
    public int[] EquipmentItemTypeIds;
    public string[] WeaponSlots;
    public int[] WeaponItemTypeIds;
    public ItemSnapshot[] WeaponItemSnapshots;
    public string ActiveWeaponSlot;
    public int ActiveWeaponTypeId;
    public int[] BuffWeaponTypeIds;
    public int[] BuffIds;
    public int[] BuffLayers;
    public AnimSample Animation;

    internal void WriteAnimation(NetDataWriter writer)
    {
        writer.Put(Animation.t);
        writer.Put(Animation.speed);
        writer.Put(Animation.dirX);
        writer.Put(Animation.dirY);
        writer.Put(Animation.hand);
        writer.Put(Animation.vehicleType);
        writer.Put(Animation.gunReady);
        writer.Put(Animation.dashing);
        writer.Put(Animation.attack);
        writer.Put(Animation.rightHandOut);
        writer.Put(Animation.stateHash);
        writer.Put(Animation.normTime);
    }

    internal void ReadAnimation(NetPacketReader reader)
    {
        if (reader.AvailableBytes < 40)
            throw new EndOfStreamException("Truncated AI snapshot animation sample.");
        Animation.t = reader.GetDouble();
        Animation.speed = reader.GetFloat();
        Animation.dirX = reader.GetFloat();
        Animation.dirY = reader.GetFloat();
        Animation.hand = reader.GetInt();
        Animation.vehicleType = reader.GetInt();
        Animation.gunReady = reader.GetBool();
        Animation.dashing = reader.GetBool();
        Animation.attack = reader.GetBool();
        Animation.rightHandOut = reader.GetBool();
        Animation.stateHash = reader.GetInt();
        Animation.normTime = reader.GetFloat();
    }

    internal void WriteBuffLayers(NetDataWriter writer)
    {
        var count = BuffLayers?.Length ?? 0;
        writer.Put((ushort)count);
        for (var i = 0; i < count; i++) writer.Put(BuffLayers[i]);
    }

    internal void ReadBuffLayers(NetPacketReader reader)
    {
        var count = reader.GetUShort();
        BuffLayers = new int[count];
        for (var i = 0; i < count; i++) BuffLayers[i] = reader.GetInt();
    }

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(Id);
        writer.Put(SceneBuildIndex);
        writer.Put(ScenePath ?? string.Empty);
        writer.PutVector3(SpawnPosition);
        writer.PutQuaternion(SpawnRotation);
        writer.Put(ModelName ?? string.Empty);
        writer.Put(CustomFaceJson ?? string.Empty);
        writer.Put(CharacterPresetKey ?? string.Empty);
        writer.Put(HideIfFoundEnemyName ?? string.Empty);
        writer.Put((byte)Status);
        writer.Put(Activated);
        writer.Put((byte)Team);
        writer.Put(MaxHealth);
        writer.Put(CurrentHealth);
        writer.Put(BodyArmor);
        writer.Put(HeadArmor);
        writer.Put(ShowHealthBar);
        writer.Put(IsVehicle);
        writer.Put(VehicleAnimationType);
        writer.Put(VehicleWalkSpeed);
        writer.Put(VehicleRunSpeed);
        writer.PutVector3(LastKnownPosition);
        writer.PutQuaternion(LastKnownRotation);
        writer.PutVector3(LastKnownVelocity);
        writer.Put(LastKnownRemoteTime);

        WriteArray(writer, EquipmentSlots, EquipmentItemTypeIds);
        WriteArray(writer, WeaponSlots, WeaponItemTypeIds);
        WriteSnapshotArray(writer, WeaponItemSnapshots);
        writer.Put(ActiveWeaponSlot ?? string.Empty);
        writer.Put(ActiveWeaponTypeId);
        WriteIntArray(writer, BuffWeaponTypeIds, BuffIds);
    }

    public void Deserialize(NetPacketReader reader)
    {
        Id = reader.GetInt();
        SceneBuildIndex = reader.GetInt();
        ScenePath = reader.GetString();
        SpawnPosition = reader.GetVector3();
        SpawnRotation = reader.GetQuaternion();
        ModelName = reader.GetString();
        CustomFaceJson = reader.GetString();
        CharacterPresetKey = reader.GetString();
        HideIfFoundEnemyName = reader.GetString();
        Status = (AIStatus)reader.GetByte();
        Activated = reader.GetBool();
        Team = (Teams)reader.GetByte();
        MaxHealth = reader.GetFloat();
        CurrentHealth = reader.GetFloat();
        BodyArmor = reader.GetFloat();
        HeadArmor = reader.GetFloat();
        ShowHealthBar = reader.GetBool();
        IsVehicle = reader.GetBool();
        VehicleAnimationType = reader.GetInt();
        VehicleWalkSpeed = reader.GetFloat();
        VehicleRunSpeed = reader.GetFloat();
        LastKnownPosition = reader.GetVector3();
        LastKnownRotation = reader.GetQuaternion();
        LastKnownVelocity = reader.GetVector3();
        LastKnownRemoteTime = reader.GetDouble();

        ReadArray(reader, out EquipmentSlots, out EquipmentItemTypeIds);
        ReadArray(reader, out WeaponSlots, out WeaponItemTypeIds);
        WeaponItemSnapshots = ReadSnapshotArray(reader);
        ActiveWeaponSlot = reader.GetString();
        ActiveWeaponTypeId = reader.GetInt();
        ReadIntArray(reader, out BuffWeaponTypeIds, out BuffIds);
    }

    private static void WriteArray(NetDataWriter writer, string[] slots, int[] values)
    {
        var count = 0;
        if (slots != null && values != null)
            count = Math.Min(slots.Length, values.Length);
        writer.Put((ushort)count);
        for (var i = 0; i < count; i++)
        {
            writer.Put(slots[i] ?? string.Empty);
            writer.Put(values[i]);
        }
    }

    private static void ReadArray(NetPacketReader reader, out string[] slots, out int[] values)
    {
        var count = reader.GetUShort();
        slots = count > 0 ? new string[count] : Array.Empty<string>();
        values = count > 0 ? new int[count] : Array.Empty<int>();
        for (var i = 0; i < count; i++)
        {
            slots[i] = reader.GetString();
            values[i] = reader.GetInt();
        }
    }

    private static void WriteSnapshotArray(NetDataWriter writer, ItemSnapshot[] snapshots)
    {
        var count = snapshots?.Length ?? 0;
        writer.Put((ushort)count);
        for (var i = 0; i < count; i++)
        {
            ItemTool.WriteItemSnapshot(writer, snapshots[i]);
        }
    }

    private static ItemSnapshot[] ReadSnapshotArray(NetPacketReader reader)
    {
        var count = reader.GetUShort();
        if (count == 0) return Array.Empty<ItemSnapshot>();

        var result = new ItemSnapshot[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = ItemTool.ReadItemSnapshot(reader);
        }

        return result;
    }

    private static void WriteIntArray(NetDataWriter writer, int[] left, int[] right)
    {
        var count = 0;
        if (left != null && right != null)
            count = Math.Min(left.Length, right.Length);
        writer.Put((ushort)count);
        for (var i = 0; i < count; i++)
        {
            writer.Put(left[i]);
            writer.Put(right[i]);
        }
    }

    private static void ReadIntArray(NetPacketReader reader, out int[] left, out int[] right)
    {
        var count = reader.GetUShort();
        left = count > 0 ? new int[count] : Array.Empty<int>();
        right = count > 0 ? new int[count] : Array.Empty<int>();
        for (var i = 0; i < count; i++)
        {
            left[i] = reader.GetInt();
            right[i] = reader.GetInt();
        }
    }
}
