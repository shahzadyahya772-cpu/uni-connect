# UniConnect

UniConnect is an interest-based collaboration platform for university students. It helps students find teammates for sports, study partners for their courses and peers to swap skills with — and every suggestion explains **why** it was made.

Built as an **OOP Lab project** with **ASP.NET Core MVC (.NET 8)**, **PostgreSQL**, **Entity Framework Core (code-first)**, **ASP.NET Core Identity**, **Razor + Bootstrap 5** and vanilla JavaScript.

---

## Table of contents

- [Features](#features)
- [Screens](#screens)
- [Technology stack](#technology-stack)
- [Getting started](#getting-started)
- [Demo accounts and seeded data](#demo-accounts-and-seeded-data)
- [Matching engine](#matching-engine)
- [Object-oriented design](#object-oriented-design)
- [Business rules and non-functional requirements](#business-rules-and-non-functional-requirements)
- [Project structure](#project-structure)
- [Database and migrations](#database-and-migrations)
- [Tests](#tests)
- [Design decisions and assumptions](#design-decisions-and-assumptions)

---

## Features

- **Accounts & roles** — register / sign in / sign out with ASP.NET Core Identity. Roles: `Student` and `Admin`.
- **Dashboard** — ranked match feed for the signed-in student, groups they belong to with live capacity bars, profile-strength checklist, activity stats and inbound requests.
- **Browse & search** — three tabs (Sports Groups, Study Partners, Skill Exchange) with a left filter panel, keyword search and results that refresh dynamically without leaving the page. Every card shows a plain-English match reason.
- **Groups** — create a sports or study group, browse group details with capacity bar, roster, open slots, pending join requests (owner only), invite a student (owner only), copy share link and report a group. Capacity is enforced in the domain/service layer, not just in the UI.
- **My Groups** — groups you lead and groups you belong to, with capacity indicators and pending-request callouts.
- **Profile** — view your public-facing profile (or another student's), profile-strength meter, interest/skill/subject chips, weekly availability grid, contact-details privacy, connection status and report action. Edit profile with chip editors, live bio counter, photo URL preview and availability grid.
- **Connections** — send study-partner, skill-exchange or sports-teammate requests, accept/decline incoming requests, and see contact emails **only after a request is accepted**.
- **Admin review** — Admin-only review queue for reported students and groups, with status filters (Pending / Approved / Rejected / All) and Approve / Reject actions.
- **Notifications** — navbar bell with unread badge and dropdown summary of pending connection and join requests.

## Screens

| Route | Screen |
|---|---|
| `/` | Public landing page |
| `/Account/Login`, `/Account/Register` | Authentication |
| `/Dashboard` | Student dashboard (matches, groups, stats, profile strength) |
| `/Browse` | Browse & search (`?tab=SportsGroups`, `StudyPartners`, `SkillExchange`) |
| `/Browse/Results` | Partial HTML endpoint used by Browse's `fetch` for dynamic results |
| `/Groups/Mine` | My Groups |
| `/Groups/Details/{id}` | Group detail (capacity bar, roster, open slots, pending requests, invite, share) |
| `/Groups/Create` | Create a sports/study group |
| `/Profile` | Own profile |
| `/Profile/Index/{id}` | Another student's profile (contact details gated) |
| `/Profile/Edit` | Edit profile |
| `/Connections` | Incoming, sent, accepted and declined connections |
| `/Admin` | Admin review queue (Admin role only) |
| `/Account/AccessDenied` | Friendly 403 page |

The shared navbar contains the UniConnect logo, Dashboard, Browse, My Groups, Profile (plus Admin for admins), the notification bell, the avatar/initials badge and Sign out.

## Technology stack

- C# 12 / **.NET 8** (`net8.0`)
- ASP.NET Core **MVC** (controllers + Razor views, not Razor Pages or Blazor)
- **PostgreSQL** via `Npgsql.EntityFrameworkCore.PostgreSQL` 8.0.11
- **EF Core** 8.0.34 code-first migrations
- **ASP.NET Core Identity** 8.0.34 with roles `Student` and `Admin`
- **Bootstrap 5** (local static assets under `wwwroot/lib`) plus a custom indigo/teal design system in `wwwroot/css/site.css`
- Vanilla JavaScript (`wwwroot/js/site.js`) — no SPA framework
- xUnit + EF Core InMemory for unit tests

## Getting started

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (newer SDKs also work if you set `DOTNET_ROLL_FORWARD=Major` when running the `net8.0` projects)
- PostgreSQL 13+ running locally (or any reachable PostgreSQL server)
- `dotnet-ef` is pinned in `dotnet-tools.json` (version 8.0.34); restore it with `dotnet tool restore`

> On Windows PowerShell, prefix commands with `$env:DOTNET_ROLL_FORWARD='Major'` if the machine only has a newer .NET SDK/runtime installed.

### 1. Configure the database

The default connection string in `src/UniConnect.Web/appsettings.json` is:

```
Host=localhost;Port=5432;Database=uniconnect;Username=postgres;Password=postgres
```

Change it to match your PostgreSQL instance. Avoid committing real credentials — use [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) or environment variables:

```powershell
cd src/UniConnect.Web
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=uniconnect;Username=postgres;Password=your-password"
```

The database `uniconnect` must exist (or create it with `createdb -U postgres uniconnect` / pgAdmin). Tables are created by EF Core migrations.

### 2. Restore tools and apply migrations (optional — done automatically on startup)

```powershell
dotnet tool restore
dotnet restore

# Optional manual migration step. The design-time factory reads
# UNICONNECT_DESIGN_CONNECTION if set, otherwise the default localhost:5432 string.
$env:UNICONNECT_DESIGN_CONNECTION="Host=localhost;Port=5432;Database=uniconnect;Username=postgres;Password=postgres"
dotnet ef database update --project src/UniConnect.Infrastructure --startup-project src/UniConnect.Infrastructure
```

When the web app starts, `Program.cs` calls `DbSeeder.SeedAsync`, which applies any pending migrations, ensures the Identity roles and inserts the demo dataset **only if the database is empty**. Restarting the app is safe and does not duplicate data.

### 3. Run the web app

```powershell
dotnet run --project src/UniConnect.Web
```

Then open the URL printed in the console (the `http` launch profile uses `http://localhost:5086`).

To disable automatic seeding, set `Seed:Enabled` to `false` (for example via `appsettings.Development.json`, user secrets or an environment variable `Seed__Enabled=false`).

### 4. Run the tests

```powershell
dotnet test UniConnect.sln
```

Current result: **28 passed, 0 failed** (xUnit, EF Core InMemory provider — no PostgreSQL server needed for the tests).

## Demo accounts and seeded data

All demo students share the password **`Student@123`**. The administrator uses **`Admin@123`**.

| Role | Email | Password |
|---|---|---|
| Student (main demo) | `ahmed@uniconnect.local` | `Student@123` |
| Admin | `admin@uniconnect.local` | `Admin@123` |
| Other students | `sara@`, `ayesha@`, `mahnoor@`, `hamza@`, `bilal@`, `usman@`, `zain@`, `faisal@`, `ali@`, `umar@`, `hassan@`, `fatima@`, `saad@`, `sana@`, `iqra@` `uniconnect.local` | `Student@123` |

Passwords can be overridden with `Seed:StudentPassword` / `Seed:AdminPassword` (or `Seed__StudentPassword` / `Seed__AdminPassword`).

The seeder creates **17 users** (16 students + 1 admin), **7 groups** and **30 accepted memberships**, plus pending requests and reports:

- **UET Tigers Cricket XI** — sports group, **8 / 11 players** (Ahmed is captain/owner), with a pending join request and three open slots.
- **Saturday Cricket Nets** — sports group, 3 / 12 players.
- **Friday Futsal Five** — sports group, **5 / 5 players (full)**, so join requests are blocked.
- **Campus Badminton Club** — sports group, 3 / 8 players.
- **Football Falcons** — sports group, 4 / 11 players.
- **OOP Study Circle** — study group for Object-Oriented Programming, 3 / 6 members (Ahmed is owner).
- **Data Structures Sprint** — study group for Data Structures & Algorithms, 4 / 5 members.

Ahmed's profile is designed to show the matching engine at work:

- Interests: Cricket, Coding, Photography, Film Making
- Offers: **Programming**, Cricket Coaching
- Wants: **Premiere Pro**, Video Editing, Public Speaking

Sara offers **Premiere Pro** and **Video Editing** and wants **Programming** — a seeded **reciprocal skill exchange** pair with Ahmed (Ahmed ⇄ Sara). The seed also includes pending/accepted/declined connection requests and three admin review items (two pending, one already approved).

## Matching engine

`MatchingService` (in `UniConnect.Core`) is pure domain logic with no database or UI dependencies. It ranks peers and groups and always returns a non-empty, human-readable `Reason`, even for a score of 0.

### Student ↔ Student

| Signal | Points |
|---|---|
| Shared interest | +3 per shared interest |
| Shared study subject (same subject + level) | +4 per shared subject |
| Skill exchange (their offered skill is on my wanted list, or my offered skill is on their wanted list) | +4 per matching direction |
| **Reciprocal** skill swap (both directions match) | +3 bonus |
| Shared availability slots | +1 per slot, capped at +3 |

`RankStudents` excludes the current student, already accepted connections and pending requests in either direction; declined requests stay eligible so either side can retry with a fresh request (matching `ConnectionService`). The best-ranked peers appear on the Dashboard and in Browse.

Suggested connection type is derived from the strongest evidence: subject overlap → **Study Partner**, sport/interest overlap → **Sports Teammate**, skill match → **Skill Exchange**.

### Student ↔ Group

| Group kind | Signal | Points |
|---|---|---|
| Sports group | Student interest matches `SportType` | +6 |
| Sports group | Schedule day/slot matches student availability | +1 each, capped at +3 |
| Study group | Subject matches (same name and level) | +6 |
| Study group | Same subject name but a different level | +3 |

Full groups are still returned by the matcher with their full reason and zero open spots, so the UI can display them as closed rather than hiding them.

## Object-oriented design

### Domain model (`src/UniConnect.Core`)

| Concept | Implementation |
|---|---|
| `Student` | Inherits `IdentityUser` (ASP.NET Core Identity) and implements `IMatchable` |
| `Interest`, `Skill`, `StudentSkill`, `StudySubject`, `Availability` | Entities representing the profile graph |
| `StudentSkill.Direction` | `Offered` (can teach) / `Wanted` (wants to learn) |
| `Availability` | `DayOfWeek` × `TimeSlot` (`Morning`, `Afternoon`, `Evening`) |
| `Group` | **Abstract base class** implementing `IJoinable` and `IMatchable`; holds shared capacity logic (`IsFull`, `CanAccept`, `RemainingCapacity`) and abstract polymorphic members (`GroupKind`, `Tag`, `ScheduleSummary`, `LocationSummary`, `CapacityUnit`, `GetOpenSlotLabel`) |
| `SportsGroup : Group` | Adds `SportType`, `Schedule`, `Location`, `NeededRoles`; open-slot labels are derived from needed roles |
| `StudyGroup : Group` | Adds `SubjectId`/`Subject` and `Level`; open-slot label is "Needs a study buddy" |
| `GroupMembership` | Join table with `Role`, `Status` (`Pending`, `Accepted`, `Rejected`), timestamps; unique per (group, student) |
| `ConnectionRequest` | `Type` (`StudyPartner`, `SkillExchange`, `SportsTeammate`), `Status` (`Pending`, `Accepted`, `Declined`), `MatchReason`, sender/recipient; unique per ordered pair |
| `AdminReviewItem` | Report/moderation item with `ReviewStatus`, `ReviewTargetType`, reporter, reason and optional decision metadata |
| `MatchSuggestion` | Computed, non-persisted result object containing score, reason and evidence lists |

### Interfaces

- **`IJoinable`** — capacity contract (`IsFull`, `CanAccept`, `RemainingCapacity`) so membership logic depends on the abstraction, not concrete group subtypes.
- **`IMatchable`** — common identity surface (`MatchKey`, `MatchDisplayName`) for anything the matching engine can rank (students and groups).

### Layer responsibilities

- **`UniConnect.Core`** — entities, enums, interfaces and the pure `MatchingService`.
- **`UniConnect.Infrastructure`** — `ApplicationDbContext`, EF Core configuration/migrations, `DbSeeder`, and transactional business services:
  - `GroupMembershipService` — request to join, accept/decline, invite (all capacity-checked, duplicate-checked, role-checked).
  - `ConnectionService` — send/respond to requests, retry after decline, contact-email gating.
- **`UniConnect.Web`** — thin controllers, view models, query services (`DashboardService`, `BrowseService`, `ProfileService`, `NotificationService`, `ProfileStrengthCalculator`), a view component for the notification bell, Razor views and static assets.
- **`UniConnect.Tests`** — xUnit tests for the matching engine and the two transactional services.

### Key business rules

- **Capacity** — the 12th student cannot join an 11-player cricket group; invites and pending acceptances re-check capacity inside the service. The full Futsal group (5/5) blocks join requests and UI shows it as closed.
- **Duplicate prevention** — a student cannot request the same group twice while pending or already accepted, cannot be invited twice, and cannot create duplicate or self-directed connection requests. Declined/rejected rows are reused for later retries.
- **Owner-only actions** — only a group's owner can accept/decline join requests or invite students. Admin pages require the `Admin` role; students are redirected to `/Account/AccessDenied`.
- **Contact privacy** — another student's email is only shown when an `Accepted` connection exists between the two students (or on your own profile). It never appears in pending or declined states.
- **Antiforgery & validation** — every POST has `AutoValidateAntiforgeryToken` applied globally; forms use data annotations + jQuery unobtrusive client validation with server-side checks as the source of truth.

## Business rules and non-functional requirements

| Requirement | How it is addressed |
|---|---|
| Responsive Bootstrap UI | Bootstrap 5 grid/navbar + custom mobile-first CSS; navbar collapses on small screens with the bell and avatar inside the collapsible panel; Browse filters collapse on mobile |
| Client + server validation | Data annotations on view models/entities, jQuery unobtrusive validation, server `ModelState` checks, HTML5 constraints |
| Persistence | PostgreSQL via EF Core; migrations checked into source; Identity tables + domain tables |
| Thin controllers / services | Controllers delegate business rules to `GroupMembershipService`, `ConnectionService` and query services; `MatchingService` is isolated and unit-tested |
| Authorization | `[Authorize]` on student controllers, `[Authorize(Roles = "Admin")]` on `AdminController`, ownership checks in services |
| Contact-details privacy | Enforced in `ConnectionService`/`ProfileService`/view models and verified by tests and UI |
| Human-readable reasons | Every `MatchSuggestion` carries a non-empty `Reason`; shown on Dashboard cards and Browse result cards |
| No external JS frameworks | Vanilla JS IIFE in `wwwroot/js/site.js` for chip editors, counters, photo preview, dynamic Browse, Create Group toggle/stepper and copy-link |

## Project structure

```
UniConnect.sln
dotnet-tools.json                  # pins dotnet-ef 8.0.34
README.md
src/
  UniConnect.Core/
    Entities/                      # Student, Interest, Skill, StudentSkill, StudySubject,
                                   # Availability, Group, SportsGroup, StudyGroup,
                                   # GroupMembership, ConnectionRequest, AdminReviewItem
    Enums/                         # SkillDirection, TimeSlot, MembershipStatus,
                                   # ConnectionType, ConnectionStatus, ReviewStatus, ReviewTargetType
    Interfaces/                    # IJoinable, IMatchable
    Matching/                      # MatchingService, MatchSuggestion
  UniConnect.Infrastructure/
    Data/                          # ApplicationDbContext, DbSeeder, design-time factory
    Migrations/                    # 20261217111905_InitialCreate + model snapshot
    Services/                      # GroupMembershipService, ConnectionService, result types
  UniConnect.Web/
    Controllers/                   # Account, Dashboard, Browse, Groups, Profile, Connections, Admin, Reports, Home
    Services/                      # DashboardService, BrowseService, ProfileService, NotificationService, ...
    ViewComponents/                # NotificationBellViewComponent
    ViewModels/                    # One folder per screen area
    Views/                         # Razor views + partials + NotificationBell component view
    wwwroot/                       # bootstrap, jquery, validation libs, site.css, site.js, favicon
tests/
  UniConnect.Tests/
    TestSupport.cs
    MatchingServiceTests.cs
    GroupMembershipServiceTests.cs
    ConnectionServiceTests.cs
```

## Database and migrations

- Provider: **Npgsql.EntityFrameworkCore.PostgreSQL 8.0.11** targeting PostgreSQL; `ApplicationDbContext` inherits `IdentityDbContext<Student>`.
- Migration: `src/UniConnect.Infrastructure/Migrations/20261217111905_InitialCreate.cs` creates the full schema (Identity tables plus domain tables/indexes).
- Generate a new migration after model changes:

```powershell
dotnet ef migrations add <Name> --project src/UniConnect.Infrastructure --startup-project src/UniConnect.Infrastructure --output-dir Migrations
dotnet ef database update --project src/UniConnect.Infrastructure --startup-project src/UniConnect.Infrastructure
```

- `AdminReviewItem.TargetId` is stored as a string (max 64) because the target can be either a student GUID or a numeric group id.
- Enums are stored as strings for readability; composite unique indexes prevent duplicate memberships and duplicate connection requests.

## Tests

`dotnet test UniConnect.sln` runs **28 xUnit tests**:

- **`MatchingServiceTests` (9 tests)** — shared-interest ranking with reasons, subject overlap weighting, reciprocal skill bonus, availability cap, peer exclusions, human-readable reason even with zero overlap, sports group ranking, full-group result, excluded groups, and study-group subject scoring (same subject + level vs different level).
- **`GroupMembershipServiceTests` (12 tests)** — open-capacity join request, **12th player rejected on an 11-player group**, acceptance re-checking capacity when a group fills in between, duplicate accepted request rejected, duplicate pending request rejected without creating a second row, retry after rejection reusing the row, owner accept adds roster member, non-owner cannot respond, already-reviewed request cannot change, invite respects capacity and role, invite blocked when full or not owner, unknown group.
- **`ConnectionServiceTests` (6 tests)** — valid request creation with reason/type, invalid input rejection, duplicate/self/pending/accepted rules, only recipient can respond once, contact email gating (hidden until accepted, visible to both sides only), decline keeps contact hidden and allows retry reusing the row.

Tests use a fresh EF Core InMemory database per test (`TestSupport.CreateDb()`), so they require no external database.

## Design decisions and assumptions

- **Solution layering** — Core holds pure domain logic; Infrastructure holds EF Core, Identity stores, migrations and stateful services; Web holds controllers/views; tests target Core + Infrastructure.
- **Seed on startup** — convenient for a lab demo; an empty database is migrated and seeded automatically. Set `Seed:Enabled=false` to turn it off for non-demo deployments.
- **ID types** — `Student` IDs are Identity GUID strings; `Group` IDs are integers; `AdminReviewItem.TargetId` is a string to reference either.
- **Membership and request rows** — reject/decline is represented by status transitions, and a later retry updates/reuses the existing row rather than inserting duplicates.
- **Browse AJAX contract** — the search box lives outside the filter form but joins it via `form="browse-filter-form"`. The form carries `data-results-url="/Browse/Results"`; JS serializes `FormData`, fetches the partial, swaps `#browse-results`, updates tab links and the URL with `history.replaceState`. Without JavaScript the form still submits via normal GET and renders the same results server-side.
- **Admin accounts are excluded from peer browsing and group invites** — they moderate the platform rather than participate as students.
- **Registration checkbox** — the community-guidelines checkbox is rendered with an explicit client-side required rule and a server-side `[Range(typeof(bool), "true", "true")]` check (the default jQuery `range` rule does not work on checkboxes).
- **Self-contained frontend** — Bootstrap, jQuery and validation libraries are served from `wwwroot/lib`; no CDN is required at runtime.
- **No dark mode / email delivery / image uploads** — photo URLs are used for profile photos and contact happens via displayed emails; these were intentionally left out of the lab scope.
