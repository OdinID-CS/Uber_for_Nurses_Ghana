using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Nurses.Api;

public sealed class DispatchStore
{
    private static readonly IReadOnlyDictionary<string, ServiceDefinition> Services =
        new Dictionary<string, ServiceDefinition>(StringComparer.Ordinal)
        {
            ["home_wound_care"] = new("Home Wound Care", 18_000, 60, "wound_care"),
            ["post_discharge_support"] = new("Post-Discharge Support", 15_000, 60, "general_nursing"),
            ["older_adult_support"] = new("Older Adult Care & Monitoring", 14_000, 90, "geriatric_care")
        };

    private readonly ConcurrentDictionary<string, NurseProfile> _nurses = new();
    private readonly ConcurrentDictionary<string, QuoteResponse> _quotes = new();
    private readonly ConcurrentDictionary<string, Booking> _bookings = new();
    private readonly ConcurrentDictionary<string, Offer> _offers = new();
    private readonly ConcurrentDictionary<string, DispatchRound> _rounds = new();
    private readonly ConcurrentDictionary<string, PaymentTransaction> _payments = new();
    private readonly ConcurrentDictionary<string, IncidentReport> _incidents = new();
    private readonly ConcurrentDictionary<string, object> _bookingLocks = new();
    private readonly ConcurrentDictionary<string, object> _nurseRatingLocks = new();
    private readonly ConcurrentDictionary<string, long> _nurseRatingCounts = new();
    private readonly ConcurrentDictionary<string, CareRequestResult> _idempotency = new();
    private readonly object _requestGate = new();

    public DispatchStore()
    {
        Seed();
    }

    public QuoteResponse CreateQuote(QuoteRequest request)
    {
        if (!Services.TryGetValue(request.ServiceId, out var service))
        {
            throw new DispatchException(400, "INVALID_SERVICE", "Requested service is not in the service catalog.");
        }

        ValidateCoordinates(request.Location);
        if (request.DurationMinutes <= 0 || request.ScheduledStart <= DateTimeOffset.UtcNow)
        {
            throw new DispatchException(400, "INVALID_REQUEST", "Visit time and duration must be valid.");
        }

        var quote = new QuoteResponse(
            Guid.NewGuid().ToString(),
            request.ServiceId,
            service.Name,
            "GHS",
            service.BaseAmountMinor,
            2_500,
            service.BaseAmountMinor + 2_500,
            DateTimeOffset.UtcNow.AddMinutes(15),
            "2026-v1");
        _quotes[quote.QuoteId] = quote;
        return quote;
    }

    public CareRequestResult CreateCareRequest(CareRequest request, string? idempotencyKey, bool deferMatching = false)
    {
        lock (_requestGate)
        {
            if (!string.IsNullOrWhiteSpace(idempotencyKey) && _idempotency.TryGetValue(idempotencyKey, out var cached))
            {
                return cached;
            }

            if (!_quotes.TryGetValue(request.QuoteId, out var quote) ||
                quote.QuoteExpiresAt <= DateTimeOffset.UtcNow ||
                quote.ServiceId != request.ServiceId)
            {
                throw new DispatchException(400, "QUOTE_EXPIRED", "The quote is missing, expired, or for another service.");
            }

            ValidateCoordinates(request.Location);
            if (string.IsNullOrWhiteSpace(request.AddressPrivate) ||
                string.IsNullOrWhiteSpace(request.RecipientDisplayName) ||
                request.DurationMinutes <= 0)
            {
                throw new DispatchException(400, "INVALID_REQUEST", "Required booking details are missing.");
            }

            var now = DateTimeOffset.UtcNow;
            var booking = new Booking
            {
                Id = Guid.NewGuid().ToString(),
                QuoteId = quote.QuoteId,
                ServiceId = quote.ServiceId,
                ScheduledStart = request.ScheduledStart,
                DurationMinutes = request.DurationMinutes,
                Location = request.Location,
                AddressPrivate = request.AddressPrivate,
                Landmark = request.Landmark,
                AccessInstructions = request.AccessInstructions,
                CareSummaryPrivate = request.CareSummaryPrivate,
                RecipientDisplayName = request.RecipientDisplayName,
                RecipientPhone = request.RecipientPhone,
                TotalAmountMinor = quote.TotalAmountMinor,
                RatingToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_'),
                CreatedAt = now,
                UpdatedAt = now
            };

            _bookings[booking.Id] = booking;
            _payments[booking.Id] = new PaymentTransaction(
                Guid.NewGuid().ToString(),
                booking.Id,
                "UNCONFIGURED",
                "SIMULATED",
                booking.TotalAmountMinor,
                "PENDING",
                (int)Math.Round(booking.TotalAmountMinor * 0.85),
                booking.TotalAmountMinor - (int)Math.Round(booking.TotalAmountMinor * 0.85),
                booking.RecipientPhone,
                now);

            var round = CreateRound(booking, 1, 15, createOffer: !deferMatching);
            var result = new CareRequestResult(booking, round);
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                _idempotency[idempotencyKey] = result;
            }
            return result;
        }
    }

    public NurseProfile[] GetPendingNurses() =>
        _nurses.Values.Where(nurse => nurse.CredentialStatus == "PENDING_REVIEW").ToArray();

    public NurseProfile[] GetNurses() => _nurses.Values.ToArray();

    public NurseProfile GetNurseProfile(string nurseId) => GetNurse(nurseId);

    public void RestoreNurseProfile(Nurses.Api.Persistence.NurseProfile persisted)
    {
        _nurses.TryGetValue(persisted.NurseId, out var current);
        var skills = persisted.RequiredSpecialties.Length == 0
            ? current?.Skills ?? []
            : persisted.RequiredSpecialties;
        var acceptedServices = Services
            .Where(service => skills.Contains(service.Value.RequiredSkill, StringComparer.Ordinal))
            .Select(service => service.Key)
            .ToArray();
        var mode = persisted.IsAvailable && persisted.VerificationStatus == Nurses.Api.Persistence.VerificationStatus.Approved
            ? "ONLINE_NOW"
            : "OFFLINE";
        var now = persisted.UpdatedAt == default ? DateTimeOffset.UtcNow : persisted.UpdatedAt;
        var availability = new NurseAvailability(
            persisted.NurseId,
            mode,
            current?.Availability.ServiceZoneIds ?? [],
            current?.Availability.MaxTravelKm ?? 15,
            acceptedServices,
            persisted.IsAvailable,
            now);
        var status = persisted.VerificationStatus switch
        {
            Nurses.Api.Persistence.VerificationStatus.Approved => "APPROVED",
            Nurses.Api.Persistence.VerificationStatus.Rejected => "REJECTED",
            _ => "PENDING_REVIEW"
        };
        _nurses[persisted.NurseId] = new NurseProfile(
            persisted.NurseId,
            string.IsNullOrWhiteSpace(persisted.DisplayName) ? current?.DisplayName ?? "Nurse" : persisted.DisplayName,
            string.IsNullOrWhiteSpace(persisted.Cadre) ? current?.Cadre ?? "Nurse" : persisted.Cadre,
            string.IsNullOrWhiteSpace(persisted.CredentialNumber) ? current?.CredentialNumber ?? "" : persisted.CredentialNumber,
            status,
            skills,
            persisted.AverageRating > 0 ? persisted.AverageRating : current?.Rating ?? 0,
            string.IsNullOrWhiteSpace(persisted.Phone) ? current?.Phone ?? "" : persisted.Phone,
            current?.DocumentUrls ?? [],
            availability,
            current?.Location,
            now,
            current?.ReviewedBy,
            current?.RejectionReason);
        _nurseRatingCounts[persisted.NurseId] = persisted.RatingCount;
    }

    public bool IsNurseApproved(string nurseId) => GetNurse(nurseId).CredentialStatus == "APPROVED";

    public string[] GetNurseSkills(string nurseId) => GetNurse(nurseId).Skills;

    public (double Average, long Count) GetNurseRatingState(string nurseId) =>
        (GetNurse(nurseId).Rating, _nurseRatingCounts.GetValueOrDefault(nurseId));

    public NurseProfile RegisterNurse(string nurseId, NurseSignupRequest request)
    {
        if (string.IsNullOrWhiteSpace(nurseId) || string.IsNullOrWhiteSpace(request.DisplayName) ||
            string.IsNullOrWhiteSpace(request.Cadre) || string.IsNullOrWhiteSpace(request.CredentialNumber) ||
            string.IsNullOrWhiteSpace(request.Phone) || request.Skills is null || request.Skills.Length == 0 ||
            nurseId.Length > 160 || request.DisplayName.Length > 200 || request.Cadre.Length > 200 ||
            request.CredentialNumber.Length > 160 || request.Phone.Length > 40 ||
            request.Skills.Any(string.IsNullOrWhiteSpace))
        {
            throw new DispatchException(400, "INVALID_NURSE_PROFILE", "Name, cadre, credential number, phone, and at least one skill are required.");
        }
        if (_nurses.ContainsKey(nurseId))
        {
            throw new DispatchException(409, "NURSE_PROFILE_EXISTS", "A nurse profile already exists for this account.");
        }

        var now = DateTimeOffset.UtcNow;
        var availability = new NurseAvailability(nurseId, "OFFLINE", [], 15, [], false, now);
        var profile = new NurseProfile(
            nurseId, request.DisplayName.Trim(), request.Cadre.Trim(), request.CredentialNumber.Trim(),
            "PENDING_REVIEW", request.Skills.Distinct(StringComparer.Ordinal).ToArray(), 0,
            request.Phone.Trim(), [], availability, null, now);
        if (!_nurses.TryAdd(nurseId, profile))
        {
            throw new DispatchException(409, "NURSE_PROFILE_EXISTS", "A nurse profile already exists for this account.");
        }
        _nurseRatingCounts[nurseId] = 0;
        return profile;
    }

    public NurseProfile ApproveNurse(string id, string? reviewer)
    {
        var nurse = GetNurse(id);
        var updated = nurse with
        {
            CredentialStatus = "APPROVED",
            ReviewedBy = string.IsNullOrWhiteSpace(reviewer) ? "Operations reviewer" : reviewer
        };
        _nurses[id] = updated;
        return updated;
    }

    public NurseProfile RejectNurse(string id, string? reviewer, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DispatchException(400, "REJECTION_REASON_REQUIRED", "A rejection reason is required.");
        }

        var nurse = GetNurse(id);
        var updated = nurse with
        {
            CredentialStatus = "REJECTED",
            ReviewedBy = string.IsNullOrWhiteSpace(reviewer) ? "Operations reviewer" : reviewer,
            RejectionReason = reason
        };
        _nurses[id] = updated;
        return updated;
    }

    public NurseAvailability UpdateAvailability(string nurseId, AvailabilityUpdate update)
    {
        if (string.IsNullOrWhiteSpace(nurseId))
        {
            throw new DispatchException(400, "NURSE_REQUIRED", "Nurse identity is required.");
        }
        if (update.Mode is not ("ONLINE_NOW" or "OFFLINE") || update.MaxTravelKm <= 0)
        {
            throw new DispatchException(400, "INVALID_AVAILABILITY", "Availability mode or travel radius is invalid.");
        }

        var nurse = GetNurse(nurseId);
        if (update.Mode == "ONLINE_NOW" && nurse.CredentialStatus != "APPROVED")
        {
            throw new DispatchException(403, "VERIFICATION_REQUIRED", "Verification Required: your nurse profile must be approved before you can go online.");
        }
        var availability = new NurseAvailability(
            nurse.Id,
            update.Mode,
            update.ServiceZoneIds,
            update.MaxTravelKm,
            update.AcceptedServiceIds,
            update.LocationConsent,
            DateTimeOffset.UtcNow);
        _nurses[nurseId] = nurse with { Availability = availability };
        return availability;
    }

    public Booking CompleteJobAndRate(
        string id,
        string ratingToken,
        string raterId,
        int ratingStars,
        string? reviewText)
    {
        if (ratingStars is < 1 or > 5)
        {
            throw new DispatchException(400, "INVALID_RATING", "Rating must be from 1 to 5 stars.");
        }
        if (reviewText?.Length > 2000)
        {
            throw new DispatchException(400, "REVIEW_TOO_LONG", "Review text must be 2,000 characters or fewer.");
        }

        var booking = GetBooking(id);
        lock (_bookingLocks.GetOrAdd(id, _ => new object()))
        {
            if (booking.Status != "COMPLETED")
            {
                throw new DispatchException(409, "BOOKING_NOT_COMPLETED", "Only a completed visit can be rated.");
            }
            if (booking.AssignedNurseId is null)
            {
                throw new DispatchException(409, "NURSE_NOT_ASSIGNED", "This booking has no assigned nurse.");
            }
            if (booking.RatingStars.HasValue)
            {
                throw new DispatchException(409, "BOOKING_ALREADY_RATED", "This visit has already been rated.");
            }
            var providedToken = System.Text.Encoding.UTF8.GetBytes(ratingToken ?? string.Empty);
            var expectedToken = System.Text.Encoding.UTF8.GetBytes(booking.RatingToken);
            if (providedToken.Length != expectedToken.Length ||
                !CryptographicOperations.FixedTimeEquals(providedToken, expectedToken))
            {
                throw new DispatchException(403, "INVALID_RATING_TOKEN", "The rating token is invalid for this booking.");
            }

            lock (_nurseRatingLocks.GetOrAdd(booking.AssignedNurseId, _ => new object()))
            {
                var nurse = GetNurse(booking.AssignedNurseId);
                var previousCount = _nurseRatingCounts.GetOrAdd(nurse.Id, 1);
                var nextCount = previousCount + 1;
                var nextAverage = ((nurse.Rating * previousCount) + ratingStars) / nextCount;
                _nurseRatingCounts[nurse.Id] = nextCount;
                _nurses[nurse.Id] = nurse with { Rating = Math.Round(nextAverage, 2, MidpointRounding.AwayFromZero) };
                booking.RatingStars = ratingStars;
                booking.ReviewText = string.IsNullOrWhiteSpace(reviewText) ? null : reviewText.Trim();
                booking.RatedBy = raterId;
                booking.RatingToken = string.Empty;
                booking.UpdatedAt = DateTimeOffset.UtcNow;
                booking.Version++;
                return booking;
            }
        }
    }

    public Offer[] GetNurseOffers(string nurseId) =>
        _offers.Values.Where(offer => offer.NurseId == nurseId).ToArray();

    public Offer GetOffer(string offerId) =>
        _offers.TryGetValue(offerId, out var offer)
            ? offer
            : throw new DispatchException(404, "OFFER_NOT_FOUND", "Offer was not found.");

    public string GetRequiredSpecialty(string serviceId) =>
        Services.TryGetValue(serviceId, out var service)
            ? service.RequiredSkill
            : throw new DispatchException(400, "INVALID_SERVICE", "Requested service is not in the service catalog.");

    public DispatchRound CreateFirstOfferForNurse(string bookingId, string nurseId, double distanceMeters)
    {
        var booking = GetBooking(bookingId);
        lock (_bookingLocks.GetOrAdd(bookingId, _ => new object()))
        {
            var current = _rounds.Values
                .Where(round => round.BookingId == bookingId && round.Status == "ACTIVE")
                .OrderByDescending(round => round.Sequence)
                .FirstOrDefault();
            if (current is null || current.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                var sequence = _rounds.Values.Where(round => round.BookingId == bookingId)
                    .Select(round => round.Sequence).DefaultIfEmpty(0).Max() + 1;
                current = CreateRound(booking, sequence, 15, createOffer: false);
            }
            if (current.Offers.Any(offer => offer.Status == "OPEN" && offer.NurseId == nurseId)) return current;
            foreach (var existingOffer in current.Offers.Where(offer => offer.Status == "OPEN"))
            {
                _offers[existingOffer.OfferId] = existingOffer with { Status = "CLOSED" };
            }

            var nurse = GetNurse(nurseId);
            var service = Services[booking.ServiceId];
            if (booking.Status != "SEARCHING" || nurse.CredentialStatus != "APPROVED" ||
                nurse.Availability.Mode != "ONLINE_NOW" ||
                !nurse.Skills.Contains(service.RequiredSkill, StringComparer.Ordinal) ||
                !nurse.Availability.AcceptedServiceIds.Contains(booking.ServiceId, StringComparer.Ordinal))
            {
                throw new DispatchException(409, "NURSE_NO_LONGER_ELIGIBLE", "The closest nurse is no longer eligible for this booking.");
            }

            var now = DateTimeOffset.UtcNow;
            var offer = new Offer(
                Guid.NewGuid().ToString(), booking.Id, current.Id, nurse.Id, "OPEN", service.Name,
                booking.Landmark ?? "Accra Metro", booking.ScheduledStart, booking.DurationMinutes,
                Math.Max(10, (int)Math.Round(distanceMeters / 1000d * 3.5)),
                (int)Math.Round(booking.TotalAmountMinor * 0.85), current.ExpiresAt, now);
            _offers[offer.OfferId] = offer;
            var updated = current with { Offers = [offer] };
            _rounds[current.Id] = updated;
            return updated;
        }
    }

    public object AcceptOffer(string offerId, string nurseId, string? idempotencyKey)
    {
        if (!string.IsNullOrWhiteSpace(idempotencyKey) &&
            _idempotency.TryGetValue($"accept:{idempotencyKey}", out var cached))
        {
            return new
            {
                bookingId = cached.Booking.Id,
                status = cached.Booking.Status,
                version = cached.Booking.Version,
                assignedNurseId = cached.Booking.AssignedNurseId,
                acceptedAt = cached.Booking.AcceptedAt,
                visitPin = cached.Booking.VisitPin
            };
        }

        if (!_offers.TryGetValue(offerId, out var offer))
        {
            throw new DispatchException(404, "OFFER_NOT_FOUND", "Offer was not found.");
        }

        var booking = GetBooking(offer.BookingId);
        var bookingLock = _bookingLocks.GetOrAdd(booking.Id, _ => new object());
        lock (bookingLock)
        {
            if (offer.NurseId != nurseId)
            {
                throw new DispatchException(409, "OFFER_CLOSED", "Offer belongs to another nurse.");
            }
            if (offer.ExpiresAt <= DateTimeOffset.UtcNow || offer.Status != "OPEN")
            {
                _offers[offerId] = offer with { Status = offer.ExpiresAt <= DateTimeOffset.UtcNow ? "EXPIRED" : offer.Status };
                throw new DispatchException(409, "OFFER_CLOSED", "Offer is no longer open.");
            }
            if (booking.Status != "SEARCHING" || booking.AssignedNurseId is not null)
            {
                throw new DispatchException(409, "OFFER_CLOSED", "Another nurse has already accepted this booking.");
            }

            var nurse = GetNurse(nurseId);
            if (nurse.CredentialStatus != "APPROVED" || nurse.Availability.Mode != "ONLINE_NOW")
            {
                throw new DispatchException(409, "NO_LONGER_ELIGIBLE", "Nurse is no longer eligible.");
            }

            var acceptedAt = DateTimeOffset.UtcNow;
            var pin = RandomNumberGenerator.GetInt32(1000, 10_000).ToString();
            booking.Status = "ASSIGNED";
            booking.AssignedNurseId = nurse.Id;
            booking.AssignedNurse = new NurseSummary(nurse.Id, nurse.DisplayName, nurse.Cadre, nurse.Rating, nurse.Phone);
            booking.VisitPin = pin;
            booking.AcceptedAt = acceptedAt;
            booking.Version++;
            booking.UpdatedAt = acceptedAt;
            _offers[offerId] = offer with { Status = "ACCEPTED" };

            foreach (var sibling in _rounds[offer.RoundId].Offers)
            {
                if (sibling.OfferId != offerId && sibling.Status == "OPEN")
                {
                    _offers[sibling.OfferId] = sibling with { Status = "CLOSED" };
                }
            }

            var result = new
            {
                bookingId = booking.Id,
                status = booking.Status,
                version = booking.Version,
                assignedNurseId = nurse.Id,
                acceptedAt,
                visitPin = pin,
                visit = new
                {
                    booking.RecipientDisplayName,
                    booking.AddressPrivate,
                    booking.Landmark,
                    booking.AccessInstructions,
                    booking.CareSummaryPrivate,
                    booking.ScheduledStart,
                    booking.DurationMinutes
                }
            };

            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                _idempotency[$"accept:{idempotencyKey}"] = new CareRequestResult(booking, _rounds[offer.RoundId]);
            }
            return result;
        }
    }

    public object DeclineOffer(string offerId, string nurseId, string? reasonCode)
    {
        if (!_offers.TryGetValue(offerId, out var offer))
        {
            throw new DispatchException(404, "OFFER_NOT_FOUND", "Offer was not found.");
        }
        if (offer.NurseId != nurseId)
        {
            throw new DispatchException(409, "OFFER_CLOSED", "Offer belongs to another nurse.");
        }
        if (offer.Status != "OPEN")
        {
            return new { status = offer.Status };
        }

        _offers[offerId] = offer with { Status = "DECLINED" };
        return new { status = "DECLINED", offerId, reasonCode };
    }

    public Booking[] GetAllBookings() => _bookings.Values.OrderByDescending(booking => booking.CreatedAt).ToArray();

    public Booking RateClient(string bookingId, string nurseId, int ratingStars, string? reviewText)
    {
        if (ratingStars is < 1 or > 5 || reviewText?.Length > 2000)
        {
            throw new DispatchException(400, "INVALID_CLIENT_RATING", "Rating must be 1 to 5 stars and review text must be 2,000 characters or fewer.");
        }
        var booking = GetBooking(bookingId);
        lock (_bookingLocks.GetOrAdd(bookingId, _ => new object()))
        {
            if (booking.Status != "COMPLETED")
            {
                throw new DispatchException(409, "BOOKING_NOT_COMPLETED", "Only a completed visit can be rated.");
            }
            if (booking.AssignedNurseId != nurseId)
            {
                throw new DispatchException(403, "NURSE_NOT_ASSIGNED", "Only the assigned nurse can rate this client.");
            }
            if (booking.NurseRatingStars.HasValue)
            {
                throw new DispatchException(409, "CLIENT_ALREADY_RATED", "This client has already been rated for the visit.");
            }
            booking.NurseRatingStars = ratingStars;
            booking.NurseReviewText = string.IsNullOrWhiteSpace(reviewText) ? null : reviewText.Trim();
            booking.UpdatedAt = DateTimeOffset.UtcNow;
            booking.Version++;
            return booking;
        }
    }

    public Booking[] GetUnmatchedBookings() => _bookings.Values
        .Where(booking => booking.Status == "SEARCHING" &&
            !_rounds.Values.Where(round => round.BookingId == booking.Id)
                .SelectMany(round => round.Offers)
                .Any(offer => offer.Status == "OPEN"))
        .ToArray();

    public void CloseOpenOffer(string bookingId)
    {
        var current = _rounds.Values
            .Where(round => round.BookingId == bookingId && round.Status == "ACTIVE")
            .OrderByDescending(round => round.Sequence)
            .FirstOrDefault();
        if (current is null) return;
        var closedOffers = current.Offers.Select(offer =>
        {
            var closed = offer.Status == "OPEN" ? offer with { Status = "CLOSED" } : offer;
            _offers[closed.OfferId] = closed;
            return closed;
        }).ToArray();
        _rounds[current.Id] = current with { Offers = closedOffers };
    }

    public Booking GetBooking(string id) =>
        _bookings.TryGetValue(id, out var booking)
            ? booking
            : throw new DispatchException(404, "BOOKING_NOT_FOUND", "Booking was not found.");

    public Booking CancelBooking(string id, string? reason)
    {
        var booking = GetBooking(id);
        lock (_bookingLocks.GetOrAdd(id, _ => new object()))
        {
            if (booking.Status is "IN_PROGRESS" or "COMPLETED" or "CANCELLED")
            {
                throw new DispatchException(409, "BOOKING_NOT_CANCELLABLE", "Booking cannot be cancelled in its current state.");
            }
            booking.Status = "CANCELLED";
            booking.Version++;
            booking.CancelledAt = DateTimeOffset.UtcNow;
            booking.UpdatedAt = booking.CancelledAt.Value;
            if (_payments.TryGetValue(id, out var payment) && payment.Status == "PENDING")
            {
                _payments[id] = payment with { Status = "VOIDED" };
            }
            return booking;
        }
    }

    public Booking CheckIn(string id, string nurseId, string? pin)
    {
        var booking = GetBooking(id);
        lock (_bookingLocks.GetOrAdd(id, _ => new object()))
        {
            if (!string.Equals(booking.AssignedNurseId, nurseId, StringComparison.Ordinal))
            {
                throw new DispatchException(403, "NURSE_NOT_ASSIGNED", "This booking is assigned to another nurse.");
            }
            if (booking.Status is not ("ASSIGNED" or "EN_ROUTE" or "ARRIVED"))
            {
                throw new DispatchException(409, "BOOKING_NOT_READY", "Booking must be assigned before check-in.");
            }
            if (string.IsNullOrWhiteSpace(pin) || string.IsNullOrWhiteSpace(booking.VisitPin) || pin != booking.VisitPin)
            {
                throw new DispatchException(400, "INVALID_PIN", "A valid four-digit Visit PIN is required.");
            }

            booking.Status = "IN_PROGRESS";
            booking.CheckedInAt = DateTimeOffset.UtcNow;
            booking.UpdatedAt = booking.CheckedInAt.Value;
            booking.Version++;
            return booking;
        }
    }

    public Booking CheckOut(string id, string nurseId, ClinicalChecklist checklist)
    {
        var booking = GetBooking(id);
        lock (_bookingLocks.GetOrAdd(id, _ => new object()))
        {
            if (!string.Equals(booking.AssignedNurseId, nurseId, StringComparison.Ordinal))
            {
                throw new DispatchException(403, "NURSE_NOT_ASSIGNED", "This booking is assigned to another nurse.");
            }
            if (booking.Status != "IN_PROGRESS")
            {
                throw new DispatchException(409, "BOOKING_NOT_IN_PROGRESS", "Booking must be in progress to complete.");
            }
            var now = DateTimeOffset.UtcNow;
            booking.Status = "COMPLETED";
            booking.CheckedOutAt = now;
            booking.UpdatedAt = now;
            booking.ClinicalRecord = checklist;
            booking.Version++;
            if (checklist.EscalationRequired)
            {
                var incident = new IncidentReport(
                    Guid.NewGuid().ToString(),
                    booking.Id,
                    "CLINICAL_DETERIORATION",
                    "HIGH",
                    checklist.AdverseEventsNotes ?? "Clinical escalation requested during visit.",
                    booking.AssignedNurseId ?? "unknown",
                    "OPEN",
                    now);
                _incidents[incident.Id] = incident;
            }
            if (_payments.TryGetValue(id, out var payment))
            {
                _payments[id] = payment with { Status = "PENDING" };
            }
            return booking;
        }
    }

    public PaymentTransaction[] GetPayments() => _payments.Values.ToArray();
    public IncidentReport[] GetIncidents() => _incidents.Values.ToArray();

    public ExpiredOfferTransition[] AdvanceExpiredOffers(DateTimeOffset now)
    {
        var transitions = new List<ExpiredOfferTransition>();
        foreach (var expiredRound in _rounds.Values
                     .Where(round => round.Status == "ACTIVE" && round.ExpiresAt <= now)
                     .OrderBy(round => round.CreatedAt))
        {
            var booking = GetBooking(expiredRound.BookingId);
            lock (_bookingLocks.GetOrAdd(booking.Id, _ => new object()))
            {
                if (booking.Status != "SEARCHING" ||
                    !_rounds.TryGetValue(expiredRound.Id, out var currentRound) ||
                    currentRound.Status != "ACTIVE" || currentRound.ExpiresAt > now)
                {
                    continue;
                }

                foreach (var offer in currentRound.Offers.Where(offer => offer.Status == "OPEN"))
                {
                    _offers[offer.OfferId] = offer with { Status = "EXPIRED" };
                    var nurse = GetNurse(offer.NurseId);
                    var availability = nurse.Availability with
                    {
                        Mode = "OFFLINE",
                        LocationConsent = false,
                        UpdatedAt = now
                    };
                    _nurses[nurse.Id] = nurse with { Availability = availability };
                    var triedNurses = _rounds.Values
                        .Where(round => round.BookingId == booking.Id)
                        .SelectMany(round => round.Offers)
                        .Select(candidate => candidate.NurseId)
                        .ToHashSet(StringComparer.Ordinal);
                    var nextRound = CreateRound(
                        booking,
                        currentRound.Sequence + 1,
                        currentRound.RadiusKm,
                        triedNurses,
                        createOffer: true);
                    var nextOffer = nextRound.Offers.SingleOrDefault();
                    transitions.Add(new ExpiredOfferTransition(booking.Id, nurse.Id, offer.OfferId, nextOffer));
                }

                _rounds[currentRound.Id] = currentRound with { Status = "EXPIRED" };
            }
        }
        return transitions.ToArray();
    }

    private DispatchRound CreateRound(
        Booking booking,
        int sequence,
        int radiusKm,
        IReadOnlySet<string>? excludedNurseIds = null,
        bool createOffer = true)
    {
        var service = Services[booking.ServiceId];
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddSeconds(30);
        var roundId = Guid.NewGuid().ToString();
        IEnumerable<NurseProfile> candidates = createOffer ? _nurses.Values.Where(nurse =>
            nurse.CredentialStatus == "APPROVED" &&
            nurse.Availability.Mode == "ONLINE_NOW" &&
            nurse.Location is not null &&
            (excludedNurseIds is null || !excludedNurseIds.Contains(nurse.Id)) &&
            nurse.Skills.Contains(service.RequiredSkill, StringComparer.Ordinal) &&
            nurse.Availability.AcceptedServiceIds.Contains(booking.ServiceId, StringComparer.Ordinal) &&
            DistanceKm(nurse.Location!, booking.Location) <= Math.Min(radiusKm, nurse.Availability.MaxTravelKm)) : Enumerable.Empty<NurseProfile>();

        var offers = candidates.OrderBy(nurse => DistanceKm(nurse.Location!, booking.Location)).Take(1).Select(nurse =>
        {
            var distance = DistanceKm(nurse.Location!, booking.Location);
            var offer = new Offer(
                Guid.NewGuid().ToString(),
                booking.Id,
                roundId,
                nurse.Id,
                "OPEN",
                service.Name,
                booking.Landmark ?? "Accra Metro",
                booking.ScheduledStart,
                booking.DurationMinutes,
                Math.Max(10, (int)Math.Round(distance * 3.5)),
                (int)Math.Round(booking.TotalAmountMinor * 0.85),
                expiresAt,
                now);
            _offers[offer.OfferId] = offer;
            return offer;
        }).ToArray();

        var round = new DispatchRound(roundId, booking.Id, sequence, radiusKm, offers, "ACTIVE", expiresAt, now);
        _rounds[roundId] = round;
        return round;
    }

    private NurseProfile GetNurse(string id) =>
        _nurses.TryGetValue(id, out var nurse)
            ? nurse
            : throw new DispatchException(404, "NURSE_NOT_FOUND", "Nurse was not found.");

    private static void ValidateCoordinates(Coordinates location)
    {
        if (!double.IsFinite(location.Latitude) || !double.IsFinite(location.Longitude) ||
            location.Latitude is < -90 or > 90 || location.Longitude is < -180 or > 180)
        {
            throw new DispatchException(400, "INVALID_LOCATION", "Coordinates are invalid.");
        }
    }

    private static double DistanceKm(Coordinates first, Coordinates second)
    {
        const double earthRadiusKm = 6371;
        var lat1 = DegreesToRadians(first.Latitude);
        var lat2 = DegreesToRadians(second.Latitude);
        var deltaLat = lat2 - lat1;
        var deltaLon = DegreesToRadians(second.Longitude - first.Longitude);
        var a = Math.Pow(Math.Sin(deltaLat / 2), 2) +
                Math.Cos(lat1) * Math.Cos(lat2) * Math.Pow(Math.Sin(deltaLon / 2), 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double DegreesToRadians(double value) => value * Math.PI / 180;

    private void Seed()
    {
        AddNurse(
            "nurse-florence-01", "Florence Mensah", "Registered General Nurse (N&MC)", "NMC-GH-84920",
            "APPROVED", ["wound_care", "general_nursing", "geriatric_care"], 4.95, "+233244111222",
            ["home_wound_care", "post_discharge_support", "older_adult_support"],
            ["accra_metro", "cantonments", "osu"], 15, new Coordinates(5.5801, -0.1712), true);
        AddNurse(
            "nurse-kwame-02", "Kwame Asante", "Senior Staff Nurse (N&MC)", "NMC-GH-67219",
            "APPROVED", ["wound_care", "general_nursing"], 4.88, "+233201333444",
            ["home_wound_care", "post_discharge_support"],
            ["accra_metro", "airport_residential", "east_legon"], 12, new Coordinates(5.6037, -0.187), true);
        AddNurse(
            "nurse-ama-03", "Ama Boateng", "Community Health Nurse", "NMC-GH-99182",
            "PENDING_REVIEW", ["geriatric_care"], 5.0, "+233277889900",
            ["older_adult_support"], ["accra_metro"], 10, null, false);
    }

    private void AddNurse(
        string id,
        string name,
        string cadre,
        string credentialNumber,
        string status,
        string[] skills,
        double rating,
        string phone,
        string[] serviceIds,
        string[] zones,
        double radius,
        Coordinates? location,
        bool consent)
    {
        _nurseRatingCounts[id] = 1;
        var availability = new NurseAvailability(id, location is null ? "OFFLINE" : "ONLINE_NOW", zones, radius, serviceIds, consent, DateTimeOffset.UtcNow);
        _nurses[id] = new NurseProfile(
            id, name, cadre, credentialNumber, status, skills, rating, phone,
            [], availability, location, DateTimeOffset.UtcNow);
    }

    private sealed record ServiceDefinition(string Name, int BaseAmountMinor, int DurationMinutes, string RequiredSkill);
}
