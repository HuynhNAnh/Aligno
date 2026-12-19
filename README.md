# Aligno

Aligno is an ASP.NET Core Web API with a browser-based frontend for project, sprint, and task management.

## Requirements

- .NET SDK 10
- SQL Server Express (`localhost\SQLEXPRESS`) or SQL Server LocalDB
- Git

## Database setup

The default connection string is in `appsettings.json`:

```json
"DefaultConnection": "Server=localhost\\SQLEXPRESS;Database=AlignoDb;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True"
```

Make sure the SQL Server Express service is running. To use LocalDB instead, change the server value to:

```text
(localdb)\MSSQLLocalDB
```

On startup, the application automatically applies EF Core migrations and seeds demo data when these settings are enabled:

```json
"Database": {
  "AutoMigrate": true,
  "SeedDemoData": true
}
```

## Run the application

From the repository root:

```powershell
dotnet restore
dotnet run
```

Open the application at:

- Frontend: `https://localhost:7072` or `http://localhost:5039`
- Swagger API documentation: `https://localhost:7072/swagger`

If the HTTPS development certificate is not trusted, use the HTTP URL or run:

```powershell
dotnet dev-certs https --trust
```

## Demo login

The seeded demo accounts use the password `Aligno@123`:

| Email | Role |
| --- | --- |
| `admin@aligno.vn` | System administrator |
| `owner@aligno.vn` | Workspace owner |
| `pm@aligno.vn` | Project manager |
| `member@aligno.vn` | Team member |
| `viewer@aligno.vn` | Viewer |

Open `/app/` and sign in. The frontend uses the authenticated API to load the workspace, project, members, and tasks. Task creation and board movement are persisted through the backend API and SQL Server.

## Useful commands

```powershell
# Build
dotnet build

# Run tests, if a test project is available
dotnet test

# Create a new EF Core migration
dotnet ef migrations add <MigrationName>

# Apply migrations manually
dotnet ef database update
```

## Configuration notes

- Do not put SQL Server connection strings or JWT signing keys in frontend JavaScript.
- Use environment variables or user secrets for production secrets.
- The API is versioned under `/api/v1`.
- CORS, JWT, email, storage, and database settings are configured in `appsettings.json` and environment-specific settings files.
