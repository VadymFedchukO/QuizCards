using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using QuizCards.Shared;

namespace QuizCards.Client.Services;

/// <summary>
/// Вхід, реєстрація і вихід. Сеанс (токени) зберігається в браузері:
/// у localStorage, якщо обрано «Запам'ятати мене», інакше в sessionStorage (зникає після закриття браузера).
/// Blazor через цей клас знає, чи користувач увійшов.
/// </summary>
public class AuthService(HttpClient http, IJSRuntime js) : AuthenticationStateProvider
{
    const string StorageKey = "quizcards.session";

    /// <summary>Адреса аватара користувача (порожньо, якщо фото немає).</summary>
    public const string AvatarClaim = "avatar_url";
    readonly SemaphoreSlim _refreshLock = new(1, 1);
    AuthResponse? _session;
    bool _loaded;
    bool _remember = true;

    /// <summary>Тип облікового запису поточного користувача (null — ще не обрано або не увійшов).</summary>
    public UserRole? Role => _session?.Role;

    public bool IsTeacher => Role == UserRole.Teacher;

    /// <summary>Обрати або змінити тип облікового запису. Повертає помилку або null.</summary>
    public async Task<ApiError?> SetRoleAsync(UserRole role)
    {
        var token = await GetAccessTokenAsync();
        if (token is null || _session is null) return new ApiError(L.T("Сеанс завершився. Увійдіть ще раз."));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "api/auth/me/role") { Content = JsonContent.Create(new SetRoleRequest(role)) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var resp = await http.SendAsync(request);
            if (!resp.IsSuccessStatusCode) return await ApiClient.ReadErrorAsync(resp);
            await SaveAsync(_session with { Role = role }, _remember);
            return null;
        }
        catch (HttpRequestException)
        {
            return new ApiError(L.T("Немає з'єднання з сервером."));
        }
    }

    /// <summary>Сеанси, збережені до появи ролей, не мають поля Role — підтягуємо його з профілю.</summary>
    public async Task SyncRoleAsync(ProfileDto me)
    {
        if (_session is null || _session.Role == me.Role) return;
        await SaveAsync(_session with { Role = me.Role }, _remember);
    }

    public async Task<AuthResponse?> GetSessionAsync()
    {
        if (!_loaded)
        {
            var json = await js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            _remember = json != null;
            json ??= await js.InvokeAsync<string?>("sessionStorage.getItem", StorageKey);
            _session = json is null ? null : JsonSerializer.Deserialize<AuthResponse>(json);
            _remember = _session is null || _remember;
            _loaded = true;
        }
        return _session;
    }

    /// <summary>Токен для запитів до API. Якщо він от-от закінчиться — оновлюємо.</summary>
    public async Task<string?> GetAccessTokenAsync()
    {
        var s = await GetSessionAsync();
        if (s is null) return null;
        if (s.ExpiresAt - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(1)) return s.AccessToken;

        await _refreshLock.WaitAsync();
        try
        {
            if (_session is { } current && current.ExpiresAt - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(1))
                return current.AccessToken; // інший запит уже оновив токен

            var resp = await http.PostAsJsonAsync("api/auth/refresh", new RefreshRequest(s.RefreshToken));
            if (!resp.IsSuccessStatusCode)
            {
                await LogoutAsync();
                return null;
            }
            await SaveAsync((await resp.Content.ReadFromJsonAsync<AuthResponse>())!, _remember);
            return _session!.AccessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    // ---------------- Вхід і реєстрація ----------------

    /// <summary>Вхід. Повертає помилку або null, якщо вхід успішний.
    /// Code = «email_not_confirmed» означає, що треба ввести код із листа.</summary>
    public async Task<ApiError?> LoginAsync(LoginRequest req, bool remember)
    {
        var (resp, error) = await PostAsync("api/auth/login", req);
        if (error != null) return error;
        await SaveAsync((await resp!.Content.ReadFromJsonAsync<AuthResponse>())!, remember);
        return null;
    }

    /// <summary>Реєстрація. Якщо NeedsConfirmation = true — на пошту надіслано код.</summary>
    public async Task<(ApiError? Error, bool NeedsConfirmation)> RegisterAsync(RegisterRequest req)
    {
        var (resp, error) = await PostAsync("api/auth/register", req);
        if (error != null) return (error, false);

        var result = (await resp!.Content.ReadFromJsonAsync<RegisterResponse>())!;
        if (result.Session != null) await SaveAsync(result.Session, true);
        return (null, result.NeedsConfirmation);
    }

    /// <summary>Підтвердження пошти кодом. Після успіху користувач увійшов.</summary>
    public async Task<ApiError?> VerifyCodeAsync(string email, string code)
    {
        var (resp, error) = await PostAsync("api/auth/verify", new VerifyCodeRequest(email, code));
        if (error != null) return error;
        await SaveAsync((await resp!.Content.ReadFromJsonAsync<AuthResponse>())!, true);
        return null;
    }

    /// <summary>Надіслати код підтвердження ще раз.</summary>
    public async Task<ApiError?> ResendCodeAsync(string email) =>
        (await PostAsync("api/auth/resend", new ResendCodeRequest(email))).Error;

    // ---------------- Відновлення пароля ----------------

    /// <summary>Надіслати на пошту код для зміни пароля.</summary>
    public async Task<ApiError?> SendResetCodeAsync(string email) =>
        (await PostAsync("api/auth/forgot", new ResendCodeRequest(email))).Error;

    /// <summary>Новий пароль за кодом із листа. Після успіху користувач увійшов.</summary>
    public async Task<ApiError?> ResetPasswordAsync(ResetPasswordRequest req)
    {
        var (resp, error) = await PostAsync("api/auth/reset", req);
        if (error != null) return error;
        await SaveAsync((await resp!.Content.ReadFromJsonAsync<AuthResponse>())!, true);
        return null;
    }

    // ---------------- Вхід через Google ----------------

    /// <summary>
    /// Після входу через Google Supabase повертає токени в адресі сторінки.
    /// Сервер перевіряє токен і створює профіль, якщо його ще немає.
    /// </summary>
    public async Task<ApiError?> CompleteOAuthAsync(string accessToken, string refreshToken, int expiresIn)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/oauth")
            {
                Content = JsonContent.Create(new OAuthSessionRequest(refreshToken, expiresIn))
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var resp = await http.SendAsync(request);
            if (!resp.IsSuccessStatusCode) return await ApiClient.ReadErrorAsync(resp);
            await SaveAsync((await resp.Content.ReadFromJsonAsync<AuthResponse>())!, true);
            return null;
        }
        catch (HttpRequestException)
        {
            return new ApiError(L.T("Немає з'єднання з сервером."));
        }
    }

    // ---------------- Сеанс ----------------

    public async Task LogoutAsync()
    {
        _session = null;
        await js.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        await js.InvokeVoidAsync("sessionStorage.removeItem", StorageKey);
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    /// <summary>Оновити ім'я та аватар у збереженому сеансі після зміни профілю.</summary>
    public async Task UpdateProfileAsync(string name, string? avatarUrl)
    {
        if (_session is null) return;
        await SaveAsync(_session with { DisplayName = name, AvatarUrl = avatarUrl }, _remember);
    }

    async Task SaveAsync(AuthResponse session, bool remember)
    {
        _session = session;
        _remember = remember;
        _loaded = true;

        var json = JsonSerializer.Serialize(session);
        string keep = remember ? "localStorage" : "sessionStorage";
        string drop = remember ? "sessionStorage" : "localStorage";
        await js.InvokeVoidAsync($"{keep}.setItem", StorageKey, json);
        await js.InvokeVoidAsync($"{drop}.removeItem", StorageKey);

        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    /// <summary>POST без токена (для входу ще немає сеансу).</summary>
    async Task<(HttpResponseMessage? Response, ApiError? Error)> PostAsync(string url, object body)
    {
        try
        {
            var resp = await http.PostAsJsonAsync(url, body);
            if (!resp.IsSuccessStatusCode) return (null, await ApiClient.ReadErrorAsync(resp));
            return (resp, null);
        }
        catch (HttpRequestException)
        {
            return (null, new ApiError(L.T("Немає з'єднання з сервером.")));
        }
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var s = await GetSessionAsync();
        if (s is null) return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, s.UserId.ToString()),
            new Claim(ClaimTypes.Name, s.DisplayName),
            new Claim(ClaimTypes.Email, s.Email),
            new Claim(AvatarClaim, s.AvatarUrl ?? ""),
            new Claim(ClaimTypes.Role, s.Role?.ToString() ?? "")
        ], authenticationType: "supabase");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }
}
