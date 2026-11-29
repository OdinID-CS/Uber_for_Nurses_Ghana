# Uber for Nurses Ghana

Local development workspace for a home-care booking marketplace. See [SYSTEM_DESIGN.md](SYSTEM_DESIGN.md) for product scope and architecture, and [dispatch API contracts](docs/api/dispatch-contracts.md) for initial API behavior.

## Planned apps

- `apps/client-mobile`: family booking app (Expo / React Native)
- `apps/nurse-mobile`: nurse availability and dispatch app (Expo / React Native)
- `apps/api`: NestJS API and realtime gateway
- `apps/ops-web`: internal operations console
- `apps/worker`: background jobs and notifications

## Prerequisites

- Flutter and Dart (see the Android SDK 36 setup below for Android builds)
- .NET 10 SDK
- Docker Desktop with the Compose plugin for the local data/API stack
- Android Studio for Android SDK management and emulators

## Workspace status

The original TypeScript workspace remains available for parity comparison:
- **`apps/api`**: Fully implemented NestJS API matching [dispatch-contracts.md](docs/api/dispatch-contracts.md) (nurses availability, location presence, care quotes, care requests, WebSocket gateway, and atomic first-committed-winner simultaneous offer arbitration).
- **`apps/worker`**: Dedicated background worker service processing 45s offer expirations, cohort radius widening, stale GPS heartbeat reaping, and arrival watchdog alerts.
- **`apps/ops-web`**: Next.js 15 operations console for real-time dispatch monitoring, N&MC credential review workbench, and mobile money financial ledger.
- **`apps/client-mobile`**: Expo Router family booking app with live quote calculations, matching radar, and 4-digit Visit PIN verification.
- **`apps/nurse-mobile`**: Expo Router nurse partner app with live WebSocket offer alerts, 45s countdown timer, client PIN check-in, and clinical checklist check-out.

## Stack migration status

A replacement ASP.NET Core 10 solution and Blazor operations dashboard are under `apps/dotnet`, with Flutter app implementations under `apps/client-flutter` and `apps/nurse-flutter`. The Flutter family app supports quote/request/status polling; the nurse app supports availability, offer polling, accept/decline, PIN check-in, and visit checkout. These are initial feature ports, not parity-complete replacements. Booking/admin state is still in-memory, family/admin endpoints still need full authorization, dispatch queues are process-local, and payments are not integrated. Live nurse location uses SignalR, while offers and booking status still use HTTP polling. Do not use the migration with real patient data or expose it publicly. The existing Expo/Next/Nest apps remain until feature parity is reached.

The .NET API includes an authenticated SignalR tracking hub, MessagePack binary location frames, Redis latest-location and active-connection caches, a PostgreSQL/PostGIS nearby-nurse repository, and bounded in-process channels for location persistence and shift dispatch. The nurse app stores access tokens in secure storage, derives its subject and role claims from the active session, and sends foreground GPS updates while the nurse is online. The family app can use the device's current location with explicit permission or enter coordinates manually. Nurse API actions require a bearer token; the server derives nurse identity from the validated JWT rather than trusting a client-supplied ID. The JWT `sub` and role are only decoded client-side to select the signed-in profile—the API remains the authority for token validation.

The tracking frame is MessagePack-encoded in Dart and sent as a binary argument over SignalR's MessagePack protocol; the hub bounds and decodes that inner frame before validation, persistence, and broadcasting as `ReceiveLocationUpdate`. Clients should invoke `Heartbeat` at least once per minute to refresh the two-minute active-connection TTL. The nurse client sends heartbeats every 45 seconds. The PostGIS schema is in [001_nurse_locations.sql](apps/dotnet/Nurses.Api/Streaming/Infrastructure/001_nurse_locations.sql). Location and shift validation are deterministic data-quality checks, not an AI model. Dispatch queues remain process-local and volatile, booking/admin state remains in-memory, and offer/booking status screens still use HTTP polling because no SignalR offer/status event contract exists yet. The migration API is development-only; do not expose it publicly or use it with real patient data.

### Local PostGIS, Redis, and API stack

Copy `.env.example` to `.env`, replace both local passwords with independent random hexadecimal values (at least 32 bytes each; hexadecimal avoids connection-string delimiters), and start the services from the repository root in PowerShell:

```powershell
Copy-Item .env.example .env
# Edit .env and set POSTGRES_PASSWORD and REDIS_PASSWORD.
docker compose up --build --detach
docker compose ps
Invoke-WebRequest http://localhost:5262/health
```

The API container waits for healthy PostGIS and Redis services. PostgreSQL and Redis data are stored under the ignored `.local` directory; the PostGIS initialization script is applied when the PostgreSQL data directory is first created. Setting `JWT_AUTHORITY` and `JWT_AUDIENCE` in `.env` is required for a real identity provider. The checked-in `.env.example` intentionally does not contain usable credentials. The compose API runs in Development mode to match the current API's explicit development-only guard; this stack is for local work, not production deployment.

After connecting the nurse identity provider, call `AuthSessionStore.saveAccessToken` with its access token after successful sign-in. The app requires an unexpired JWT with `sub` and the `Nurse` role. No sign-in UI or identity-provider integration is included in this migration checkpoint, so nurse actions remain disabled until a provider writes a valid session.

### Flutter and Android SDK 36

Use the local API URL below for Flutter Web. For an Android emulator, use `http://10.0.2.2:5262` instead:

```powershell
$flutter = Join-Path $env:LOCALAPPDATA 'Programs\flutter\bin\flutter.bat'
Set-Location apps\client-flutter
& $flutter pub get
& $flutter run -d chrome --dart-define=API_BASE_URL=http://localhost:5262

Set-Location ..\nurse-flutter
& $flutter pub get
& $flutter run -d chrome --dart-define=API_BASE_URL=http://localhost:5262
```

The Android projects use Kotlin DSL (`build.gradle.kts`), compile/target SDK 36, minimum SDK 23, and Java 17 source/target compatibility. Install and select JDK 17 for Flutter without changing the machine-wide `JAVA_HOME`:

```powershell
winget install --id EclipseAdoptium.Temurin.17.JDK --exact
$jdk = Get-ChildItem "$env:ProgramFiles\Eclipse Adoptium" -Directory |
  Where-Object { $_.Name -like 'jdk-17*' } |
  Sort-Object Name -Descending |
  Select-Object -First 1
if ($null -eq $jdk) { throw 'Eclipse Temurin JDK 17 was not found.' }
$flutter = Join-Path $env:LOCALAPPDATA 'Programs\flutter\bin\flutter.bat'
& $flutter config --jdk-dir $jdk.FullName

$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
& $flutter config --android-sdk $sdk
```

If Android SDK Command-line Tools (latest) is not installed, add it in Android Studio under **Tools > SDK Manager > SDK Tools**. Then install SDK 36 and accept the Android licenses:

```powershell
$sdkManager = Join-Path $sdk 'cmdline-tools\latest\bin\sdkmanager.bat'
& $sdkManager "--sdk_root=$sdk" 'platforms;android-36' 'build-tools;36.0.0' 'platform-tools'
& $flutter doctor --android-licenses
& $flutter doctor -v
```

Validate the current .NET checkpoint with:
```bash
dotnet test apps/dotnet/UberForNurses.sln
```

## Running the apps

Install all dependencies across the monorepo:
```bash
pnpm install
```

### 1. Run the NestJS API
```bash
pnpm dev:api
# Or run built server:
pnpm --filter @nurses/api start
```
Default URL: `http://localhost:3000` (Health endpoints at `/health` and `/v1/health`).

### 2. Run the Client Family Mobile App
```bash
pnpm dev:client
```
Press `a` for Android emulator, `i` for iOS simulator, or scan the QR code using Expo Go.

### 3. Run the Nurse Partner Mobile App
```bash
pnpm dev:nurse
```
Press `a` for Android emulator, `i` for iOS simulator, or scan the QR code using Expo Go.

### 4. Run the Operations Web Console
```bash
pnpm dev:ops
```
Access at `http://localhost:3001`.

### 5. Run the Background Job Worker
```bash
pnpm dev:worker
```

### 6. Verification and quality checks
```bash
# Run all automated tests
pnpm test

# Typecheck all packages
pnpm typecheck

# Build all packages
pnpm build
```
