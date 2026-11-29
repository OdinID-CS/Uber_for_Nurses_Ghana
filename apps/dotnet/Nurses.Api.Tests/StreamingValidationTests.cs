using Nurses.Api.Streaming.Contracts;
using Nurses.Api.Streaming.Validation;

namespace Nurses.Api.Tests;

public sealed class StreamingValidationTests
{
    private readonly NurseLocationUpdateValidator _locationValidator = new(TimeProvider.System);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(91, 1)]
    [InlineData(1, -181)]
    public void LocationValidationRejectsImpossibleCoordinates(double latitude, double longitude)
    {
        var update = new NurseLocationUpdate(
            "nurse-1",
            latitude,
            longitude,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        var result = _locationValidator.Validate(update);

        Assert.False(result.IsValid);
        Assert.Equal("INVALID_COORDINATES", result.ErrorCode);
    }

    [Fact]
    public void LocationValidationRejectsStaleUpdates()
    {
        var update = new NurseLocationUpdate(
            "nurse-1",
            5.6037,
            -0.187,
            DateTimeOffset.UtcNow.AddMinutes(-3).ToUnixTimeMilliseconds());

        var result = _locationValidator.Validate(update);

        Assert.False(result.IsValid);
        Assert.Equal("INVALID_TIMESTAMP", result.ErrorCode);
    }

    [Fact]
    public void NurseLocationContractRoundTripsThroughMessagePack()
    {
        var update = new NurseLocationUpdate("nurse-1", 5.6037, -0.187, 1_700_000_000_000);

        var bytes = NurseLocationFrameCodec.Serialize(update);
        var isValid = NurseLocationFrameCodec.TryDeserialize(bytes, out var decoded);

        Assert.True(isValid);
        Assert.Equal(update, decoded);
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 193 })]
    public void LocationFrameCodecRejectsEmptyOrMalformedPayload(byte[] payload)
    {
        var isValid = NurseLocationFrameCodec.TryDeserialize(payload, out var decoded);

        Assert.False(isValid);
        Assert.Null(decoded);
    }

    [Fact]
    public void LocationFrameCodecRejectsOversizedPayload()
    {
        var payload = new byte[NurseLocationFrameCodec.MaximumPayloadLength + 1];

        var isValid = NurseLocationFrameCodec.TryDeserialize(payload, out var decoded);

        Assert.False(isValid);
        Assert.Null(decoded);
    }

    [Fact]
    public void ShiftValidationRequiresAUsableSpecialtyAndLocation()
    {
        var validator = new ShiftRequestValidator();
        var invalid = new ShiftRequest("shift-1", new GeoCoordinate(0, 0), " ");

        var error = validator.Validate(invalid);

        Assert.Equal("INVALID_COORDINATES", error);
    }
}
