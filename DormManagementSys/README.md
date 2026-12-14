# Dormitory Room and Billing Management System

An admin-only web app for managing dormitory rooms, tenants, lease contracts, and monthly billing.

- **Backend:** C# / ASP.NET Core minimal API (`Program.cs`)
- **Data:** Entity Framework Core with SQLite (`Data.cs`, database file `dormitory.db`)
- **Frontend:** plain HTML, CSS, and JavaScript served by the backend (`wwwroot/index.html`)

---

## 1. Requirements

Install these on the PC that will run the project.

| Tool | Version | Download |
|---|---|---|
| .NET SDK | 8.0 or newer | https://dotnet.microsoft.com/download |
| Git (only if cloning) | any | https://git-scm.com/downloads |
| Web browser | any modern one | Edge, Chrome, Firefox |

Check that the SDK is installed:

```bash
dotnet --version
```

You don't need to install SQLite or any database server. SQLite is bundled in a NuGet package.

---

## 2. Get the project onto the PC

**Option A: Clone from GitHub**

```bash
git clone https://github.com/Rakenrola/Dormitory_Room_And_Billing_Management_System.git
cd Dormitory_Room_And_Billing_Management_System/DormManagementSys
```

**Option B: Copy the folder**

Copy the whole `DormManagementSys` folder (USB drive, zip, or cloud storage), then open a terminal inside it. You can leave out the `bin` and `obj` folders and `dormitory.db`, because they are rebuilt automatically.

### Expected folder structure

```
DormManagementSys/
├── DormManagementSys.csproj
├── Program.cs          <- backend (API + business rules)
├── Data.cs             <- data layer (entities + DbContext)
├── Properties/
│   └── launchSettings.json
└── wwwroot/
    └── index.html      <- frontend
```

The `DormManagementSys.csproj` file must be in the same folder where you run the commands below. The `wwwroot` folder must sit next to `Program.cs`, or the page won't load.

---

## 3. Run the project

Open a terminal in the `DormManagementSys` folder, then run:

```bash
dotnet restore
dotnet run
```

- `dotnet restore` downloads the required packages (internet needed the first time).
- `dotnet run` builds and starts the server.

When it starts, the terminal prints something like:

```
Now listening on: http://localhost:5123
```

Open that address in your browser. The port number may be different on your PC. Use the one the terminal shows.

On the first run the app automatically:

1. Creates the `dormitory.db` file.
2. Creates all four tables.
3. Adds three sample rooms (101, 102, 201).

To stop the server, press `Ctrl + C` in the terminal.

---

## 4. Using the system

| Page | What you can do |
|---|---|
| **Overview** | See occupied slots, active tenants, outstanding balance, and overdue bills. |
| **Rooms** | Add, edit, and delete rooms. Mark a room as under maintenance. |
| **Tenants** | Add, edit, and delete tenants and their emergency contacts. |
| **Leases** | Create a lease for a tenant and room. Set a lease to Terminated or Completed when it ends. |
| **Billing** | Add bills, **generate monthly bills** for all active leases, and **record payments**. |

Suggested order for a first test:

1. Add a tenant on **Tenants**.
2. Create a lease on **Leases**.
3. Click **Generate monthly bills** on **Billing**.
4. Click **Record payment** on a bill.

---

## 5. Common tasks

**Reset all data**

Stop the app, delete `dormitory.db`, and run `dotnet run` again. A fresh database is created.

**Back up or move your data**

Copy `dormitory.db` to the other PC and place it in the `DormManagementSys` folder before running.

**Use a specific port**

```bash
dotnet run --urls "http://localhost:5000"
```

**Open the app from another device on the same Wi-Fi or LAN**

```bash
dotnet run --urls "http://0.0.0.0:5000"
```

Then open `http://<this-PC's-IP-address>:5000` on the other device. Find the IP with `ipconfig` (Windows) or `ifconfig` (macOS/Linux). You may need to allow the port through the Windows firewall.

> This app has no login. Only use network access on a trusted network.

---

## 6. Run without the SDK (publish)

To run on a PC that doesn't have the SDK, publish a self-contained build on your own PC:

```bash
dotnet publish -c Release -r win-x64 --self-contained -o publish
```

Copy the `publish` folder to the other PC, then open a terminal inside it and run:

```bash
.\DormManagementSys.exe
```

Run it from inside the `publish` folder, because `dormitory.db` is created in the folder you start the app from. Use `-r osx-arm64` or `-r linux-x64` for other operating systems.

---

## 7. Troubleshooting

| Problem | Fix |
|---|---|
| `'dotnet' is not recognized` | Install the .NET SDK, then close and reopen the terminal. |
| `Couldn't find a project to run` | You're in the wrong folder. `cd` into the folder that contains the `.csproj` file. |
| The browser shows a blank page or 404 | Check that `wwwroot/index.html` exists next to `Program.cs`, and that you opened the URL from the terminal. |
| `The entity type 'LeaseContract' requires a primary key` | Your `Data.cs` is out of date. Use the latest version with `e.HasKey(x => x.ContractId)` and `e.HasKey(x => x.BillId)`. |
| `Address already in use` | Another program uses that port. Stop it or run with `--urls "http://localhost:5050"`. |
| Package or version errors after `dotnet restore` | Make sure the EF Core SQLite package major version matches your SDK. For .NET 8 run `dotnet add package Microsoft.EntityFrameworkCore.Sqlite --version 8.0.*`. |
| Errors about tables or columns after editing `Data.cs` | Stop the app and delete `dormitory.db`. The app uses `EnsureCreated()`, which doesn't update existing databases. |
| Build or file-lock errors when the folder is in OneDrive | Pause OneDrive sync while building, or move the project to a local folder such as `C:\Projects`. |
| Browser warns about HTTPS | Use the `http://` address from the terminal, or run `dotnet dev-certs https --trust` once. |

---

## 8. Optional `.gitignore`

If you push the project to GitHub, keep build output and local data out of the repository:

```
bin/
obj/
dormitory.db
*.db-shm
*.db-wal
.vs/
```

---

## Notes

- There is no login. The system is designed for a single admin on a trusted machine.
- Money values are calculated in C# because SQLite stores decimals as text.
- Payments are tracked as a running total per bill (`AmountPaid`, `LastPaymentDate`), not as individual transactions.
