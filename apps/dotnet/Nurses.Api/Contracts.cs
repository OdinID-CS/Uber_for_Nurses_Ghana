using System.Text.Json.Serialization;
using MessagePack;

namespace Nurses.Api;

public sealed record Coordinates(double Latitude, double Longitude);

public sealed record QuoteRequest(
    string ServiceId,
    DateTimeOffset ScheduledStart,
    Coordinates Location,
    string? Landmark,
    int DurationMinutes);

public sealed record QuoteResponse(
    string QuoteId,
    string ServiceId,
    string ServiceDescription,
    string Currency,
    int ServiceAmountMinor,
    int TravelFeeMinor,
    int TotalAmountMinor,
    DateTimeOffset QuoteExpiresAt,
    string CancellationTermsVersion);

public sealed record CareRequest(
    string QuoteId,
    string ServiceId,
    DateTimeOffset ScheduledStart,
    int DurationMinutes,
    Coordinates Location,
    string AddressPrivate,
    string? Landmark,
    string? AccessInstructions,
    string? CareSummaryPrivate,
    string RecipientDisplayName,
    string? RecipientPhone);

public sealed record CompleteJobAndRateRequest(int RatingStars, string? ReviewText, string RatingToken);
public sealed record RateClientRequest(int RatingStars, string? ReviewText);

public sealed record AvailabilityUpdate(
    string Mode,
    string[] ServiceZoneIds,
    double MaxTravelKm,
    string[] AcceptedServiceIds,
    bool LocationConsent);

public sealed record NurseSignupRequest(
    string DisplayName,
    string Cadre,
    string CredentialNumber,
    string Phone,
    string[]? Skills);

public sealed record DeclineRequest(string? ReasonCode);
public sealed record CancelRequest(string? Reason);
public sealed record CheckInRequest(string? Pin);
public sealed record ClinicalChecklist(
    string ProcedureSummary,
    string PatientObservations,
    bool EscalationRequired,
    string? WoundDressingType = null,
    string? AdverseEventsNotes = null,
    Dictionary<string, object?>? Vitals = null);
public sealed record ReviewRequest(string? Reviewer);
public sealed record RejectRequest(string? Reviewer, string Reason);

public sealed record NurseAvailability(
    string NurseId,
    string Mode,
    string[] ServiceZoneIds,
    double MaxTravelKm,
    string[] AcceptedServiceIds,
    bool LocationConsent,
    DateTimeOffset UpdatedAt);

public sealed record NurseProfile(
    string Id,
    string DisplayName,
    string Cadre,
    string CredentialNumber,
    string CredentialStatus,
    string[] Skills,
    double Rating,
    string Phone,
    string[] DocumentUrls,
    NurseAvailability Availability,
    Coordinates? Location,
    DateTimeOffset LastSeenAt,
    string? ReviewedBy = null,
    string? RejectionReason = null);

[MessagePackObject]
public sealed record Offer(
    [property: Key(0)] string OfferId,
    [property: Key(1)] string BookingId,
    [property: Key(2)] string RoundId,
    [property: Key(3)] string NurseId,
    [property: Key(4)] string Status,
    [property: Key(5)] string ServiceLabel,
    [property: Key(6)] string GeneralArea,
    [property: Key(7)] DateTimeOffset ScheduledStart,
    [property: Key(8)] int DurationMinutes,
    [property: Key(9)] int EstimatedTravelMinutes,
    [property: Key(10)] int NurseEarningMinor,
    [property: Key(11)] DateTimeOffset ExpiresAt,
    [property: Key(12)] DateTimeOffset CreatedAt);

public sealed class Booking
{
    public required string Id { get; init; }
    public required string QuoteId { get; init; }
    public required string ServiceId { get; init; }
    public required DateTimeOffset ScheduledStart { get; init; }
    public required Coordinates Location { get; init; }
    public required string AddressPrivate { get; init; }
    public required string RecipientDisplayName { get; init; }
    public required int DurationMinutes { get; init; }
    public required int TotalAmountMinor { get; init; }
    public string Currency { get; init; } = "GHS";
    public string Status { get; set; } = "SEARCHING";
    public int Version { get; set; } = 1;
    public string? RecipientPhone { get; init; }
    public string? Landmark { get; init; }
    public string? AccessInstructions { get; init; }
    public string? CareSummaryPrivate { get; init; }
    public string? VisitPin { get; set; }
    public string? AssignedNurseId { get; set; }
    public NurseSummary? AssignedNurse { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? CheckedInAt { get; set; }
    public DateTimeOffset? CheckedOutAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public ClinicalChecklist? ClinicalRecord { get; set; }
    public int? RatingStars { get; set; }
    public string? ReviewText { get; set; }
    public string? RatedBy { get; set; }
    public int? NurseRatingStars { get; set; }
    public string? NurseReviewText { get; set; }
    [JsonIgnore]
    public string RatingToken { get; set; } = string.Empty;
}

public sealed record NurseSummary(string NurseId, string DisplayName, string Cadre, double Rating, string Phone);
public sealed record DispatchRound(string Id, string BookingId, int Sequence, int RadiusKm, Offer[] Offers, string Status, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt);
public sealed record CareRequestResult(Booking Booking, DispatchRound Round);
public sealed record ExpiredOfferTransition(string BookingId, string ExpiredNurseId, string ExpiredOfferId, Offer? NextOffer);
public sealed record PaymentTransaction(string Id, string BookingId, string Provider, string ProviderReference, int AmountMinor, string Status, int NursePayoutMinor, int PlatformFeeMinor, string? CustomerMomoNumber, DateTimeOffset CreatedAt, DateTimeOffset? CapturedAt = null);
public sealed record IncidentReport(string Id, string BookingId, string Category, string Severity, string Description, string ReportedBy, string Status, DateTimeOffset CreatedAt);

public sealed class DispatchException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
}
