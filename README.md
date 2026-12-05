# Uber for Nurses Ghana

A two-sided mobile marketplace for booking vetted nurses for scheduled, non-emergency home care in Ghana.

Families can discover services and request care, nurses can manage availability and respond to nearby booking offers, and operations staff can monitor dispatch, review credentials, and manage the marketplace.

## Project Status

This repository contains an MVP implementation under active development.

The primary implementation is the **ASP.NET Core + Flutter + PostgreSQL/PostGIS** stack:

- .NET 10 backend and worker
- Flutter applications for clients and nurses
- Blazor operations dashboard
- PostgreSQL/PostGIS and Redis
- SignalR for real-time communication
- MessagePack-encoded nurse location updates

A separate TypeScript implementation is retained for API parity and reference.

## Features

### Family / Client

- Request a home-care booking
- Receive transparent care quotes
- Track booking status
- See assigned nurse information
- Verify nurse arrival with a 4-digit visit PIN
- Mobile-first Android and Flutter Web experience

### Nurse

- Manage professional availability
- Send location presence updates
- Receive nearby booking offers
- Accept or decline offers
- Complete nurse check-in and check-out workflows
- Navigate scheduled or active visits

### Operations

- Review nurse credentials
- Monitor live dispatch
- View active bookings and offers
- Manage operational and financial workflows
- Inspect service and marketplace state

## Architecture

```text
Client Flutter app ──┐
                    ├── ASP.NET Core API ── PostgreSQL/PostGIS
Nurse Flutter app ──┤         │
                    │         ├── Redis
Blazor operations ──┘         └── SignalR / WebSocket updates
                                      │
                                      └── .NET worker
```

The system separates the family, nurse, operations, API, and worker responsibilities while sharing the same PostgreSQL-backed booking model.

## Repository Structure

```text
apps/
├── dotnet/
│   ├── Nurses.Api          # ASP.NET Core API and SignalR tracking hub
│   ├── Nurses.Operations   # Blazor operations dashboard
│   ├── Nurses.Worker       # Background worker
│   ├── Nurses.Api.Tests    # Backend tests
│   └── UberForNurses.sln
├── client-flutter/         # Family/client mobile application
├── nurse-flutter/          # Nurse partner mobile application
├── flutter_shared/         # Shared Flutter code
├── api/                    # TypeScript/NestJS parity implementation
├── client-mobile/          # Expo family application
├── nurse-mobile/           # Expo nurse application
├── ops-web/                # Next.js operations console
└── worker/                 # TypeScript background worker

packages/
└── contracts/              # Shared TypeScript contracts

docs/
├── api/                    # API and dispatch contracts
└── ...                     # Product and system documentation

docker-compose.yml          # PostgreSQL/PostGIS, Redis, and API containers
SYSTEM_DESIGN.md            # Product scope and system architecture
Tracks.md                   # Development roadmap
```

## Technology Stack

### Primary Stack

- **Backend:** ASP.NET Core 10, C#
- **Mobile:** Flutter and Dart
- **Operations:** Blazor
- **Database:** PostgreSQL 16 with PostGIS
- **Cache:** Redis 7
- **Realtime:** ASP.NET Core SignalR
- **Location transport:** MessagePack over SignalR
- **Infrastructure:** Docker Compose
- **Testing:** .NET test projects

### TypeScript Parity Workspace

- NestJS API
- Socket.IO
- Expo / React Native
- Next.js operations console
- pnpm monorepo
- Vitest

## Prerequisites

- Docker Desktop with Docker Compose
- .NET 10 SDK
- Flutter SDK
- Android Studio for Android development
- JDK 17 for Android builds
- Android SDK 36
- pnpm 10 for the TypeScript workspace

## Environment Configuration

Copy the example environment file:

```powershell
Copy-Item .env.example .env
```

Update `.env` and set independent random hexadecimal values for:

```text
POSTGRES_PASSWORD
REDIS_PASSWORD
```

The API container also supports JWT configuration:

```text
JWT_AUTHORITY
JWT_AUDIENCE
```

Both password values should contain at least 32 bytes of random hexadecimal data.

## Run the .NET API Stack

Start PostgreSQL/PostGIS, Redis, and the ASP.NET Core API:

```powershell
docker compose up --build --detach
docker compose ps
```

Verify the API:

```powershell
Invoke-WebRequest http://localhost:5262/health
```

Local service ports:

| Service | URL |
|---|---|
| API | `http://localhost:5262` |
| PostgreSQL | `127.0.0.1:5432` |
| Redis | `127.0.0.1:6379` |

PostgreSQL and Redis data are stored in the ignored `.local` directory.

## Run the Flutter Applications

### Client application

```powershell
Set-Location apps/client-flutter
flutter pub get
flutter run -d chrome --dart-define=API_BASE_URL=http://localhost:5262
```

For an Android emulator, use:

```text
http://10.0.2.2:5262
```

### Nurse application

```powershell
Set-Location apps/nurse-flutter
flutter pub get
flutter run -d chrome --dart-define=API_BASE_URL=http://localhost:5262
```

## Run the .NET Tests

```bash
dotnet test apps/dotnet/UberForNurses.sln
```

## Run the TypeScript Workspace

Install dependencies:

```bash
pnpm install
```

Start individual applications:

```bash
pnpm dev:api
pnpm dev:client
pnpm dev:nurse
pnpm dev:ops
pnpm dev:worker
```

Default URLs:

| Application | URL |
|---|---|
| NestJS API | `http://localhost:3000` |
| Operations web | `http://localhost:3001` |

Run workspace checks:

```bash
pnpm test
pnpm typecheck
pnpm build
```

## Android SDK 36 Setup

Install JDK 17:

```powershell
winget install --id EclipseAdoptium.Temurin.17.JDK --exact
```

Locate the installed JDK and configure Flutter:

```powershell
$jdk = Get-ChildItem "$env:ProgramFiles\Eclipse Adoptium" -Directory |
  Where-Object { $_.Name -like 'jdk-17*' } |
  Sort-Object Name -Descending |
  Select-Object -First 1

$flutter = Join-Path $env:LOCALAPPDATA 'Programs\flutter\bin\flutter.bat'
& $flutter config --jdk-dir $jdk.FullName
& $flutter config --android-sdk "$env:LOCALAPPDATA\Android\Sdk"
```

Install Android SDK 36:

```powershell
$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$sdkManager = Join-Path $sdk 'cmdline-tools\latest\bin\sdkmanager.bat'

& $sdkManager "--sdk_root=$sdk" 'platforms;android-36'
& $sdkManager "--sdk_root=$sdk" 'build-tools;36.0.0'
& $sdkManager "--sdk_root=$sdk" 'platform-tools'
& $flutter doctor --android-licenses
& $flutter doctor -v
```

The Android projects use Kotlin DSL, compile and target SDK 36, and minimum SDK 23.

## API and Dispatch Contracts

Dispatch behavior, booking states, offer lifecycle, and endpoint contracts are documented in:

- [Dispatch API Contracts](docs/api/dispatch-contracts.md)
- [System Design](SYSTEM_DESIGN.md)
- [Development Tracks](Tracks.md)

## Authentication

The Flutter applications expect a valid identity-provider JWT containing:

- `sub` — nurse or user identifier
- `Nurse` role claim for nurse-only endpoints
- An unexpired access token

After successful identity-provider sign-in, call `AuthSessionStore.saveAccessToken` with the access token.

## Important Safety Scope

This project is a software MVP for a home-care marketplace. It is not a production clinical system until the following are confirmed:

- Ghana nursing, healthcare, and marketplace regulations
- Nurse registration and credential verification processes
- Clinical scope and safeguarding policies
- Data protection and patient data handling requirements
- Payment, payout, refund, and reconciliation behavior
- Emergency and incident response procedures
- Insurance, liability, and responsible clinical governance

The MVP should not be presented as emergency medical dispatch or clinical triage software.
