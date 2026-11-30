using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

var builder = WebApplication.CreateBuilder(args);

// ---------- Налаштування Supabase (appsettings.json → "Supabase") ----------
builder.Services.Configure<SupabaseOptions>(builder.Configuration.GetSection("Supabase"));

// ---------- База даних: PostgreSQL у Supabase через Entity Framework Core ----------
// Supabase у режимі Session pooler пропускає лише 15 одночасних з'єднань на проєкт.
// Без обмеження пул Npgsql (до 100 з'єднань) під навантаженням перевищує цю межу,
// і зайві запити падають з помилкою «max clients reached». Тому обмежуємо пул:
// запити, яким не вистачило з'єднання, чекають у черзі, а не завершуються помилкою.
const int MaxDbConnections = 10;
var dbConnection = new NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("Db"));
if (dbConnection.MaxPoolSize > MaxDbConnections) dbConnection.MaxPoolSize = MaxDbConnections;

builder.Services.AddDbContext<AppDbContext>(o => o
    .UseNpgsql(dbConnection.ConnectionString)
    .UseSnakeCaseNamingConvention());

// ---------- Сервіси застосунку ----------
builder.Services.AddHttpClient();
builder.Services.AddHttpClient<SupabaseAuthClient>();
builder.Services.AddHttpClient<StorageService>();
builder.Services.AddSingleton<SupabaseJwks>();
builder.Services.AddSingleton<VerifyAttempts>();
builder.Services.AddScoped<AttemptService>();
builder.Services.AddSingleton<ActivityTracker>();
builder.Services.AddDataProtection();
builder.Services.AddSingleton<TestPasswordVault>();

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

// Запит користувача, що увійшов, позначає його як «був сьогодні» (у базі — не частіше разу на 10 хвилин).
// Якщо профілю ще немає (перший вхід через Google створює його саме в цьому запиті), пробуємо ще раз після обробки.
app.Use(async (ctx, next) =>
{
    if (!Guid.TryParse(ctx.User.FindFirst("sub")?.Value, out var userId))
    {
        await next();
        return;
    }

    var tracker = ctx.RequestServices.GetRequiredService<ActivityTracker>();
    async Task<bool> TrySave()
    {
        if (!tracker.ShouldSave(userId)) return true;
        var now = DateTimeOffset.UtcNow;
        int updated = await ctx.RequestServices.GetRequiredService<AppDbContext>().Profiles
            .Where(p => p.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LastSeenAt, now));
        if (updated == 0) return false;
        tracker.MarkSaved(userId, now);
        return true;
    }

    bool saved = await TrySave();
    await next();
    if (!saved) await TrySave();
});

app.MapControllers();
app.MapFallbackToFile("index.html"); // усі інші адреси — це сторінки клієнта

app.Run();
