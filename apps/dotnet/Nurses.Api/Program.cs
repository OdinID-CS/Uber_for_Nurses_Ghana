using Nurses.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<DispatchStore>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (DispatchException exception)
    {
        context.Response.StatusCode = exception.StatusCode;
        await context.Response.WriteAsJsonAsync(new
        {
            statusCode = exception.StatusCode,
            error = exception.Code,
            message = exception.Message
        });
    }
});

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "uber-for-nurses-api",
    timestamp = DateTimeOffset.UtcNow
}));
app.MapGet("/v1/health", () => Results.Ok(new
{
    status = "ok",
    service = "uber-for-nurses-api",
    timestamp = DateTimeOffset.UtcNow
}));

app.MapPost("/v1/care-requests/quote", (QuoteRequest request, DispatchStore store) =>
    Results.Ok(store.CreateQuote(request)));

app.MapPost("/v1/care-requests", (CareRequest request, HttpRequest httpRequest, DispatchStore store) =>
{
    var created = store.CreateCareRequest(request, httpRequest.Headers["idempotency-key"].ToString());
    return Results.Created($"/v1/bookings/{created.Booking.Id}", new
    {
        bookingId = created.Booking.Id,
        status = created.Booking.Status,
        version = created.Booking.Version,
        createdAt = created.Booking.CreatedAt,
        roundId = created.Round.Id
    });
});

app.MapGet("/v1/nurses/me/offers", (HttpRequest request, DispatchStore store) =>
    Results.Ok(store.GetNurseOffers(request.Headers["x-nurse-id"].ToString())));

app.MapPut("/v1/nurses/me/availability", (
    HttpRequest httpRequest,
    AvailabilityUpdate update,
    DispatchStore store) =>
    Results.Ok(store.UpdateAvailability(httpRequest.Headers["x-nurse-id"].ToString(), update)));

app.MapPost("/v1/offers/{offerId}/accept", (
    string offerId,
    HttpRequest httpRequest,
    DispatchStore store) =>
    Results.Ok(store.AcceptOffer(
        offerId,
        httpRequest.Headers["x-nurse-id"].ToString(),
        httpRequest.Headers["idempotency-key"].ToString())));

app.MapPost("/v1/offers/{offerId}/decline", (
    string offerId,
    HttpRequest httpRequest,
    DeclineRequest request,
    DispatchStore store) =>
    Results.Ok(store.DeclineOffer(offerId, httpRequest.Headers["x-nurse-id"].ToString(), request.ReasonCode)));

app.MapGet("/v1/bookings", (DispatchStore store) => Results.Ok(store.GetAllBookings()));
app.MapGet("/v1/bookings/{id}", (string id, DispatchStore store) => Results.Ok(store.GetBooking(id)));
app.MapPost("/v1/bookings/{id}/cancel", (
    string id,
    CancelRequest request,
    DispatchStore store) => Results.Ok(store.CancelBooking(id, request.Reason)));
app.MapPost("/v1/bookings/{id}/check-in", (
    string id,
    CheckInRequest request,
    DispatchStore store) => Results.Ok(store.CheckIn(id, request.Pin)));
app.MapPost("/v1/bookings/{id}/check-out", (
    string id,
    ClinicalChecklist request,
    DispatchStore store) => Results.Ok(store.CheckOut(id, request)));

app.MapGet("/v1/admin/nurses/pending", (DispatchStore store) => Results.Ok(store.GetPendingNurses()));
app.MapPost("/v1/admin/nurses/{id}/approve", (
    string id,
    ReviewRequest request,
    DispatchStore store) => Results.Ok(store.ApproveNurse(id, request.Reviewer)));
app.MapPost("/v1/admin/nurses/{id}/reject", (
    string id,
    RejectRequest request,
    DispatchStore store) => Results.Ok(store.RejectNurse(id, request.Reviewer, request.Reason)));
app.MapGet("/v1/admin/payments", (DispatchStore store) => Results.Ok(store.GetPayments()));
app.MapGet("/v1/admin/incidents", (DispatchStore store) => Results.Ok(store.GetIncidents()));

app.Run();
