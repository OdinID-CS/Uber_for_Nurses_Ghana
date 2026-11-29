using MessagePack;

namespace Nurses.Api.Streaming.Contracts;

public static class NurseLocationFrameCodec
{
    public const int MaximumPayloadLength = 256;

    private static readonly MessagePackSerializerOptions SerializerOptions =
        MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData);

    public static byte[] Serialize(NurseLocationUpdate update) =>
        MessagePackSerializer.Serialize(update, SerializerOptions);

    public static bool TryDeserialize(
        ReadOnlyMemory<byte> payload,
        out NurseLocationUpdate? update)
    {
        update = null;
        if (payload.IsEmpty || payload.Length > MaximumPayloadLength)
        {
            return false;
        }

        try
        {
            update = MessagePackSerializer.Deserialize<NurseLocationUpdate>(payload, SerializerOptions);
            return true;
        }
        catch (MessagePackSerializationException)
        {
            return false;
        }
    }
}
