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
    public void OnlyOneNurseCanAcceptAnOfferRound()
    {
        var (store, booking, offer) = CreateAssignedBooking();
        var losingOffer = Assert.Single(store.GetNurseOffers("nurse-kwame-02"));

        var secondAcceptance = Assert.Throws<DispatchException>(() =>
            store.AcceptOffer(losingOffer.OfferId, "nurse-kwame-02", null));

        Assert.Equal("OFFER_CLOSED", secondAcceptance.Code);
        Assert.Equal("nurse-florence-01", store.GetBooking(booking.Id).AssignedNurseId);
        Assert.Equal("nurse-florence-01", store.GetBooking(booking.Id).AssignedNurseId);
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
