using Nurses.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using MessagePack;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Nurses.Api.Streaming;
using Nurses.Api.Streaming.Contracts;
using Nurses.Api.Streaming.Dispatching;
using Nurses.Api.Streaming.Infrastructure;
using Nurses.Api.Streaming.Validation;
using System.Security.Claims;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Nurses.Api.Persistence;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StackExchange.Redis;
using Guaver.Core.Application.Abstractions;

var builder = WebApplication.CreateBuilder(args);
if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The migration API is development-only while booking state, authorization coverage, durable dispatch, and payment integration remain incomplete.");
}

builder.Services.AddSingleton<DispatchStore>();
builder.Services.AddControllers();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<NurseLocationUpdateValidator>();
builder.Services.AddSingleton<ShiftRequestValidator>();
builder.Services.AddSingleton<INurseLocationPersistenceQueue, NurseLocationPersistenceQueue>();
builder.Services.AddSingleton<IShiftDispatchQueue, ShiftDispatchQueue>();

var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("ConnectionStrings:Redis must be configured.");
var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres must be configured.");
builder.Services.AddDbContext<NurseProfileDbContext>(options => options.UseNpgsql(postgresConnectionString));

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = redisConnectionString;
    options.InstanceName = "nurses:";
});
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(redisConnectionString));
builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(postgresConnectionString).Build());
builder.Services.AddSingleton<IBookingOfferLock, RedisBookingOfferLock>();
builder.Services.AddScoped<INurseRepository, PostgresNurseRepository>();
builder.Services.AddSingleton<INurseLocationCache, RedisNurseLocationCache>();
builder.Services.AddSingleton<INurseAvailabilityCache, RedisNurseAvailabilityCache>();
builder.Services.AddSingleton<IActiveConnectionRegistry, RedisActiveConnectionRegistry>();
builder.Services.AddSingleton<INurseLocationRepository, PostgresNurseLocationRepository>();
builder.Services.AddSingleton<ShiftMatchProcessor>();
builder.Services.AddHostedService<NurseLocationPersistenceWorker>();
builder.Services.AddHostedService<ShiftDispatchWorker>();
builder.Services.AddHostedService<BookingDispatchWorker>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var authority = builder.Configuration["Authentication:Authority"];
        var audience = builder.Configuration["Authentication:Audience"];
        if (!string.IsNullOrWhiteSpace(authority))
        {
            options.Authority = authority;
        }
        if (!string.IsNullOrWhiteSpace(audience))
        {
            options.Audience = audience;
        }

        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs/tracking"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Nurse", policy => policy.RequireRole("Nurse"));
    options.AddPolicy("Dispatcher", policy => policy.RequireRole("Dispatcher", "Operations"));
});
builder.Services
    .AddSignalR()
    .AddMessagePackProtocol(options =>
    {
        options.SerializerOptions = MessagePackSerializerOptions.Standard
            .WithSecurity(MessagePackSecurity.UntrustedData);
    })
    .AddStackExchangeRedis(redisConnectionString);

var app = builder.Build();
await using (var migrationScope = app.Services.CreateAsyncScope())
{
    var database = migrationScope.ServiceProvider.GetRequiredService<NurseProfileDbContext>();
    await database.Database.MigrateAsync();
    var dispatchStore = migrationScope.ServiceProvider.GetRequiredService<DispatchStore>();
    var profiles = await database.NurseProfiles.AsNoTracking().ToArrayAsync();
    foreach (var profile in profiles)
    {
        dispatchStore.RestoreNurseProfile(profile);
    }
}

static string GetAuthenticatedSubject(ClaimsPrincipal user) =>
    user.FindFirst("sub")?.Value ??
    user.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
    string.Empty;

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

app.UseAuthentication();
app.UseAuthorization();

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

app.MapControllers();

app.MapPost("/v1/care-requests/quote", (QuoteRequest request, DispatchStore store) =>
    Results.Ok(store.CreateQuote(request)));

app.MapPost("/v1/care-requests", async (
    CareRequest request,
    HttpRequest httpRequest,
    DispatchStore store,
    IHubContext<TrackingHub> hubContext,
    INurseLocationRepository locationRepository,
    IBookingOfferLock offerLock,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var created = store.CreateCareRequest(
        request,
        httpRequest.Headers["idempotency-key"].ToString(),
        deferMatching: true);
    var matchingRequest = new ShiftRequest(
        created.Booking.Id,
        new GeoCoordinate(request.Location.Latitude, request.Location.Longitude),
        store.GetRequiredSpecialty(request.ServiceId));
    var closestNurses = await locationRepository.FindNearbyAsync(matchingRequest, 15_000, cancellationToken);
    var dispatchRound = closestNurses.Count == 0
        ? created.Round
        : store.CreateFirstOfferForNurse(
            created.Booking.Id,
            closestNurses[0].NurseId,
            closestNurses[0].DistanceMeters);
    var bookingKey = Guid.Parse(created.Booking.Id);
    if (await database.Bookings.FindAsync([bookingKey], cancellationToken) is null)
    {
        database.Bookings.Add(new BookingRecord
        {
            BookingId = bookingKey,
            Status = BookingStatus.Dispatched,
            RatingTokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(created.Booking.RatingToken))),
            CreatedAt = created.Booking.CreatedAt
        });
        await database.SaveChangesAsync(cancellationToken);
    }
    var firstOffer = dispatchRound.Offers.SingleOrDefault();
    if (firstOffer is not null)
    {
        var ttl = firstOffer.ExpiresAt - DateTimeOffset.UtcNow;
        var lockAcquired = ttl > TimeSpan.Zero && await offerLock.TryAcquireAsync(
            created.Booking.Id,
            firstOffer.OfferId,
            ttl);
        if (lockAcquired)
        {
            await hubContext.Clients
                .Group(TrackingHub.NurseGroup(firstOffer.NurseId))
                .SendAsync(
                    "BookingOffer",
                    JsonSerializer.Serialize(firstOffer, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                    cancellationToken);
        }
    }
    return Results.Created($"/v1/bookings/{created.Booking.Id}", new
    {
        bookingId = created.Booking.Id,
        status = created.Booking.Status,
        version = created.Booking.Version,
        createdAt = created.Booking.CreatedAt,
        ratingToken = created.Booking.RatingToken,
        roundId = dispatchRound.Id
    });
});

app.MapGet("/v1/nurses/me/offers", (ClaimsPrincipal user, DispatchStore store) =>
    Results.Ok(store.GetNurseOffers(GetAuthenticatedSubject(user))))
    .RequireAuthorization("Nurse");

app.MapGet("/v1/nurses/me/profile", async (
    ClaimsPrincipal user,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var nurseId = GetAuthenticatedSubject(user);
    var profile = await database.NurseProfiles.AsNoTracking()
        .SingleOrDefaultAsync(candidate => candidate.NurseId == nurseId, cancellationToken);
    if (profile is not null) store.RestoreNurseProfile(profile);
    return Results.Ok(store.GetNurseProfile(nurseId));
})
    .RequireAuthorization("Nurse");

app.MapPost("/v1/nurses/me/signup", async (
    ClaimsPrincipal user,
    NurseSignupRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var nurseId = GetAuthenticatedSubject(user);
    var profile = store.RegisterNurse(nurseId, request);
    database.NurseProfiles.Add(new Nurses.Api.Persistence.NurseProfile
    {
        NurseId = nurseId,
        DisplayName = profile.DisplayName,
        Cadre = profile.Cadre,
        CredentialNumber = profile.CredentialNumber,
        Phone = profile.Phone,
        FullName = profile.DisplayName,
        VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Pending,
        IsAvailable = false,
        RequiredSpecialties = profile.Skills,
        UpdatedAt = DateTimeOffset.UtcNow
    });
    await database.SaveChangesAsync(cancellationToken);
    return Results.Created($"/v1/nurses/me", new { profile.Id, verificationStatus = "Pending", isAvailable = false });
}).RequireAuthorization("Nurse");

app.MapPut("/v1/nurses/me/availability", async (
    ClaimsPrincipal user,
    AvailabilityUpdate update,
    DispatchStore store,
    INurseAvailabilityCache availabilityCache,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var nurseId = GetAuthenticatedSubject(user);
    var availability = store.UpdateAvailability(nurseId, update);
    var rating = store.GetNurseRatingState(nurseId);
    var profile = await database.NurseProfiles.FindAsync([nurseId], cancellationToken);
    if (profile is null)
    {
        profile = new Nurses.Api.Persistence.NurseProfile
        {
            NurseId = nurseId,
            DisplayName = store.GetNurseProfile(nurseId).DisplayName,
            Cadre = store.GetNurseProfile(nurseId).Cadre,
            CredentialNumber = store.GetNurseProfile(nurseId).CredentialNumber,
            Phone = store.GetNurseProfile(nurseId).Phone,
            VerificationStatus = store.IsNurseApproved(nurseId)
                ? Nurses.Api.Persistence.VerificationStatus.Approved
                : Nurses.Api.Persistence.VerificationStatus.Pending,
            RequiredSpecialties = store.GetNurseSkills(nurseId),
            AverageRating = rating.Average,
            RatingCount = rating.Count
        };
        database.NurseProfiles.Add(profile);
    }
    profile.RequiredSpecialties = store.GetNurseSkills(nurseId);
    profile.IsAvailable = update.Mode == "ONLINE_NOW";
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    if (update.Mode == "ONLINE_NOW")
    {
        await availabilityCache.MarkAvailableAsync(nurseId, cancellationToken);
        return Results.Ok(availability);
    }
    await availabilityCache.MarkUnavailableAsync(nurseId, cancellationToken);
    return Results.Ok(availability);
})
    .RequireAuthorization("Nurse");

app.MapPost("/v1/offers/{offerId}/accept", async (
    string offerId,
    ClaimsPrincipal user,
    HttpRequest httpRequest,
    DispatchStore store,
    NurseProfileDbContext database,
    IBookingOfferLock offerLock) =>
{
    var offer = store.GetOffer(offerId);
    var result = store.AcceptOffer(
        offerId,
        GetAuthenticatedSubject(user),
        httpRequest.Headers["idempotency-key"].ToString());
    var booking = await database.Bookings.FindAsync([Guid.Parse(offer.BookingId)]);
    if (booking is not null)
    {
        booking.NurseId = offer.NurseId;
        await database.SaveChangesAsync();
    }
    await offerLock.ReleaseAsync(offer.BookingId, offer.OfferId);
    return Results.Ok(result);
})
    .RequireAuthorization("Nurse");

app.MapPost("/v1/offers/{offerId}/decline", (
    string offerId,
    ClaimsPrincipal user,
    DeclineRequest request,
    DispatchStore store) =>
    Results.Ok(store.DeclineOffer(offerId, GetAuthenticatedSubject(user), request.ReasonCode)))
    .RequireAuthorization("Nurse");

app.MapGet("/v1/bookings", (DispatchStore store) => Results.Ok(store.GetAllBookings()));
app.MapGet("/v1/bookings/{id}", (string id, DispatchStore store) => Results.Ok(store.GetBooking(id)));
app.MapPost("/v1/bookings/{id}/cancel", (
    string id,
    CancelRequest request,
    DispatchStore store) => Results.Ok(store.CancelBooking(id, request.Reason)));
app.MapPost("/v1/bookings/{id}/check-in", async (
    string id,
    ClaimsPrincipal user,
    CheckInRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var booking = store.CheckIn(id, GetAuthenticatedSubject(user), request.Pin);
    var record = await database.Bookings.FindAsync([Guid.Parse(id)], cancellationToken);
    if (record is not null)
    {
        record.Status = BookingStatus.CheckedIn;
        await database.SaveChangesAsync(cancellationToken);
    }
    return Results.Ok(booking);
})
    .RequireAuthorization("Nurse");
app.MapPost("/v1/bookings/{id}/check-out", async (
    string id,
    ClaimsPrincipal user,
    ClinicalChecklist request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var booking = store.CheckOut(id, GetAuthenticatedSubject(user), request);
    var record = await database.Bookings.FindAsync([Guid.Parse(id)], cancellationToken);
    if (record is not null)
    {
        record.Status = BookingStatus.Completed;
        record.CompletedAt = booking.CheckedOutAt;
        await database.SaveChangesAsync(cancellationToken);
    }
    return Results.Ok(booking);
})
    .RequireAuthorization("Nurse");

app.MapPost("/v1/bookings/{id}/complete-and-rate", async (
    string id,
    CompleteJobAndRateRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var result = store.CompleteJobAndRate(
        id,
        request.RatingToken,
        "booking-holder",
        request.RatingStars,
        request.ReviewText);
    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
    var updated = await database.Database.ExecuteSqlInterpolatedAsync($"""
        WITH rated_booking AS (
            UPDATE bookings
            SET rating_stars = {request.RatingStars}, review_text = {request.ReviewText}, rating_token_hash = NULL
            WHERE booking_id = {Guid.Parse(id)} AND status = 3 AND rating_stars IS NULL
              AND rating_token_hash = {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.RatingToken)))}
            RETURNING nurse_id
        )
        INSERT INTO nurse_profiles (nurse_id, verification_status, is_available, average_rating, rating_count, updated_at)
        SELECT nurse_id, 1, false, {request.RatingStars}, 1, now()
        FROM rated_booking
        ON CONFLICT (nurse_id) DO UPDATE
        SET average_rating = ((nurse_profiles.average_rating * nurse_profiles.rating_count) + EXCLUDED.average_rating)
                             / (nurse_profiles.rating_count + 1),
            rating_count = nurse_profiles.rating_count + 1,
            updated_at = now()
        """, cancellationToken);
    if (updated != 1)
    {
        throw new DispatchException(409, "BOOKING_ALREADY_RATED", "The completed booking could not be rated again.");
    }
    await transaction.CommitAsync(cancellationToken);
    return Results.Ok(result);
});

app.MapPost("/v1/bookings/{id}/rate-client", async (
    string id,
    ClaimsPrincipal user,
    RateClientRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var nurseId = GetAuthenticatedSubject(user);
    var booking = store.RateClient(id, nurseId, request.RatingStars, request.ReviewText);
    var updated = await database.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE bookings
        SET nurse_rating_stars = {request.RatingStars}, nurse_review_text = {request.ReviewText}
        WHERE booking_id = {Guid.Parse(id)} AND nurse_id = {nurseId}
          AND status = 3 AND nurse_rating_stars IS NULL
        """, cancellationToken);
    if (updated != 1)
    {
        throw new DispatchException(409, "CLIENT_ALREADY_RATED", "This client has already been rated for the visit.");
    }
    return Results.Ok(booking);
}).RequireAuthorization("Nurse");

app.MapGet("/v1/admin/nurses/pending", (DispatchStore store) => Results.Ok(store.GetPendingNurses()))
    .RequireAuthorization("Dispatcher");
app.MapPost("/v1/admin/nurses/{id}/approve", async (
    string id,
    ReviewRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var approved = store.ApproveNurse(id, request.Reviewer);
    var rating = store.GetNurseRatingState(id);
    var profile = await database.NurseProfiles.FindAsync([id], cancellationToken);
    if (profile is null)
    {
        var nurse = store.GetNurseProfile(id);
        profile = new Nurses.Api.Persistence.NurseProfile
        {
            NurseId = id,
            DisplayName = nurse.DisplayName,
            Cadre = nurse.Cadre,
            CredentialNumber = nurse.CredentialNumber,
            Phone = nurse.Phone,
            RequiredSpecialties = nurse.Skills
        };
        database.NurseProfiles.Add(profile);
    }
    profile.VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Approved;
    profile.RequiredSpecialties = store.GetNurseSkills(id);
    profile.AverageRating = rating.Average;
    profile.RatingCount = rating.Count;
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    return Results.Ok(approved);
}).RequireAuthorization("Dispatcher");
app.MapPost("/v1/admin/nurses/{id}/reject", async (
    string id,
    RejectRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var rejected = store.RejectNurse(id, request.Reviewer, request.Reason);
    var profile = await database.NurseProfiles.FindAsync([id], cancellationToken);
    if (profile is null)
    {
        var nurse = store.GetNurseProfile(id);
        profile = new Nurses.Api.Persistence.NurseProfile
        {
            NurseId = id,
            DisplayName = nurse.DisplayName,
            Cadre = nurse.Cadre,
            CredentialNumber = nurse.CredentialNumber,
            Phone = nurse.Phone,
            RequiredSpecialties = nurse.Skills
        };
        database.NurseProfiles.Add(profile);
    }
    profile.VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Rejected;
    profile.IsAvailable = false;
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    return Results.Ok(rejected);
}).RequireAuthorization("Dispatcher");
app.MapGet("/v1/admin/payments", (DispatchStore store) => Results.Ok(store.GetPayments()))
    .RequireAuthorization("Dispatcher");
app.MapGet("/v1/admin/incidents", (DispatchStore store) => Results.Ok(store.GetIncidents()))
    .RequireAuthorization("Dispatcher");

app.MapHub<TrackingHub>("/hubs/tracking").RequireAuthorization();

app.MapPost("/v1/shifts/dispatch", async (
    ShiftDispatchCommand command,
    ShiftRequestValidator validator,
    IShiftDispatchQueue queue,
    CancellationToken cancellationToken) =>
{
    var validationError = validator.Validate(command.Shift);
    if (validationError is not null)
    {
        return Results.BadRequest(new { error = validationError });
    }
    if (command.RadiusMeters is < 100 or > 50_000)
    {
        return Results.BadRequest(new { error = "INVALID_RADIUS" });
    }

    await queue.EnqueueAsync(command, cancellationToken);
    return Results.Accepted();
}).RequireAuthorization("Dispatcher");

app.Run();
