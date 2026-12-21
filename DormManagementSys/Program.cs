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

app.Run();
