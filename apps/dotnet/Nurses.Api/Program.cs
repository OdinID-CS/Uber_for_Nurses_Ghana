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

var builder = WebApplication.CreateBuilder(args);
if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("The migration API is development-only while booking state, authorization coverage, durable dispatch, and payment integration remain incomplete.");
}

builder.Services.AddSingleton<DispatchStore>();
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
builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(postgresConnectionString).Build());
builder.Services.AddSingleton<INurseLocationCache, RedisNurseLocationCache>();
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

app.MapPost("/v1/care-requests/quote", (QuoteRequest request, DispatchStore store) =>
    Results.Ok(store.CreateQuote(request)));

app.MapPost("/v1/care-requests", async (
    CareRequest request,
    HttpRequest httpRequest,
    DispatchStore store,
    IHubContext<TrackingHub> hubContext,
    NurseProfileDbContext database,
    IDistributedCache cache,
    CancellationToken cancellationToken) =>
{
    var created = store.CreateCareRequest(request, httpRequest.Headers["idempotency-key"].ToString());
    var bookingKey = Guid.Parse(created.Booking.Id);
    if (await database.Bookings.FindAsync([bookingKey], cancellationToken) is null)
    {
        database.Bookings.Add(new BookingRecord
        {
            BookingId = bookingKey,
            Status = BookingStatus.Dispatched,
            CreatedAt = created.Booking.CreatedAt
        });
        await database.SaveChangesAsync(cancellationToken);
    }
    var firstOffer = created.Round.Offers.SingleOrDefault();
    if (firstOffer is not null)
    {
        await cache.SetStringAsync(
            $"booking-offer-lock:{created.Booking.Id}",
            firstOffer.OfferId,
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) },
            cancellationToken);
        await hubContext.Clients
            .Group(TrackingHub.NurseGroup(firstOffer.NurseId))
            .SendAsync("BookingOffer", firstOffer, cancellationToken);
    }
    return Results.Created($"/v1/bookings/{created.Booking.Id}", new
    {
        bookingId = created.Booking.Id,
        status = created.Booking.Status,
        version = created.Booking.Version,
        createdAt = created.Booking.CreatedAt,
        roundId = created.Round.Id
    });
});

app.MapGet("/v1/nurses/me/offers", (ClaimsPrincipal user, DispatchStore store) =>
    Results.Ok(store.GetNurseOffers(GetAuthenticatedSubject(user))))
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
        VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Pending,
        IsAvailable = false,
        UpdatedAt = DateTimeOffset.UtcNow
    });
    await database.SaveChangesAsync(cancellationToken);
    return Results.Created($"/v1/nurses/me", new { profile.Id, verificationStatus = "Pending", isAvailable = false });
}).RequireAuthorization("Nurse");

app.MapPut("/v1/nurses/me/availability", async (
    ClaimsPrincipal user,
    AvailabilityUpdate update,
    DispatchStore store,
    IDistributedCache cache,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var nurseId = GetAuthenticatedSubject(user);
    var availability = store.UpdateAvailability(nurseId, update);
    var profile = await database.NurseProfiles.FindAsync([nurseId], cancellationToken);
    if (profile is null)
    {
        profile = new Nurses.Api.Persistence.NurseProfile
        {
            NurseId = nurseId,
            VerificationStatus = store.IsNurseApproved(nurseId)
                ? Nurses.Api.Persistence.VerificationStatus.Approved
                : Nurses.Api.Persistence.VerificationStatus.Pending
        };
        database.NurseProfiles.Add(profile);
    }
    profile.IsAvailable = update.Mode == "ONLINE_NOW";
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    var key = $"nurse-active-session:{nurseId}";
    if (update.Mode == "ONLINE_NOW")
    {
        return CacheAndRespondAsync();
    }

    return RemoveAndRespondAsync();

    async Task<IResult> CacheAndRespondAsync()
    {
        await cache.SetStringAsync(key, "available", new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2)
        }, cancellationToken);
        return Results.Ok(availability);
    }

    async Task<IResult> RemoveAndRespondAsync()
    {
        await cache.RemoveAsync(key, cancellationToken);
        return Results.Ok(availability);
    }
})
    .RequireAuthorization("Nurse");

app.MapPost("/v1/offers/{offerId}/accept", async (
    string offerId,
    ClaimsPrincipal user,
    HttpRequest httpRequest,
    DispatchStore store,
    NurseProfileDbContext database,
    IDistributedCache cache) =>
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
    await cache.RemoveAsync($"booking-offer-lock:{offer.BookingId}");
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
    ClaimsPrincipal user,
    CompleteJobAndRateRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var result = store.CompleteJobAndRate(
        id,
        GetAuthenticatedSubject(user),
        request.RatingStars,
        request.ReviewText);
    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
    var updated = await database.Database.ExecuteSqlInterpolatedAsync($"""
        WITH rated_booking AS (
            UPDATE bookings
            SET rating_stars = {request.RatingStars}, review_text = {request.ReviewText}
            WHERE booking_id = {Guid.Parse(id)} AND status = 3 AND rating_stars IS NULL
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
})
    .RequireAuthorization();

app.MapGet("/v1/admin/nurses/pending", (DispatchStore store) => Results.Ok(store.GetPendingNurses()));
app.MapPost("/v1/admin/nurses/{id}/approve", async (
    string id,
    ReviewRequest request,
    DispatchStore store,
    NurseProfileDbContext database,
    CancellationToken cancellationToken) =>
{
    var approved = store.ApproveNurse(id, request.Reviewer);
    var profile = await database.NurseProfiles.FindAsync([id], cancellationToken);
    if (profile is null)
    {
        profile = new Nurses.Api.Persistence.NurseProfile { NurseId = id };
        database.NurseProfiles.Add(profile);
    }
    profile.VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Approved;
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    return Results.Ok(approved);
});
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
        profile = new Nurses.Api.Persistence.NurseProfile { NurseId = id };
        database.NurseProfiles.Add(profile);
    }
    profile.VerificationStatus = Nurses.Api.Persistence.VerificationStatus.Rejected;
    profile.IsAvailable = false;
    profile.UpdatedAt = DateTimeOffset.UtcNow;
    await database.SaveChangesAsync(cancellationToken);
    return Results.Ok(rejected);
});
app.MapGet("/v1/admin/payments", (DispatchStore store) => Results.Ok(store.GetPayments()));
app.MapGet("/v1/admin/incidents", (DispatchStore store) => Results.Ok(store.GetIncidents()));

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
