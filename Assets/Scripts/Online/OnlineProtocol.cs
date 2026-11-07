using System;
using System.IO;
namespace JujutsuDuel.Online
{
internal enum MessageType : byte
{
    Hello = 1,
    Welcome = 2,
    Inputs = 3,
    Snapshot = 4,
    Ping = 5,
    Pong = 6,
    RoundState = 7,
    RestartReady = 8
}
internal struct MoveInput
{
    internal const byte Punch = 1, Ascend = 2, Step = 4, Descend = 8, Defense = 16, Cleave = 32, Ao = 64;
    internal uint Sequence;
    internal float X, Z, Yaw;
    internal byte Flags;
    internal sbyte RangeSteps;
}
[Serializable]
public struct OnlineActorState
{
    public byte Id;
    public uint LastInput;
    public float X, Y, Z, Yaw, Vx, Vy, Vz, StepHeight;
    public byte StepTicks;
    public byte Health;
    public uint PunchSerial;
}
public static partial class OnlineRules
{
    internal const float Limit = ArenaHalf - Radius, Step = 1f / TickRate;
    internal static float Wrap(float angle) => angle - 360f * (float)Math.Floor((angle + 180f) / 360f);
    // Same fixed-step movement rule as Server/src/protocol.h.
    internal static OnlineActorState Move(OnlineActorState a, MoveInput i)
    {
        float magnitude = (float)Math.Sqrt(i.X * i.X + i.Z * i.Z), scale = Math.Max(1f, magnitude), x = a.X, z = a.Z;
        a.X = Math.Clamp(a.X + i.X / scale * Speed * Step, -Limit, Limit);
        a.Z = Math.Clamp(a.Z + i.Z / scale * Speed * Step, -Limit, Limit);
        a.Vx = (a.X - x) / Step;
        a.Vz = (a.Z - z) / Step;
        a.Yaw = Wrap(a.Yaw + Math.Clamp(Wrap(i.Yaw - a.Yaw), -TurnSpeed * Step, TurnSpeed * Step));
        float oldY = a.Y;
        if ((i.Flags & MoveInput.Descend) != 0)
        {
            a.StepTicks = 0;
            a.Vy = -VerticalSpeed;
            a.Y = Math.Max(0f, a.Y - VerticalSpeed * Step);
        }
        else if (a.Id == 1)
        {
            a.Y = (i.Flags & MoveInput.Ascend) != 0 ? Math.Min(AirCeiling, a.Y + VerticalSpeed * Step)
                                                  : (a.Y < .12f ? 0f : a.Y);
        }
        else
        {
            if ((i.Flags & MoveInput.Step) != 0)
            {
                a.StepHeight = Math.Min(AirCeiling, a.Y + AirStepHeight);
                a.StepTicks = AirStepTicks;
                a.Vy = 0;
            }
            if (a.StepTicks > 0)
            {
                a.Y = Math.Min(a.StepHeight, a.Y + VerticalSpeed * Step);
                a.Vy = (a.Y - oldY) / Step;
                a.StepTicks = (byte)(a.StepTicks - 1);
            }
            else if (a.Y > 0)
            {
                a.Vy += Gravity * Step;
                a.Y = Math.Max(0f, a.Y + a.Vy * Step);
            }
        }
        if (a.Y == 0)
            a.Vy = 0;
        else if (a.Id == 1 || (i.Flags & MoveInput.Descend) != 0)
            a.Vy = (a.Y - oldY) / Step;
        if (i.Sequence > 0)
            a.LastInput = i.Sequence;
        return a;
    }
    internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
internal static class OnlineProtocol
{
    internal const uint Magic = 0x314e444a;
    internal const ushort Version = 8;
    internal const int MaxBatch = 8;
    internal static byte[] Write(MessageType type, Action<BinaryWriter> body = null)
    {
        using (var stream = new MemoryStream()) using (var writer = new BinaryWriter(stream))
        {
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write((byte)type);
            writer.Write((byte)0);
            body?.Invoke(writer);
            return stream.ToArray();
        }
    }
    internal static MessageType Header(BinaryReader reader)
    {
        if (reader.ReadUInt32() != Magic || reader.ReadUInt16() != Version)
            throw new InvalidDataException("Protocol version mismatch");
        var type = (MessageType)reader.ReadByte();
        if (reader.ReadByte() != 0)
            throw new InvalidDataException("Invalid flags");
        return type;
    }
    internal static void End(BinaryReader reader)
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("Unexpected message length");
    }
}
}
