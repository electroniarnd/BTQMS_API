# Boutique Management System — ASP.NET Core 8 Solution

## Stack
- **Backend**: ASP.NET Core 8 (C#) — Clean Architecture
- **ORM**: Entity Framework Core 8 — Code First
- **Database**: MS SQL Server 2022 / Azure SQL
- **Auth**: JWT Bearer tokens (ASP.NET Core Identity)
- **Docs**: Swagger / OpenAPI 3.0

---

## Project Structure

```
BTQMS.sln
├── BTQMS.Domain/              # Entities, Enums, Exceptions, Interfaces
│   ├── Entities/            # Product, Transaction, GRN, User, etc.
│   ├── Enums/               # TransactionStatus, UserRole, PaymentMethod, etc.
│   ├── Exceptions/          # DomainException, InsufficientStockException, etc.
│   └── Interfaces/          # IUnitOfWork, IRepository<T>, etc.
├── BTQMS.Application/         # Use cases, DTOs, Application services
│   ├── DTOs/                # Request/Response models
│   └── Services/            # PosService, GrnService, DiscountService, VatHelper
├── BTQMS.Infrastructure/      # EF Core, Repositories, Azure services
│   ├── Data/                # BtqmsDbContext + Entity Configurations
│   ├── Repositories/        # UnitOfWork + all Repository implementations
│   └── Services/            # AuthService, ZatcaService, ReceiptService
├── BTQMS.API/                 # ASP.NET Core Web API
│   ├── Controllers/         # Auth, POS, Products, GRN, Stock, Reports
│   ├── Middleware/          # ExceptionMiddleware
│   ├── Program.cs           # DI setup, middleware pipeline
│   └── appsettings.json     # Configuration
└── BTQMS.Tests/               # xUnit tests
    └── Unit/                # Domain entity and service tests
```

---

## Getting Started (Sprint 0)

### Prerequisites
- .NET 8 SDK
- SQL Server 2022 (local) or Azure SQL Database
- Visual Studio 2022 or VS Code

### 1. Clone and restore
```bash
git clone https://github.com/your-org/bms.git
cd bms
dotnet restore
```

### 2. Update connection string
Edit `BTQMS.API/appsettings.Development.json`:
```json
{
  "ConnectionStrings": {
    "BTQMS": "Server=localhost;Database=BTQMS_Dev;Trusted_Connection=True;TrustServerCertificate=True;"
  }
}
```

> If you already ran the SQL script (`BTQMS_Database.sql`), the database and tables
> already exist. Skip step 3 and go to step 4.

### 3. Run EF Core migrations (alternative to SQL script)
```bash
cd BTQMS.API
dotnet ef migrations add InitialCreate --project ../BTQMS.Infrastructure
dotnet ef database update
```

### 4. Set JWT secret (development)
Already set in `appsettings.Development.json` as a placeholder.
For production, store in Azure Key Vault.

### 5. Run the API
```bash
dotnet run --project BTQMS.API
```

API available at: `https://localhost:5001`
Swagger UI:       `https://localhost:5001/swagger`

### 6. Run tests
```bash
dotnet test
```

---

## Key Endpoints

| Method | Route | Description |
|--------|-------|-------------|
| POST | /api/auth/login | Login, receive JWT |
| GET  | /api/products/by-barcode/{barcode} | POS barcode scan |
| POST | /api/pos/transactions | Open a new sale |
| POST | /api/pos/transactions/{id}/payment | Complete payment |
| POST | /api/grn | Create GRN |
| PUT  | /api/grn/{id}/confirm | Confirm GRN → update stock |
| GET  | /api/stock/levels | Current stock levels |
| GET  | /api/reports/sales-summary | Sales report |

Full API docs available at `/swagger` when running.

---

## EF Core — Working with Migrations

```bash
# Add a new migration after changing entities
dotnet ef migrations add <MigrationName> --project BTQMS.Infrastructure --startup-project BTQMS.API

# Apply migrations to database
dotnet ef database update --project BTQMS.Infrastructure --startup-project BTQMS.API

# Generate SQL script from migrations (for DBA review)
dotnet ef migrations script --project BTQMS.Infrastructure --startup-project BTQMS.API -o migration.sql
```

---

## Configuration Reference

| Key | Description | Where to store |
|-----|-------------|----------------|
| `ConnectionStrings:BTQMS` | SQL Server connection | Azure Key Vault |
| `Jwt:Key` | JWT signing secret (min 32 chars) | Azure Key Vault |
| `Azure:BlobStorage:ConnectionString` | Azure Blob for receipts | Azure Key Vault |
| `Azure:CommunicationServices:ConnectionString` | Email service | Azure Key Vault |
| `BTQMS:VATRegistrationNumber` | ZATCA VAT number | appsettings.json |
| `BTQMS:ReturnPolicyDays` | Return window (confirmed: 7) | appsettings.json |

---

## TODO — Sprint 1 onwards

Controllers marked `// TODO: implement` need service injection and logic:
- `ProductsController` — full CRUD, barcode lookup
- `StockController`    — levels, adjustments, stocktake
- `ReportsController`  — all 12 report types
- `ReceiptsController` — PDF generation, email send
- `CustomersController`— loyalty enrolment, points

Receipt PDF (QuestPDF) and email (Azure Communication Services)
are stubbed in `ReceiptService.cs` — implement in Sprint 5.

---

## Sprint 0 Checklist Status

- [x] S0-07 Clean Architecture solution structure
- [x] S0-08 EF Core 8 DbContext + entity configurations
- [x] S0-09 JWT auth — login endpoint + token generation
- [x] S0-10 User roles seeded (Owner, Manager, Cashier, Clerk)
- [x] S0-16 Swagger / OpenAPI configured
- [x] S0-17 AuditLog entity and repository ready
- [x] S0-20 ZATCA TLV QR encoder implemented (ZatcaService.cs)
- [ ] S0-01 Azure subscription — DevOps team
- [ ] S0-03 Azure App Service provisioned — DevOps
- [ ] S0-04 Azure Blob Storage provisioned — DevOps
- [ ] S0-05 Azure Key Vault — DevOps
- [ ] S0-06 GitHub Actions CI/CD pipeline — DevOps
- [ ] S0-13 Service Worker (Workbox) — Frontend team
- [ ] S0-14 Dexie.js offline schema — Frontend team
- [ ] S0-15 PWA manifest — Frontend team
- [ ] S0-18 End-to-end HTTPS staging deploy — Full team
- [ ] S0-19 Offline mode test — Frontend team
