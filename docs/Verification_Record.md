# Verification Record (fill in "Actual result" after running)

Automated tests: `dotnet test` (tests/HarvestLink.Tests/AcceptanceTests.cs). Each scenario maps to one test method.

| ID | Workflow / requirement | Preconditions | Input / action | Expected result | Method | Actual result |
| --- | --- | --- | --- | --- | --- | --- |
| AS-1 | W1 success + persistence | Seeded grower | Post 150 kg Grade A, future date, P42.50 | Listing saved, AvailableKg = 150, Available | xUnit (AS1) | |
| AS-2 | W1 rule rejection | Seeded grower | 0 kg / negative kg / price 0 / past date; buyer posting | Rejected with message, no row saved | xUnit (AS2, AS2b) | |
| AS-3 | W2 success + interaction with W1 | Listing of 100 kg | Buyer orders 30 kg at P38 | Pending order linked to listing, grower notified, stock unchanged | xUnit (AS3) | |
| AS-4 | W2 rule rejection | Listing of 50 kg | Buyer orders 80 kg | Rejected, no order, no notification | xUnit (AS4) | |
| AS-5 | Advanced (Option A) success | Pending order 60 kg | Counter 50 kg at P42, buyer accepts | Agreed terms 50 kg at P42, listing 50 kg left, notifications recorded, original request preserved | xUnit (AS5) | |
| AS-6 | Advanced (Option A) safe failure | Pending order | Write fails before commit | Failure reported; order still Pending, stock 100, no extra notification; retry succeeds | xUnit (AS6) | |
| AS-7 | Important unsuccessful operation | Two pending orders 70 + 60 kg on 100 kg | Accept both | Second rejected, stock 30, second order still Pending | xUnit (AS7) | |
| AS-8 | Persistence and integrity | New database file | Save listing, restart, force negative stock | Listing still there after restart; DB check constraint rejects negative stock | xUnit (AS8) | |

## Manual release check (published win-x64 build)
| Check | Result |
| --- | --- |
| Launches by double-click outside Visual Studio | |
| Configuration read from appsettings.json; database created in configured path | |
| Workflow 1 and Workflow 2 work and are connected (listing quantity drops after agreement) | |
| A rejection is shown (e.g. 0 kg listing, over-quantity order) | |
| Data still present after closing and reopening | |
| Wrong Database:Path (unwritable location) shows a message, no crash | |

Known limitations / unresolved issues: (write honestly)
