using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Реєстрація, вхід і профіль. Перевірку паролів виконує Supabase Auth.</summary>
[Route("api/auth")]
public class AuthController(AppDbContext db, SupabaseAuthClient auth, VerifyAttempts attempts) : ApiControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult<RegisterResponse>> Register(RegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.DisplayName)) return Error("Вкажіть ім'я.");
        if (string.IsNullOrWhiteSpace(req.Email)) return Error("Вкажіть пошту.");
        if (PasswordRules.FirstError(req.Password) is string rule) return Error("Пароль не підходить: " + rule.ToLower() + ".");

        try
        {
            var s = await auth.SignUpAsync(req.Email.Trim(), req.Password, req.DisplayName.Trim());
            if (s is null) return new RegisterResponse(true, null); // код надіслано на пошту

            var profile = await EnsureProfileAsync(s.UserId, s.Email, req.DisplayName.Trim());
            return new RegisterResponse(false, ToResponse(s, profile));
        }
        catch (AuthException e) when (e.Code == "over_email_send_rate_limit")
        {
            // Повторна реєстрація тієї самої пошти: код уже надіслано хвилину тому — просто вводимо його.
            return new RegisterResponse(true, null);
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }
    }

    /// <summary>Підтвердження пошти кодом із листа.</summary>
    [AllowAnonymous]
    [HttpPost("verify")]
    public async Task<ActionResult<AuthResponse>> Verify(VerifyCodeRequest req)
    {
        string code = new((req.Code ?? "").Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(req.Email) || code.Length == 0) return Error("Введіть код із листа.");

        try
        {
            var s = await auth.VerifyEmailCodeAsync(req.Email.Trim(), code);
            attempts.Reset(req.Email);
            var profile = await EnsureProfileAsync(s.UserId, s.Email, s.DisplayName);
            return ToResponse(s, profile);
        }
        catch (AuthException e) when (e.Code == "otp_expired")
        {
            // Неправильний код. Після 10 невдалих спроб — новий код на пошту.
            if (!attempts.RegisterFailure(req.Email)) return Error(e.Message, code: e.Code);

            attempts.Reset(req.Email);
            try { await auth.ResendCodeAsync(req.Email.Trim()); }
            catch (AuthException) { /* ліміт листів — користувач може надіслати код пізніше кнопкою */ }
            return Error("Ви надто багато разів ввели код неправильно. Новий код надіслано на пошту.",
                code: "too_many_attempts");
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }
    }

    // ---------------- Забули пароль ----------------

    /// <summary>Надсилає на пошту код для зміни пароля.</summary>
    [AllowAnonymous]
    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ResendCodeRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email)) return Error("Вкажіть пошту.");
        try
        {
            await auth.SendRecoveryCodeAsync(req.Email.Trim());
            attempts.Reset(req.Email);
            return NoContent(); // відповідь однакова, навіть якщо такої пошти немає — щоб не підказувати, які адреси існують
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }
    }

    /// <summary>Перевіряє код і встановлює новий пароль. Після цього користувач увійшов.</summary>
    [AllowAnonymous]
    [HttpPost("reset")]
    public async Task<ActionResult<AuthResponse>> Reset(ResetPasswordRequest req)
    {
        string code = new((req.Code ?? "").Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(req.Email) || code.Length == 0) return Error("Введіть код із листа.");
        if (PasswordRules.FirstError(req.NewPassword) is string rule) return Error("Пароль не підходить: " + rule.ToLower() + ".");

        SupabaseAuthClient.Session s;
        try
        {
            s = await auth.VerifyRecoveryCodeAsync(req.Email.Trim(), code);
            attempts.Reset(req.Email);
        }
        catch (AuthException e) when (e.Code == "otp_expired")
        {
            if (!attempts.RegisterFailure(req.Email)) return Error(e.Message, code: e.Code);

            attempts.Reset(req.Email);
            try { await auth.SendRecoveryCodeAsync(req.Email.Trim()); } catch (AuthException) { }
            return Error("Ви надто багато разів ввели код неправильно. Новий код надіслано на пошту.",
                code: "too_many_attempts");
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }

        try
        {
            await auth.UpdatePasswordAsync(s.AccessToken, req.NewPassword);
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }

        var profile = await EnsureProfileAsync(s.UserId, s.Email, s.DisplayName);
        return ToResponse(s, profile);
    }

    // ---------------- Вхід через Google ----------------

    /// <summary>Перенаправляє на сторінку входу Google (через Supabase).</summary>
    [AllowAnonymous]
    [HttpGet("google")]
    public async Task<IActionResult> Google()
    {
        // Якщо Google не увімкнено, Supabase показав би незрозумілу помилку — повертаємо на вхід із поясненням.
        if (!await auth.IsGoogleEnabledAsync()) return Redirect("/login?error=google_disabled");
        return Redirect(auth.GoogleSignInUrl($"{Request.Scheme}://{Request.Host}/auth/callback"));
    }

    /// <summary>
    /// Supabase повернув користувача з Google разом із токеном.
    /// Токен уже перевірено (атрибут [Authorize] класу), тут лише створюємо профіль.
    /// </summary>
    [HttpPost("oauth")]
    public async Task<ActionResult<AuthResponse>> OAuth(OAuthSessionRequest req)
    {
        string accessToken = Request.Headers.Authorization.ToString()["Bearer ".Length..];
        string email = User.FindFirst("email")?.Value ?? "";
        string? name = null;

        // Ім'я з Google лежить у полі user_metadata токена.
        if (User.FindFirst("user_metadata")?.Value is string meta)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(meta);
                foreach (var key in new[] { "display_name", "full_name", "name" })
                    if (doc.RootElement.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } n)
                    {
                        name = n;
                        break;
                    }
            }
            catch (System.Text.Json.JsonException) { }
        }

        var profile = await EnsureProfileAsync(UserId, email, name);
        var session = new SupabaseAuthClient.Session(accessToken, req.RefreshToken, req.ExpiresIn, UserId, email, name);
        return ToResponse(session, profile);
    }

    /// <summary>Надіслати код ще раз.</summary>
    [AllowAnonymous]
    [HttpPost("resend")]
    public async Task<IActionResult> Resend(ResendCodeRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email)) return Error("Вкажіть пошту.");
        try
        {
            await auth.ResendCodeAsync(req.Email.Trim());
            attempts.Reset(req.Email);
            return NoContent();
        }
        catch (AuthException e) { return Error(e.Message, code: e.Code); }
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req)
    {
        try
        {
            var s = await auth.SignInAsync(req.Email.Trim(), req.Password);
            var profile = await EnsureProfileAsync(s.UserId, s.Email, s.DisplayName);
            return ToResponse(s, profile);
        }
        catch (AuthException e) when (e.Code == "email_not_confirmed")
        {
            // Пароль правильний, але пошту не підтверджено: надсилаємо новий код і просимо його ввести.
            try { await auth.ResendCodeAsync(req.Email.Trim()); } catch (AuthException) { /* код уже надіслано нещодавно */ }
            return Error(e.Message, StatusCodes.Status403Forbidden, e.Code);
        }
        catch (AuthException e) { return Error(e.Message, StatusCodes.Status401Unauthorized, e.Code); }
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest req)
    {
        try
        {
            var s = await auth.RefreshAsync(req.RefreshToken);
            var profile = await EnsureProfileAsync(s.UserId, s.Email, null);
            return ToResponse(s, profile);
        }
        catch (AuthException e) { return Error(e.Message, StatusCodes.Status401Unauthorized); }
    }

    [HttpGet("me")]
    public async Task<ActionResult<ProfileDto>> Me()
    {
        var p = await db.Profiles.FindAsync(UserId);
        if (p is null) return NotFoundError();
        return ToDto(p);
    }

    /// <summary>Особиста аналітика: час за тестами, пройдені тести, улюблена тема, власні тести й набори.</summary>
    [HttpGet("me/stats")]
    public async Task<ProfileStatsDto> MyStats()
    {
        // Включно з архівом: архів лише ховає спроби з історії, але навчання було.
        var finished = await db.Attempts
            .Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress && a.FinishedAt != null)
            .Select(a => new { a.TestId, a.StartedAt, FinishedAt = a.FinishedAt!.Value, a.Test.Topic })
            .ToListAsync();

        // Одна спроба рахується не довше 3 годин — щоб забута відкрита вкладка не спотворювала підсумок.
        var maxPerAttempt = TimeSpan.FromHours(3);
        long seconds = finished.Sum(a =>
        {
            var d = a.FinishedAt - a.StartedAt;
            if (d < TimeSpan.Zero) d = TimeSpan.Zero;
            return (long)(d > maxPerAttempt ? maxPerAttempt : d).TotalSeconds;
        });

        var favorite = finished.Where(a => !string.IsNullOrWhiteSpace(a.Topic))
            .GroupBy(a => a.Topic!.Trim())
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Max(a => a.FinishedAt))
            .FirstOrDefault();

        return new ProfileStatsDto
        {
            StudySeconds = seconds,
            TestsPassed = finished.Select(a => a.TestId).Distinct().Count(),
            AttemptsCount = finished.Count,
            FavoriteTopic = favorite?.Key,
            FavoriteTopicAttempts = favorite?.Count() ?? 0,
            MyTests = await db.Tests.CountAsync(t => t.AuthorId == UserId),
            MyDecks = await db.Decks.CountAsync(d => d.AuthorId == UserId),
        };
    }

    [HttpPut("me")]
    public async Task<ActionResult<ProfileDto>> UpdateMe(ProfileDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.DisplayName)) return Error("Ім'я не може бути порожнім.");
        var p = await db.Profiles.FindAsync(UserId);
        if (p is null) return NotFoundError();
        p.DisplayName = dto.DisplayName.Trim();
        p.AvatarUrl = dto.AvatarUrl;
        await db.SaveChangesAsync();
        return ToDto(p);
    }

    /// <summary>
    /// Вибір типу облікового запису: при першому вході або пізніше в профілі.
    /// Якщо викладач стає учнем, його публічні матеріали зникають із пошуку:
    /// тести стають закритими, а набори карток — доступними за посиланням.
    /// </summary>
    [HttpPut("me/role")]
    public async Task<ActionResult<ProfileDto>> SetRole(SetRoleRequest req)
    {
        if (!Enum.IsDefined(req.Role)) return Error("Оберіть тип облікового запису.");
        var p = await db.Profiles.FindAsync(UserId);
        if (p is null) return NotFoundError();

        if (req.Role == UserRole.Student && p.Role == UserRole.Teacher)
        {
            await db.Tests.Where(t => t.AuthorId == UserId && t.Visibility == Visibility.Public)
                .ExecuteUpdateAsync(x => x.SetProperty(t => t.Visibility, Visibility.Private));
            await db.Decks.Where(d => d.AuthorId == UserId && d.Visibility == Visibility.Public)
                .ExecuteUpdateAsync(x => x.SetProperty(d => d.Visibility, Visibility.Link));
        }
        p.Role = req.Role;
        await db.SaveChangesAsync();
        return ToDto(p);
    }

    /// <summary>Створює рядок у profiles, якщо його ще немає.</summary>
    async Task<Profile> EnsureProfileAsync(Guid id, string email, string? displayName)
    {
        var p = await db.Profiles.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null)
        {
            p = new Profile { Id = id, PublicId = await UniquePublicIdAsync(), Email = email, DisplayName = displayName ?? email.Split('@')[0] };
            db.Profiles.Add(p);
            // Перший вхід з двох вкладок одночасно: профіль уже створив інший запит — беремо його.
            if (!await db.TrySaveNewAsync())
                p = await db.Profiles.FirstAsync(x => x.Id == id);
        }
        else if (string.IsNullOrEmpty(p.PublicId))
        {
            p.PublicId = await UniquePublicIdAsync();
            await db.SaveChangesAsync();
        }
        return p;
    }

    async Task<string> UniquePublicIdAsync()
    {
        while (true)
        {
            var code = Queries.NewAccessCode();
            if (!await db.Profiles.AnyAsync(x => x.PublicId == code)) return code;
        }
    }

    static AuthResponse ToResponse(SupabaseAuthClient.Session s, Profile p) =>
        new(s.AccessToken, s.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(s.ExpiresIn), p.Id, p.Email, p.DisplayName, p.AvatarUrl, p.Role);

    static ProfileDto ToDto(Profile p) =>
        new() { Id = p.Id, PublicId = p.PublicId, DisplayName = p.DisplayName, Email = p.Email, AvatarUrl = p.AvatarUrl, Role = p.Role };
}
