using BTQMS.API.Middleware;
using BTQMS.Application.DTOs;
using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Application.Services;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using BTQMS.Infrastructure.Repositories;
using BTQMS.Infrastructure.Repositories;
using BTQMS.Infrastructure.Services;
using FluentValidation;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Text;

// ── Serilog bootstrap logger ──────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ── Serilog ───────────────────────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, lc) => lc
        .ReadFrom.Configuration(ctx.Configuration)
        .WriteTo.Console()
        .WriteTo.File("logs/bms-.log", rollingInterval: RollingInterval.Day));

    // ── Database ──────────────────────────────────────────────────────────────
    builder.Services.AddDbContext<BtqmsDbContext>(options =>
        options.UseSqlServer(
            builder.Configuration.GetConnectionString("BTQMS"),
            sql =>
            {
          //      sql.EnableRetryOnFailure(maxRetryCount: 3);
                sql.CommandTimeout(30);
                sql.MigrationsAssembly("BTQMS.Infrastructure");
            }));

    // ── JWT Authentication ────────────────────────────────────────────────────
    // Prevent ASP.NET Core from remapping JWT claim names (e.g. "sub" → NameIdentifier)
    Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler.DefaultInboundClaimTypeMap.Clear();
    System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

    var jwtKey     = builder.Configuration["Jwt:Key"]
        ?? throw new InvalidOperationException("JWT Key not configured.");
    var jwtIssuer  = builder.Configuration["Jwt:Issuer"]  ?? "BTQMS";
    var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "BTQMS";

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer           = true,
                ValidateAudience         = true,
                ValidateLifetime         = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer              = jwtIssuer,
                ValidAudience            = jwtAudience,
                IssuerSigningKey         = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)),
                ClockSkew                = TimeSpan.FromMinutes(1),
                RoleClaimType = "role",   // ← ADD THIS LINE
                NameClaimType = "sub",    // ← ADD THIS LINE
            };
        });

    builder.Services.AddAuthorization();

    // ── Application Services ──────────────────────────────────────────────────
    builder.Services.AddScoped<IUnitOfWork,          UnitOfWork>();
   // builder.Services.AddScoped<IPosService,          PosService>();
    builder.Services.AddScoped<IGrnService,          GrnService>();
    builder.Services.AddScoped<IReceiptNumberService,ReceiptNumberService>();
    builder.Services.AddScoped<IZatcaService,        ZatcaService>();
    builder.Services.AddScoped<IReceiptService,      ReceiptService>();
    builder.Services.AddScoped<IAuthService,         AuthService>();

    // ── CORS — allow React dev server ─────────────────────────────────────────
    builder.Services.AddCors(opts => opts.AddPolicy("BtqmsCors", policy =>
        policy.WithOrigins(
                "http://localhost:3000",   // React dev server
                "http://localhost:5001",   // React dev server
                "https://boutique.sa")     // Production domain
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()));

    // ── Rate limiting ─────────────────────────────────────────────────────────
    builder.Services.AddRateLimiter(options =>
    {
        options.AddFixedWindowLimiter("api", o =>
        {
            o.Window            = TimeSpan.FromMinutes(1);
            o.PermitLimit       = 100;
            o.QueueProcessingOrder = System.Threading.RateLimiting.QueueProcessingOrder.OldestFirst;
            o.QueueLimit        = 10;
        });
        options.AddFixedWindowLimiter("login", o =>
        {
            o.Window            = TimeSpan.FromMinutes(1);
            o.PermitLimit       = 10;
            o.QueueLimit        = 0;
        });
    });

    // ── Controllers + Swagger ─────────────────────────────────────────────────
    builder.Services.AddControllers()
        .AddJsonOptions(opts =>
        {
            opts.JsonSerializerOptions.PropertyNamingPolicy =
                System.Text.Json.JsonNamingPolicy.CamelCase;
        });

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(c =>
    {
        c.SwaggerDoc("v1", new OpenApiInfo
        {
            Title       = "BTQMS API",
            Version     = "v1",
            Description = "Boutique Management System — REST API"
        });
        c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            In          = ParameterLocation.Header,
            Description = "Enter: Bearer {token}",
            Name        = "Authorization",
            Type        = SecuritySchemeType.ApiKey
        });
        c.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id   = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
    });

    // ── Health checks ─────────────────────────────────────────────────────────
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<BtqmsDbContext>("database");
    builder.Services.AddScoped<IProductService, ProductService>();
    builder.Services.AddScoped<IBarcodeService, BarcodeService>();

    // Replace stub repositories with V2 implementations
    builder.Services.AddScoped<IProductRepository, ProductRepositoryV2>();
    builder.Services.AddScoped<IProductVariantRepository, ProductVariantRepositoryV2>();

    // FluentValidation
    builder.Services.AddScoped<IValidator<CreateProductRequest>, CreateProductValidator>();
    builder.Services.AddScoped<IValidator<CreateVariantRequest>, CreateVariantValidator>();

    // Sprint 2 — Inventory Receiving
    builder.Services.AddScoped<ISupplierService, SupplierService>();
    builder.Services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
    builder.Services.AddScoped<IGRNService, GRNService>();

    // Sprint 2 — Repository V2 replacements
    builder.Services.AddScoped<ISupplierRepository, SupplierRepositoryV2>();
    builder.Services.AddScoped<IPurchaseOrderRepository, PurchaseOrderRepositoryV2>();
    builder.Services.AddScoped<IGRNRepository, GRNRepositoryV2>();

    // Sprint 2 — Validators
    builder.Services.AddScoped<IValidator<CreateSupplierRequest>, CreateSupplierValidator>();
    builder.Services.AddScoped<IValidator<CreatePORequest>, CreatePOValidator>();
    builder.Services.AddScoped<IValidator<CreateGRNRequest>, CreateGRNValidator>();
    builder.Services.AddScoped<ICustomerService, CustomerService>();
    builder.Services.AddScoped<ICustomerRepository, CustomerRepositoryV2>();
    // Sprint 3 — Stock Management
    builder.Services.AddScoped<IStockService, StockService>();
    builder.Services.AddScoped<IStocktakeService, StocktakeService>();

    // Validators
    builder.Services.AddScoped<IValidator<CreateStockAdjustmentRequest>, CreateStockAdjustmentValidator>();
    builder.Services.AddScoped<IValidator<RecordStocktakeCountRequest>, RecordStocktakeCountValidator>();

    // Sprint 4 — POS
    builder.Services.AddScoped<IPOSService, POSService>();
    builder.Services.AddScoped<IValidator<CreateTransactionRequest>, CreateTransactionValidator>();
    builder.Services.AddScoped<IValidator<ProcessPaymentRequest>, ProcessPaymentValidator>();
    builder.Services.AddScoped<IValidator<CreateReturnRequest>, CreateReturnValidator>();
    
    // Sprint 5 — Payment & Receipts
    builder.Services.AddScoped<IReceiptAppService, ReceiptAppService>();
    builder.Services.AddScoped<IQrImageService, QrImageService>();
    builder.Services.AddScoped<ReceiptPdfGenerator>();
  
    // Payment Gateway — Phase 1 uses manual terminal entry
    // (Q7: acquiring bank still TBD — swap IPaymentGatewayProvider once selected)
    builder.Services.AddScoped<IPaymentGatewayService, PaymentGatewayService>();
    builder.Services.AddScoped<IPaymentGatewayProvider, ManualTerminalProvider>();

    // Validators
    builder.Services.AddScoped<IValidator<SendReceiptRequest>, SendReceiptValidator>();

    // Sprint 6 — Users, Settings, AuditLog
    builder.Services.AddScoped<IUserService, UserService>();
 //   builder.Services.AddScoped<ISettingsService, SettingsService>();
    builder.Services.AddScoped<IAuditLogService, AuditLogService>();

    // Repositories
    builder.Services.AddScoped<IUserRepository, UserRepositoryV2>();
    builder.Services.AddScoped<IBranchRepository, BranchRepository>();
    builder.Services.AddScoped<IAuditLogRepository, AuditLogRepositoryV2>();

    // Validators
    builder.Services.AddScoped<IValidator<CreateUserRequest>, CreateUserValidator>();
    builder.Services.AddScoped<IValidator<ChangePasswordRequest>, ChangePasswordValidator>();
    builder.Services.AddScoped<IValidator<UpdateSystemSettingsRequest>, UpdateSystemSettingsValidator>();
    //Reports Service
    builder.Services.AddScoped<IReportsService, ReportsService>();
    // Product Images
    builder.Services.AddScoped<IProductImageService, ProductImageService>();
   // builder.Services.AddScoped<IBlobStorageService, AzureBlobStorageService>();
    builder.Services.AddScoped<IProductImageRepository, ProductImageRepository>();
    builder.Services.AddScoped<IBlobStorageService, LocalStorageService>();

    //System Settings Service V2
    builder.Services.AddScoped<ISettingsService, SettingsServiceV2>();

        // Notifications
    builder.Services.AddScoped<INotificationService, NotificationService>();

    // Register all providers — IEnumerable<INotificationProvider> is auto-resolved
    //For Azure email service, uncomment the following lines
    //    builder.Services.AddScoped<IEmailService, AzureEmailService>();
    //    builder.Services.AddScoped<INotificationProvider, EmailNotificationProvider>();
    builder.Services.AddScoped<IEmailService, SmtpEmailService>();
    builder.Services.AddScoped<SmtpEmailService>();   // also register directly for injection
    builder.Services.AddScoped<INotificationProvider, SmtpEmailNotificationProvider>();

    builder.Services.AddScoped<INotificationProvider, SMSNotificationProvider>();
    builder.Services.AddScoped<INotificationProvider, WhatsAppNotificationProvider>();

    // HttpClient for Taqnyat SMS
    builder.Services.AddHttpClient("Taqnyat", client =>
    {
        client.BaseAddress = new Uri("https://api.taqnyat.sa/");
        client.Timeout = TimeSpan.FromSeconds(10);
    });

    // Notification log repository
    builder.Services.AddScoped<INotificationLogRepository, NotificationLogRepository>();
    var app = builder.Build();


    // Serve default static files from wwwroot (e.g. wwwroot/index.html)
    app.UseDefaultFiles();
    app.UseStaticFiles();

    // Serve variant images from local/network drive
    var imagesPath = builder.Configuration["LocalStorage:ImagesPath"]!;
    if (!Directory.Exists(imagesPath))
        Directory.CreateDirectory(imagesPath);

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(imagesPath),
        RequestPath = "/images",
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers.Append(
                "Access-Control-Allow-Origin", "*");
            ctx.Context.Response.Headers.Append(
                "Cache-Control", "public, max-age=86400");
        }
    });

    // ── Auto-migrate on startup (dev/staging only) ────────────────────────────
    if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BtqmsDbContext>();
        await db.Database.MigrateAsync();
        Log.Information("Database migrations applied.");
    }

    // ── Middleware pipeline ───────────────────────────────────────────────────
    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/swagger/v1/swagger.json", "BTQMS API v1");
            c.RoutePrefix = "swagger";
        });
    }

    app.UseCors("BtqmsCors");
    app.UseHttpsRedirection();
       app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    // Global exception handler
    app.UseMiddleware<ExceptionMiddleware>();

    app.MapControllers();
    app.MapHealthChecks("/health");

    Log.Information("BTQMS API starting on {Environment}", app.Environment.EnvironmentName);
    await app.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "BTQMS API failed to start.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
