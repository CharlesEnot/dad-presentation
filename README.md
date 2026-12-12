# HarvestLink Desktop (ITSD81 Final Project)

Desktop mini-system (C#/.NET 8, Avalonia, MVVM, dependency injection, EF Core + SQLite, xUnit) derived from the
HarvestLink proposal: coordinating tomato harvests and orders between smallholder growers in Bukidnon and
restaurant buyers in Malaybalay City. The Android version (Java, Firebase) is the earlier Mobile Application
Development project; this is the desktop re-scoping required by the ITSD81 handout.

## Approved-scope candidate (confirm with your instructor on the Scope Reconciliation Sheet)

| | Workflow | Actor | Outcome |
| --- | --- | --- | --- |
| 1 | Post and manage a harvest listing | Grower | Validated listing saved (quantity, grade, harvest date, price) |
| 2 | Order, negotiate and agree terms | Buyer and grower | Order with agreed quantity, price, delivery date, payment terms |

**Relationship:** Workflow 2 orders against listings created in Workflow 1. Agreeing an order reserves quantity from
the listing, so the listing shown to other buyers shrinks.

**Advanced capability: Option A (transactional processing).** `OrderService.AcceptAsync` changes the order status,
the listing's available quantity (and sold-out status) and the notification in one database transaction. A failure
before commit rolls everything back and the user is told nothing was saved.

**Out of scope here (deferred):** payments/GCash, chat, tracking, price reports, reminders/alarms, passwords and
account verification (a "signed in as" selector with seeded participant accounts is used), web/mobile clients.
Update this list to match what your instructor approves.

## Prerequisites
* .NET 8 SDK, Windows 10/11 x64 to run the published build (the solution also runs on Linux/macOS for development)
* Visual Studio 2022 17.8+ or Rider (Avalonia extension optional)

## Configuration
`src/HarvestLink.Desktop/appsettings.json` -> `Database:Path` (default `%LOCALAPPDATA%\HarvestLink\harvestlink.db`).
Only SQLite is used. No server or external API is needed.

## Database initialization and migrations (do this once)
The project ships without a generated migration because it could not be generated in the authoring environment.
Generate it, then commit it:

```
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project src/HarvestLink.Core --startup-project src/HarvestLink.Core
```

On startup `DatabaseInitializer` applies migrations. If no migration exists yet it falls back to `EnsureCreated`
so the app still runs. It never deletes or resets data. Seeded reference data: four participant accounts only
(2 growers, 2 buyers). No listings or orders are seeded.

## Build, test, run
```
dotnet restore
dotnet build
dotnet test
dotnet run --project src/HarvestLink.Desktop
```

## Publish (self-contained Windows x64)
```
dotnet publish src/HarvestLink.Desktop -c Release -r win-x64 --self-contained true -o publish/win-x64
```
Run `publish/win-x64/HarvestLink.exe` outside Visual Studio, then follow docs/Verification_Record.md (manual release check).

## Demo script (8-10 minutes)
1. Sign in as **Maria Santos (grower)** > Listings > post 100 kg Grade A at 45. Try 0 kg to show the rejection.
2. Sign in as **Lourdes Tan (buyer)** > select the listing > order 60 kg at 38 > see the grower notified.
3. Order 500 kg to show the quantity rejection.
4. Back as Maria > Orders > send a counter-offer (50 kg at 42). As Lourdes > Accept. Listing now shows 50 kg left.
5. Close and reopen the app: listing, order and agreed terms are still there.
6. Show `dotnet test` and the published build.

## Known limitations
* Not compiled or run in the authoring environment: build, run the tests and fix any compiler messages first.
* No passwords; the account selector is for demonstration.
* Dates and money use simple types (double) for SQLite compatibility; fine for a prototype, not for accounting.
