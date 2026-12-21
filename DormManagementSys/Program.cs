// BACKEND: ASP.NET Core minimal API (admin-only management system)
using System.Text.Json.Serialization;
using Dormitory.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<DormContext>(o => o.UseSqlite("Data Source=dormitory.db"));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Create the SQLite file + tables on first run, and add sample rooms
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DormContext>();
    db.Database.EnsureCreated();
    if (!db.Rooms.Any())
    {
        db.Rooms.AddRange(
            new Room { RoomNumber = "101", Capacity = 1, BaseMonthlyRate = 4500 },
            new Room { RoomNumber = "102", Capacity = 4, BaseMonthlyRate = 1800 },
            new Room { RoomNumber = "201", Capacity = 2, BaseMonthlyRate = 2800 });
        db.SaveChanges();
    }
}

app.UseDefaultFiles();   // serves wwwroot/index.html
app.UseStaticFiles();

var api = app.MapGroup("/api");

// ---------- ROOMS ----------
api.MapGet("/rooms", async (DormContext db) =>
{
    var rooms = await db.Rooms.OrderBy(r => r.RoomNumber).ToListAsync();
    var used = await db.Leases.Where(l => l.ContractStatus == ContractStatus.Active)
        .GroupBy(l => l.RoomId).Select(g => new { g.Key, Slots = g.Sum(x => x.SlotsTaken) })
        .ToDictionaryAsync(x => x.Key, x => x.Slots);
    return rooms.Select(r =>
    {
        var u = used.GetValueOrDefault(r.RoomId);
        return new
        {
            r.RoomId, r.RoomNumber, r.Capacity, r.BaseMonthlyRate, r.IsUnderMaintenance,
            slotsUsed = u, slotsFree = r.Capacity - u,
            status = r.IsUnderMaintenance ? "Maintenance" : u >= r.Capacity ? "Full" : "Available"
        };
    });
});

api.MapPost("/rooms", async (Room r, DormContext db) =>
{
    if (CheckRoom(r) is { } err) return Results.BadRequest(new { error = err });
    r.RoomId = 0;
    db.Rooms.Add(r);
    return await Save(db, "That room number already exists.");
});

api.MapPut("/rooms/{id:int}", async (int id, Room r, DormContext db) =>
{
    var room = await db.Rooms.FindAsync(id);
    if (room is null) return Results.NotFound();
    if (CheckRoom(r) is { } err) return Results.BadRequest(new { error = err });
    var used = await db.Leases.Where(l => l.RoomId == id && l.ContractStatus == ContractStatus.Active).SumAsync(l => l.SlotsTaken);
    if (r.Capacity < used) return Results.BadRequest(new { error = $"Capacity can't be lower than the {used} slot(s) already in use." });
    room.RoomNumber = r.RoomNumber.Trim();
    room.Capacity = r.Capacity;
    room.BaseMonthlyRate = r.BaseMonthlyRate;
    room.IsUnderMaintenance = r.IsUnderMaintenance;
    return await Save(db, "That room number already exists.");
});

api.MapDelete("/rooms/{id:int}", (int id, DormContext db) => Delete<Room>(db, id, "This room has lease records and can't be deleted."));

// ---------- TENANTS ----------
api.MapGet("/tenants", async (DormContext db) =>
{
    var tenants = await db.Tenants.OrderBy(t => t.FullName).ToListAsync();
    var active = await db.Leases.Where(l => l.ContractStatus == ContractStatus.Active)
        .Select(l => new { l.TenantId, Room = l.Room!.RoomNumber }).ToListAsync();
    return tenants.Select(t => new
    {
        t.TenantId, t.FullName, t.PhoneNumber, t.EmergencyName, t.EmergencyPhone,
        activeRoom = active.FirstOrDefault(a => a.TenantId == t.TenantId)?.Room
    });
});

api.MapPost("/tenants", async (Tenant t, DormContext db) =>
{
    if (CheckTenant(t) is { } err) return Results.BadRequest(new { error = err });
    t.TenantId = 0;
    db.Tenants.Add(t);
    return await Save(db, "Could not save tenant.");
});

api.MapPut("/tenants/{id:int}", async (int id, Tenant t, DormContext db) =>
{
    var tenant = await db.Tenants.FindAsync(id);
    if (tenant is null) return Results.NotFound();
    if (CheckTenant(t) is { } err) return Results.BadRequest(new { error = err });
    tenant.FullName = t.FullName.Trim();
    tenant.PhoneNumber = t.PhoneNumber.Trim();
    tenant.EmergencyName = t.EmergencyName.Trim();
    tenant.EmergencyPhone = t.EmergencyPhone.Trim();
    return await Save(db, "Could not save tenant.");
});

api.MapDelete("/tenants/{id:int}", (int id, DormContext db) => Delete<Tenant>(db, id, "This tenant has lease records and can't be deleted."));

// ---------- LEASE CONTRACTS ----------
api.MapGet("/leases", async (DormContext db) => await db.Leases
    .OrderByDescending(l => l.ContractId)
    .Select(l => new
    {
        l.ContractId, l.TenantId, l.RoomId, tenantName = l.Tenant!.FullName, roomNumber = l.Room!.RoomNumber,
        l.SlotsTaken, l.StartDate, l.EndDate, l.AgreedMonthlyRent, l.SecurityDeposit, l.DepositRefunded, l.ContractStatus
    }).ToListAsync());

api.MapPost("/leases", async (LeaseContract l, DormContext db) =>
{
    if (await CheckLease(db, l, 0) is { } err) return Results.BadRequest(new { error = err });
    l.ContractId = 0;
    l.ActiveTenantId = null;
    db.Leases.Add(l);
    return await Save(db, "This tenant already has an active lease.");
});

api.MapPut("/leases/{id:int}", async (int id, LeaseContract l, DormContext db) =>
{
    var lease = await db.Leases.FindAsync(id);
    if (lease is null) return Results.NotFound();
    if (await CheckLease(db, l, id) is { } err) return Results.BadRequest(new { error = err });
    lease.TenantId = l.TenantId;
    lease.RoomId = l.RoomId;
    lease.SlotsTaken = l.SlotsTaken;
    lease.StartDate = l.StartDate;
    lease.EndDate = l.EndDate;
    lease.AgreedMonthlyRent = l.AgreedMonthlyRent;
    lease.SecurityDeposit = l.SecurityDeposit;
    lease.DepositRefunded = l.DepositRefunded;
    lease.ContractStatus = l.ContractStatus;
    return await Save(db, "This tenant already has an active lease.");
});

api.MapDelete("/leases/{id:int}", (int id, DormContext db) => Delete<LeaseContract>(db, id, "This lease has billing records. Set its status to Terminated or Completed instead of deleting it."));

// ---------- MONTHLY BILLING ----------
api.MapGet("/billing", async (DormContext db) =>
{
    var today = DateOnly.FromDateTime(DateTime.Today);
    var rows = await db.Bills.OrderByDescending(b => b.BillingMonth).ThenByDescending(b => b.BillId)
        .Select(b => new
        {
            b.BillId, b.ContractId, tenantName = b.Lease!.Tenant!.FullName, roomNumber = b.Lease!.Room!.RoomNumber,
            b.BillingMonth, b.RentAmount, b.UtilityCharges, b.DueDate, b.AmountPaid, b.LastPaymentDate, b.PaymentStatus
        }).ToListAsync();
    return rows.Select(b => new
    {
        b.BillId, b.ContractId, b.tenantName, b.roomNumber, b.BillingMonth, b.RentAmount, b.UtilityCharges,
        b.DueDate, b.AmountPaid, b.LastPaymentDate, b.PaymentStatus,
        totalDue = b.RentAmount + b.UtilityCharges,
        balance = b.RentAmount + b.UtilityCharges - b.AmountPaid,
        isOverdue = b.PaymentStatus != PaymentStatus.Paid && b.DueDate < today   // computed, never stored
    });
});

api.MapPost("/billing", async (MonthlyBilling b, DormContext db) =>
{
    if (await CheckBill(db, b) is { } err) return Results.BadRequest(new { error = err });
    b.BillId = 0;
    Recalc(b);
    db.Bills.Add(b);
    return await Save(db, "A bill for this contract and month already exists.");
});

api.MapPut("/billing/{id:int}", async (int id, MonthlyBilling b, DormContext db) =>
{
    var bill = await db.Bills.FindAsync(id);
    if (bill is null) return Results.NotFound();
    if (await CheckBill(db, b) is { } err) return Results.BadRequest(new { error = err });
    bill.ContractId = b.ContractId;
    bill.BillingMonth = b.BillingMonth;
    bill.RentAmount = b.RentAmount;
    bill.UtilityCharges = b.UtilityCharges;
    bill.DueDate = b.DueDate;
    bill.AmountPaid = b.AmountPaid;
    bill.LastPaymentDate = b.LastPaymentDate;
    Recalc(bill);
    return await Save(db, "A bill for this contract and month already exists.");
});

api.MapDelete("/billing/{id:int}", (int id, DormContext db) => Delete<MonthlyBilling>(db, id, "Could not delete this bill."));

// Add a payment to a bill
api.MapPost("/billing/{id:int}/pay", async (int id, PayRequest p, DormContext db) =>
{
    var bill = await db.Bills.FindAsync(id);
    if (bill is null) return Results.NotFound();
    if (p.Amount <= 0) return Results.BadRequest(new { error = "Payment must be greater than zero." });
    bill.AmountPaid += p.Amount;
    bill.LastPaymentDate = p.Date ?? DateOnly.FromDateTime(DateTime.Today);
    Recalc(bill);
    return await Save(db, "Could not record payment.");
});

// Create bills for every active lease that doesn't have one yet for the chosen month
api.MapPost("/billing/generate", async (GenerateRequest g, DormContext db) =>
{
    var first = new DateOnly(g.Month.Year, g.Month.Month, 1);
    var last = first.AddMonths(1).AddDays(-1);
    var leases = await db.Leases.Where(l => l.ContractStatus == ContractStatus.Active
        && l.StartDate <= last && (l.EndDate == null || l.EndDate >= first)).ToListAsync();
    var billed = (await db.Bills.Where(b => b.BillingMonth == first).Select(b => b.ContractId).ToListAsync()).ToHashSet();
    var created = 0;
    foreach (var l in leases.Where(l => !billed.Contains(l.ContractId)))
    {
        db.Bills.Add(new MonthlyBilling { ContractId = l.ContractId, BillingMonth = first, RentAmount = l.AgreedMonthlyRent, DueDate = first.AddDays(4) });
        created++;
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { created });
});

// ---------- DASHBOARD ----------
api.MapGet("/summary", async (DormContext db) =>
{
    var today = DateOnly.FromDateTime(DateTime.Today);
    var rooms = await db.Rooms.ToListAsync();
    var active = await db.Leases.Where(l => l.ContractStatus == ContractStatus.Active).ToListAsync();
    var open = (await db.Bills.ToListAsync()).Where(b => b.PaymentStatus != PaymentStatus.Paid).ToList();
    return new
    {
        roomsTotal = rooms.Count,
        slotsTotal = rooms.Where(r => !r.IsUnderMaintenance).Sum(r => r.Capacity),
        slotsUsed = active.Sum(l => l.SlotsTaken),
        activeTenants = active.Count,
        outstanding = open.Sum(b => b.TotalDue - b.AmountPaid),
        overdueCount = open.Count(b => b.DueDate < today)
    };
});

app.Run();

// ---------- HELPERS ----------
static string? CheckRoom(Room r)
{
    if (string.IsNullOrWhiteSpace(r.RoomNumber) || r.RoomNumber.Trim().Length > 10) return "Room number is required (max 10 characters).";
    if (r.Capacity < 1) return "Capacity must be at least 1.";
    if (r.BaseMonthlyRate < 0) return "Rate can't be negative.";
    return null;
}

static string? CheckTenant(Tenant t) =>
    string.IsNullOrWhiteSpace(t.FullName) || string.IsNullOrWhiteSpace(t.PhoneNumber)
    || string.IsNullOrWhiteSpace(t.EmergencyName) || string.IsNullOrWhiteSpace(t.EmergencyPhone)
        ? "Name, phone, and emergency contact are all required." : null;

static async Task<string?> CheckLease(DormContext db, LeaseContract l, int selfId)
{
    var room = await db.Rooms.FindAsync(l.RoomId);
    if (room is null) return "Choose a room.";
    if (!await db.Tenants.AnyAsync(t => t.TenantId == l.TenantId)) return "Choose a tenant.";
    if (l.SlotsTaken < 1 || l.SlotsTaken > room.Capacity) return $"Slots taken must be between 1 and {room.Capacity}.";
    if (l.EndDate is { } end && end < l.StartDate) return "End date can't be before the start date.";
    if (l.AgreedMonthlyRent < 0 || l.SecurityDeposit < 0) return "Amounts can't be negative.";
    if (l.DepositRefunded > l.SecurityDeposit) return "Refund can't be more than the deposit.";
    if (l.ContractStatus != ContractStatus.Active) return null;

    if (room.IsUnderMaintenance) return "This room is under maintenance.";
    if (await db.Leases.AnyAsync(x => x.TenantId == l.TenantId && x.ContractStatus == ContractStatus.Active && x.ContractId != selfId))
        return "This tenant already has an active lease.";
    var used = await db.Leases.Where(x => x.RoomId == l.RoomId && x.ContractStatus == ContractStatus.Active && x.ContractId != selfId)
        .SumAsync(x => x.SlotsTaken);
    if (used + l.SlotsTaken > room.Capacity) return $"Not enough space: only {room.Capacity - used} slot(s) free in room {room.RoomNumber}.";
    return null;
}

static async Task<string?> CheckBill(DormContext db, MonthlyBilling b)
{
    if (!await db.Leases.AnyAsync(l => l.ContractId == b.ContractId)) return "Choose a lease.";
    if (b.BillingMonth == default || b.DueDate == default) return "Billing month and due date are required.";
    if (b.RentAmount < 0 || b.UtilityCharges < 0 || b.AmountPaid < 0) return "Amounts can't be negative.";
    b.BillingMonth = new DateOnly(b.BillingMonth.Year, b.BillingMonth.Month, 1);   // always store the 1st
    return null;
}

static void Recalc(MonthlyBilling b)
{
    var total = b.RentAmount + b.UtilityCharges;
    b.PaymentStatus = b.AmountPaid <= 0 ? PaymentStatus.Unpaid : b.AmountPaid >= total ? PaymentStatus.Paid : PaymentStatus.Partial;
}

static async Task<IResult> Save(DormContext db, string conflictMessage)
{
    try { await db.SaveChangesAsync(); return Results.Ok(); }
    catch (DbUpdateException) { return Results.Conflict(new { error = conflictMessage }); }
}

static async Task<IResult> Delete<T>(DormContext db, int id, string blockedMessage) where T : class
{
    var item = await db.Set<T>().FindAsync(id);
    if (item is null) return Results.NotFound();
    db.Remove(item);
    try { await db.SaveChangesAsync(); return Results.NoContent(); }
    catch (DbUpdateException) { return Results.Conflict(new { error = blockedMessage }); }
}

record PayRequest(decimal Amount, DateOnly? Date);
record GenerateRequest(DateOnly Month);
