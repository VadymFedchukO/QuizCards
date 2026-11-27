using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

var builder = WebApplication.CreateBuilder(args);

// ---------- Налаштування Supabase (appsettings.json → "Supabase") ----------
builder.Services.Configure<SupabaseOptions>(builder.Configuration.GetSection("Supabase"));

// ---------- База даних: PostgreSQL у Supabase через Entity Framework Core ----------
builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Db"))
    .UseSnakeCaseNamingConvention());

// ---------- Сервіси застосунку ----------
builder.Services.AddHttpClient();
builder.Services.AddHttpClient<SupabaseAuthClient>();
builder.Services.AddHttpClient<StorageService>();
builder.Services.AddSingleton<SupabaseJwks>();
builder.Services.AddSingleton<VerifyAttempts>();
builder.Services.AddScoped<AttemptService>();
builder.Services.AddSingleton<OnlineTracker>();

// ---------- Автентифікація: перевірка JWT-токенів, виданих Supabase Auth ----------
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<SupabaseJwks, IOptions<SupabaseOptions>>((o, jwks, supabase) =>
    {
        o.MapInboundClaims = false; // залишаємо оригінальні назви полів ("sub", "email")
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = supabase.Value.Issuer,
            ValidAudience = "authenticated",
            IssuerSigningKeyResolver = (_, _, kid, _) => jwks.GetKeys(kid),
            NameClaimType = "email"
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllers();
builder.Services.AddOpenApi(); // опис API: /openapi/v1.json

var app = builder.Build();

// Під час запуску: створити/оновити таблиці (міграції EF Core) і бакет для зображень.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();

    // Лише для розробки: dotnet run -- --seed-demo / --unseed-demo (див. Data/DemoSeeder.cs)
    if (app.Environment.IsDevelopment() && (args.Contains("--seed-demo") || args.Contains("--unseed-demo")))
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (args.Contains("--seed-demo")) await DemoSeeder.SeedAsync(db);
        else await DemoSeeder.UnseedAsync(db);
        return;
    }

    await scope.ServiceProvider.GetRequiredService<StorageService>().EnsureBucketAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
    app.MapOpenApi();
}

// Невідомі помилки — у вигляді зрозумілого повідомлення, а не сторінки зі стеком.
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await ctx.Response.WriteAsJsonAsync(new ApiError("Сталася помилка на сервері. Спробуйте ще раз."));
}));

app.MapStaticAssets(); // віддає файли клієнтського застосунку Blazor (стилі, .js, .wasm)
app.UseAuthentication();
app.UseAuthorization();

// Кожен запит користувача, що увійшов, оновлює його «востаннє онлайн».
app.Use(async (ctx, next) =>
{
    if (Guid.TryParse(ctx.User.FindFirst("sub")?.Value, out var userId))
        ctx.RequestServices.GetRequiredService<OnlineTracker>().Touch(userId);
    await next();
});

app.MapControllers();
app.MapFallbackToFile("index.html"); // усі інші адреси — це сторінки клієнта

app.Run();
