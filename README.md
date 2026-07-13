# Train Ticket Reservation & Management — Enterprise Architecture

The CW1 monolith, decomposed into **two independently runnable services**, each with its own REST
API and its own repository (simulating separate machines). A thin console client drives the whole
system over HTTP.

**The hard rule, enforced structurally:** the client never touches the database or files. It has no
reference to the repository project, no `System.IO`, and no XML types — it *cannot* read the store
even by accident. Its only data layer is `ApiGateway`, which speaks HTTP and nothing else.

---

## Architecture

```
        ┌──────────────────────────────┐
        │  TrainReservation.Client     │   console — HTTP only, no file/DB access
        └───────┬──────────────┬───────┘
                │ REST         │ REST
                ▼              ▼
   ┌────────────────────┐   ┌──────────────────────┐
   │  TrainService.Api  │◀──│  BookingService.Api  │  B calls A over REST for seats
   │   (SERVICE A)      │   │    (SERVICE B)       │
   │   :5001            │   │    :5002             │
   ├────────────────────┤   ├──────────────────────┤
   │ Train              │   │ Passenger            │
   │ Schedule           │   │ Reservation          │
   ├────────────────────┤   ├──────────────────────┤
   │ trains.xml         │   │ passengers.xml       │  separate stores —
   │ schedules.xml      │   │ reservations.xml     │  neither can read the other's
   └────────────────────┘   └──────────────────────┘
```

**Service A — TrainService** owns rolling stock and the timetable, and is the sole authority on seat
availability. Nobody else may decrement a seat.

**Service B — BookingService** owns passengers and reservations. It holds **no** train data and has
no repository for it: to book a seat it must ask Service A over HTTP. If Service A is down,
Service B honestly answers `503` rather than inventing schedule data — which is exactly what a
shared database would have let it get away with.

### Projects

| Project | Role |
| --- | --- |
| `TrainReservation.Domain` | Entities (`Train`, `Schedule`, `Passenger`, `Reservation`) + `IEntity` |
| `TrainReservation.Contracts` | DTOs — the public API contract, with validation attributes |
| `TrainReservation.Repository` | `IRepository<T>` + `XmlRepository<T>` |
| `TrainService.Api` | **Service A** — REST API for Train & Schedule |
| `BookingService.Api` | **Service B** — REST API for Passenger & Reservation |
| `TrainReservation.Client` | Thin console client — REST only |

---

## Running it on macOS

Requires the .NET 10 SDK (`dotnet --version` should print `10.x`). If you don't have it:

```bash
curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0
export PATH="$HOME/.dotnet:$PATH"     # add to ~/.zshrc to make permanent
```

**Three terminals** (one per process, so you can watch the services log the traffic):

```bash
# Terminal 1 — Service A
dotnet run --project src/TrainService.Api      # http://localhost:5001

# Terminal 2 — Service B
dotnet run --project src/BookingService.Api    # http://localhost:5002

# Terminal 3 — the client
dotnet run --project src/TrainReservation.Client            # interactive menu
dotnet run --project src/TrainReservation.Client -- --demo  # scripted end-to-end proof
```

Or start both services with one command: `./run-services.sh`

Both services seed themselves with two trains and two schedules on first run, so there is something
to look at immediately.

### Swagger / OpenAPI

- Service A → <http://localhost:5001/swagger>
- Service B → <http://localhost:5002/swagger>

(`/` redirects to `/swagger` on both.)

### The demo

`--demo` is the end-to-end proof, and it is deliberately not just a happy path. It runs full CRUD on
all four entities, checks that booking through Service B really moves the seat count inside
Service A, and then asserts that the system **refuses** the things it should:

```
[16] PASS  REJECT bad train number 'oops'                       400
[17] PASS  REJECT duplicate train number EX-999                 409
[18] PASS  REJECT booking on a schedule that doesn't exist      400
[21] PASS  REJECT oversell: 5 seats on a run with only 2 left   409
[24] PASS  REJECT deleting a train that still has schedules     409
[25] PASS  REJECT deleting a passenger holding a reservation    409
[26] PASS  REJECT unknown reservation id                        404
...
ALL 33 STEPS PASSED
```

It exits non-zero if any step fails, so it doubles as a smoke test.

---

## Example requests

```bash
# --- Service A: trains ---
curl http://localhost:5001/api/trains

curl -X POST http://localhost:5001/api/trains \
  -H 'Content-Type: application/json' \
  -d '{"trainNumber":"EX-101","name":"Coastal Express","class":"Business","totalSeats":240}'

curl -X PUT http://localhost:5001/api/trains/{id} \
  -H 'Content-Type: application/json' \
  -d '{"trainNumber":"EX-101","name":"Coastal Express Mk II","class":"Business","totalSeats":260,"isActive":true}'

curl -X DELETE http://localhost:5001/api/trains/{id}

# --- Service A: schedules ---
curl "http://localhost:5001/api/schedules?origin=Colombo&destination=Galle"

curl -X POST http://localhost:5001/api/schedules \
  -H 'Content-Type: application/json' \
  -d '{"trainId":"{trainId}","origin":"Colombo","destination":"Galle",
       "departureUtc":"2026-09-01T06:00:00Z","arrivalUtc":"2026-09-01T08:30:00Z",
       "farePerSeat":1500,"totalSeats":240}'

# --- Service B: passengers ---
curl -X POST http://localhost:5002/api/passengers \
  -H 'Content-Type: application/json' \
  -d '{"fullName":"Ada Lovelace","email":"ada@example.com",
       "phoneNumber":"+94771234567","nationalId":"199012345678"}'

# --- Service B: reservations (this is the one that crosses the wire to Service A) ---
curl -X POST http://localhost:5002/api/reservations \
  -H 'Content-Type: application/json' \
  -d '{"passengerId":"{passengerId}","scheduleId":"{scheduleId}","seatCount":3}'

curl http://localhost:5002/api/reservations/{id}/detail   # joins B's data with A's, live
curl -X POST http://localhost:5002/api/reservations/{id}/cancel   # returns the seats to A
```

Note there is **no `totalFare` field** in the create-reservation request. The client cannot set its
own price: Service B asks Service A for the fare and computes the total itself.

---

## Design notes

### Storage is swappable — that's the whole point of `IRepository<T>`

Service logic depends only on the interface:

```csharp
public interface IRepository<T> where T : class, IEntity
{
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task<T?>               GetByIdAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> FindAsync(Func<T, bool> predicate, CancellationToken ct = default);
    Task<T>                AddAsync(T entity, CancellationToken ct = default);
    Task<bool>             UpdateAsync(T entity, CancellationToken ct = default);
    Task<bool>             DeleteAsync(string id, CancellationToken ct = default);
    Task<bool>             ExistsAsync(string id, CancellationToken ct = default);
}
```

No controller mentions XML, files, or paths. Moving to SQL Server means writing `SqlRepository<T>`
and changing **one line per entity** in `Program.cs`:

```csharp
builder.Services.AddXmlRepository<Train>(dataDirectory);   // becomes:
builder.Services.AddSqlRepository<Train>(connectionString);
```

Not a single controller or service class changes.

Each entity type gets its own file (`trains.xml`, `schedules.xml`, `passengers.xml`,
`reservations.xml`) under each service's own `App_Data/`. Writes go to a temp file and are then
swapped in, so a crash mid-write can't shred the store.

### DTOs, not domain objects

Controllers accept and return types from `TrainReservation.Contracts` only. `Reservation.Id`
and friends never appear on the wire in storage form, and the client project references
**Contracts alone** — it has no compile-time access to Domain or Repository at all.

### Two things the XML store cannot do for us, so the code does them

**1. Overselling.** Reserving a seat is read-then-write. Two simultaneous bookings could both read
"1 seat left", both pass the check, and both write "0" — selling the same seat twice. `SeatAllocationService`
makes check-and-decrement one indivisible step. Verified with 10 concurrent bookings against a 5-seat
train: exactly 5 succeeded, 5 got `409`, and availability landed on exactly 0.

**2. Referential integrity.** XML files have no foreign keys, so deletes are guarded in code: a train
with schedules, a schedule with bookings, and a passenger holding a confirmed reservation all refuse
deletion with `409` rather than orphaning rows.

### Failure across a service boundary

The two services have no shared transaction. `POST /api/reservations` takes the seats from Service A
*first*, and only then writes the reservation locally — if that local write fails, it **releases the
seats back** rather than stranding them as permanently unsellable.

Failures from Service A are translated into the right status for *our* caller, which is not the same
status Service A returned:

| Service A says | Service B returns | Why |
| --- | --- | --- |
| `404` (no such schedule) | `400` | Our caller sent a bad `scheduleId` — the fault is theirs, not a missing resource of ours |
| `409` (no seats left) | `409` | The request was fine; the train is simply full |
| *unreachable* | `503` | Nothing is broken — a dependency is absent. Retrying later may work |

### Status codes

`200` read/update · `201` created (with `Location`) · `204` deleted · `400` validation or bad
reference · `404` unknown id · `409` conflict (duplicate, oversell, still-referenced) ·
`503` dependency down · `500` unexpected, as RFC 7807 ProblemDetails.

Validation failures name the offending field:

```json
{ "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "TrainNumber": ["TrainNumber must look like 'EX-101' (two capitals, dash, 3-4 digits)."] } }
```

---

## Configuration

Ports and the A→B link are configuration, not compiled-in. Nothing needs recompiling to move a
service to another machine.

| Setting | Where | Default |
| --- | --- | --- |
| Service A port | `src/TrainService.Api/Properties/launchSettings.json` | `5001` |
| Service B port | `src/BookingService.Api/Properties/launchSettings.json` | `5002` |
| B → A base URL | `src/BookingService.Api/appsettings.json` → `Services:TrainService:BaseUrl` | `http://localhost:5001` |
| XML directory | each API's `appsettings.json` → `Storage:DataDirectory` | `App_Data` |
| Client → services | env vars `TRAIN_SERVICE_URL`, `BOOKING_SERVICE_URL` | `5001` / `5002` |

To wipe the data and start fresh, delete the `App_Data` folders — both services will re-seed:

```bash
rm -rf src/*/App_Data
```

No Windows-only dependencies; no WPF/WinForms. Everything runs with `dotnet run` on macOS.
