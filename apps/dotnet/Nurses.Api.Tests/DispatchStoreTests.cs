using Nurses.Api;

namespace Nurses.Api.Tests;

public sealed class DispatchStoreTests
{
    [Fact]
    public void CheckInRequiresTheCorrectVisitPin()
    {
        var (store, booking, offer) = CreateAssignedBooking();

        var missingPin = Assert.Throws<DispatchException>(() =>
            store.CheckIn(booking.Id, "nurse-florence-01", null));
        Assert.Equal(400, missingPin.StatusCode);

        var wrongPin = Assert.Throws<DispatchException>(() =>
            store.CheckIn(booking.Id, "nurse-florence-01", "0000"));
        Assert.Equal("INVALID_PIN", wrongPin.Code);

        var checkedIn = store.CheckIn(booking.Id, "nurse-florence-01", booking.VisitPin);
        Assert.Equal("IN_PROGRESS", checkedIn.Status);
    }

    [Fact]
    public void OnlyTheAssignedNurseCanCheckInOrCompleteAVisit()
    {
        var (store, booking, _) = CreateAssignedBooking();

        var checkIn = Assert.Throws<DispatchException>(() =>
            store.CheckIn(booking.Id, "nurse-kwame-02", booking.VisitPin));
        Assert.Equal("NURSE_NOT_ASSIGNED", checkIn.Code);

        var checkOut = Assert.Throws<DispatchException>(() =>
            store.CheckOut(
                booking.Id,
                "nurse-kwame-02",
                new ClinicalChecklist("Care completed", "Stable", false)));
        Assert.Equal("NURSE_NOT_ASSIGNED", checkOut.Code);
    }

    [Fact]
    public void DispatchRoundOffersOnlyToTheClosestNurse()
    {
        var store = new DispatchStore();
        var quote = store.CreateQuote(NewQuoteRequest());
        var created = store.CreateCareRequest(NewCareRequest(quote.QuoteId), null);

        var offer = Assert.Single(created.Round.Offers);

        Assert.Equal("nurse-florence-01", offer.NurseId);
        Assert.Empty(store.GetNurseOffers("nurse-kwame-02"));
    }

    [Fact]
    public void ExpiredOfferCreatesTransitionForBackgroundRematching()
    {
        var store = new DispatchStore();
        var quote = store.CreateQuote(NewQuoteRequest());
        var created = store.CreateCareRequest(NewCareRequest(quote.QuoteId), null);
        var firstOffer = Assert.Single(created.Round.Offers);

        var transition = Assert.Single(store.AdvanceExpiredOffers(DateTimeOffset.UtcNow.AddSeconds(31)));

        Assert.Equal(created.Booking.Id, transition.BookingId);
        Assert.Equal(firstOffer.NurseId, transition.ExpiredNurseId);
        Assert.Equal(firstOffer.OfferId, transition.ExpiredOfferId);
        Assert.Equal("EXPIRED", Assert.Single(store.GetNurseOffers(firstOffer.NurseId)).Status);
        Assert.NotNull(transition.NextOffer);
        Assert.NotEqual(firstOffer.NurseId, transition.NextOffer!.NurseId);
        Assert.Equal("OPEN", Assert.Single(store.GetNurseOffers(transition.NextOffer.NurseId)).Status);
    }

    [Fact]
    public void CareRequestIdempotencyKeyReturnsTheOriginalBooking()
    {
        var store = new DispatchStore();
        var quote = store.CreateQuote(NewQuoteRequest());
        var request = NewCareRequest(quote.QuoteId);

        var first = store.CreateCareRequest(request, "same-request");
        var retry = store.CreateCareRequest(request, "same-request");

        Assert.Equal(first.Booking.Id, retry.Booking.Id);
    }

    private static (DispatchStore Store, Booking Booking, Offer Offer) CreateAssignedBooking()
    {
        var store = new DispatchStore();
        var quote = store.CreateQuote(NewQuoteRequest());
        var created = store.CreateCareRequest(NewCareRequest(quote.QuoteId), null);
        var offer = Assert.Single(store.GetNurseOffers("nurse-florence-01"));

        store.AcceptOffer(offer.OfferId, "nurse-florence-01", null);

        return (store, created.Booking, offer);
    }

    private static QuoteRequest NewQuoteRequest() => new(
        "home_wound_care",
        DateTimeOffset.UtcNow.AddHours(1),
        new Coordinates(5.5801, -0.1712),
        "Cantonments",
        60);

    private static CareRequest NewCareRequest(string quoteId) => new(
        quoteId,
        "home_wound_care",
        DateTimeOffset.UtcNow.AddHours(1),
        60,
        new Coordinates(5.5801, -0.1712),
        "Private address",
        "Cantonments",
        null,
        null,
        "Test patient",
        "+233200000000");
}
