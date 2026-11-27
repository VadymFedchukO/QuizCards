using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace QuizCards.Server.Services;

/// <summary>Налаштування з appsettings.json → розділ "Supabase".</summary>
public class SupabaseOptions
{
    public string Url { get; set; } = "";
    public string AnonKey { get; set; } = "";
    public string ServiceKey { get; set; } = "";

    /// <summary>Лише для старих проєктів із симетричним ключем (HS256). Зазвичай порожнє.</summary>
    public string? JwtSecret { get; set; }

    public string BaseUrl => Url.TrimEnd('/');
    public string Issuer => $"{BaseUrl}/auth/v1";
}

/// <summary>Помилка, текст якої можна показати користувачу.</summary>
public class AuthException(string message, string? code = null) : Exception(message)
{
    /// <summary>Код помилки Supabase, наприклад «email_not_confirmed».</summary>
    public string? Code { get; } = code;
}

/// <summary>
/// Звернення до Supabase Auth (реєстрація, вхід, оновлення токена).
/// Паролі сервер не зберігає — цим займається Supabase.
/// </summary>
public class SupabaseAuthClient(HttpClient http, IOptions<SupabaseOptions> options)
{
    readonly SupabaseOptions _o = options.Value;

    public record Session(string AccessToken, string RefreshToken, int ExpiresIn, Guid UserId, string Email, string? DisplayName);

    /// <summary>
    /// Реєстрація. Якщо в Supabase увімкнено підтвердження пошти, сеансу ще немає —
    /// повертається null, а на пошту надходить код.
    /// </summary>
    public async Task<Session?> SignUpAsync(string email, string password, string displayName)
    {
        var json = await SendAsync("signup", new { email, password, data = new { display_name = displayName } });
        var session = ToSession(json, required: false);

        // Якщо пошта вже зареєстрована і підтверджена, Supabase (щоб не видавати, які адреси існують)
        // повертає «порожнього» користувача без identities і листа не надсилає.
        if (session is null)
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("identities", out var ids) &&
                ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() == 0)
                throw new AuthException("Користувач з такою поштою вже існує. Увійдіть.", "user_already_exists");
        }
        return session;
    }

    public async Task<Session> SignInAsync(string email, string password) =>
        ToSession(await SendAsync("token?grant_type=password", new { email, password }), required: true)!;

    public async Task<Session> RefreshAsync(string refreshToken) =>
        ToSession(await SendAsync("token?grant_type=refresh_token", new { refresh_token = refreshToken }), required: true)!;

    /// <summary>Перевірка коду з листа. Після успіху пошту підтверджено і видається сеанс.</summary>
    public async Task<Session> VerifyEmailCodeAsync(string email, string code) =>
        ToSession(await SendAsync("verify", new { type = "email", email, token = code }), required: true)!;

    /// <summary>Лист із кодом для відновлення пароля (шаблон «Reset Password» у Supabase).</summary>
    public Task SendRecoveryCodeAsync(string email) =>
        SendAsync("recover", new { email });

    /// <summary>Перевірка коду відновлення. Повертає сеанс, з яким можна змінити пароль.</summary>
    public async Task<Session> VerifyRecoveryCodeAsync(string email, string code) =>
        ToSession(await SendAsync("verify", new { type = "recovery", email, token = code }), required: true)!;

    /// <summary>Зміна пароля від імені користувача (потрібен його токен доступу).</summary>
    public Task UpdatePasswordAsync(string accessToken, string newPassword) =>
        SendAsync("user", new { password = newPassword }, HttpMethod.Put, accessToken);

    /// <summary>Чи увімкнено вхід через Google у налаштуваннях Supabase (Authentication → Providers).</summary>
    public async Task<bool> IsGoogleEnabledAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_o.Issuer}/settings");
        request.Headers.Add("apikey", _o.AnonKey);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode) return false;

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("external", out var ext) &&
               ext.TryGetProperty("google", out var google) && google.ValueKind == JsonValueKind.True;
    }

    /// <summary>Адреса, на яку треба перейти для входу через Google.</summary>
    public string GoogleSignInUrl(string returnTo) =>
        $"{_o.Issuer}/authorize?provider=google&redirect_to={Uri.EscapeDataString(returnTo)}";

    /// <summary>Надіслати код підтвердження ще раз.</summary>
    public Task ResendCodeAsync(string email) =>
        SendAsync("resend", new { type = "signup", email });

    static Session? ToSession(string json, bool required)
    {
        var data = JsonSerializer.Deserialize<GoTrueSession>(json);
        if (data?.AccessToken is null || data.User is null)
        {
            if (required) throw new AuthException("Supabase не повернув сеанс. Спробуйте ще раз.");
            return null;
        }
        return new Session(data.AccessToken, data.RefreshToken ?? "", data.ExpiresIn, data.User.Id,
            data.User.Email ?? "", data.User.Metadata?.DisplayName);
    }

    async Task<string> SendAsync(string path, object body, HttpMethod? method = null, string? accessToken = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, $"{_o.Issuer}/{path}")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("apikey", _o.AnonKey);
        if (accessToken != null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var (code, message) = TranslateError(json);
            throw new AuthException(message, code);
        }
        return json;
    }

    static (string Code, string Message) TranslateError(string json)
    {
        string raw = json;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            foreach (var key in new[] { "error_code", "msg", "error_description", "message" })
                if (root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                {
                    raw = v.GetString()!;
                    break;
                }
        }
        catch (JsonException) { }

        return (raw, raw switch
        {
            "invalid_credentials" or "Invalid login credentials" => "Неправильна пошта або пароль.",
            "user_already_exists" or "User already registered" => "Користувач з такою поштою вже існує.",
            "weak_password" => "Пароль занадто простий (мінімум 6 символів).",
            "email_not_confirmed" => "Пошту не підтверджено. Введіть код із листа.",
            "otp_expired" or "Token has expired or is invalid" => "Неправильний код або минув строк його дії.",
            "email_address_invalid" => "Ця адреса пошти не приймається. Вкажіть справжню пошту.",
            "same_password" => "Новий пароль має відрізнятися від старого.",
            "provider_disabled" or "Unsupported provider: provider is not enabled" => "Вхід через Google не увімкнено в налаштуваннях Supabase.",
            "signup_disabled" => "Реєстрацію вимкнено в налаштуваннях Supabase.",
            "validation_failed" => "Перевірте правильність пошти та пароля.",
            "over_request_rate_limit" => "Забагато спроб. Спробуйте за хвилину.",
            "over_email_send_rate_limit" => "Лист із кодом уже надіслано нещодавно. Новий можна запросити трохи пізніше.",
            "refresh_token_not_found" or "refresh_token_already_used" => "Сеанс завершився, увійдіть знову.",
            _ => "Помилка входу: " + raw
        });
    }

    class GoTrueSession
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("user")] public GoTrueUser? User { get; set; }
    }

    class GoTrueUser
    {
        [JsonPropertyName("id")] public Guid Id { get; set; }
        [JsonPropertyName("email")] public string? Email { get; set; }
        [JsonPropertyName("user_metadata")] public GoTrueMetadata? Metadata { get; set; }
    }

    class GoTrueMetadata
    {
        [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    }
}

/// <summary>
/// Публічні ключі Supabase для перевірки підпису JWT (JWKS).
/// Ключі кешуються на 1 годину; якщо з'явився новий ключ — перезавантажуються.
/// </summary>
public class SupabaseJwks(IHttpClientFactory httpFactory, IOptions<SupabaseOptions> options)
{
    readonly SupabaseOptions _o = options.Value;
    readonly object _lock = new();
    IList<SecurityKey> _keys = new List<SecurityKey>();
    DateTime _loadedAt = DateTime.MinValue;

    public IEnumerable<SecurityKey> GetKeys(string? kid)
    {
        if (!string.IsNullOrEmpty(_o.JwtSecret))
            return [new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(_o.JwtSecret))];

        lock (_lock)
        {
            bool unknownKid = kid != null && !_keys.Any(k => k.KeyId == kid);
            if (DateTime.UtcNow - _loadedAt > TimeSpan.FromHours(1) || (unknownKid && DateTime.UtcNow - _loadedAt > TimeSpan.FromSeconds(30)))
            {
                var json = httpFactory.CreateClient().GetStringAsync($"{_o.Issuer}/.well-known/jwks.json").GetAwaiter().GetResult();
                _keys = new JsonWebKeySet(json).GetSigningKeys();
                _loadedAt = DateTime.UtcNow;
            }
            return _keys;
        }
    }
}

/// <summary>Завантаження зображень у Supabase Storage (бакет "images", публічний).</summary>
public class StorageService(HttpClient http, IOptions<SupabaseOptions> options, ILogger<StorageService> log)
{
    public const string Bucket = "images";
    readonly SupabaseOptions _o = options.Value;

    HttpRequestMessage Request(HttpMethod method, string url)
    {
        var r = new HttpRequestMessage(method, url);
        r.Headers.Add("apikey", _o.ServiceKey);
        // Старі ключі (service_role) — це JWT, їх треба передати ще й як Bearer.
        // Нові ключі sb_secret_... передаються лише в заголовку apikey.
        if (_o.ServiceKey.StartsWith("eyJ"))
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _o.ServiceKey);
        return r;
    }

    /// <summary>Створює бакет під час запуску, якщо його ще немає.</summary>
    public async Task EnsureBucketAsync()
    {
        // Спершу перевіряємо список бакетів (GET завжди дає 200). Інакше POST на вже наявний бакет
        // щоразу отримує від Supabase 400 «Duplicate», і цей рядок засмічує журнал запуску.
        using (var list = Request(HttpMethod.Get, $"{_o.BaseUrl}/storage/v1/bucket"))
        using (var listResp = await http.SendAsync(list))
        {
            if (listResp.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync());
                if (doc.RootElement.ValueKind == JsonValueKind.Array &&
                    doc.RootElement.EnumerateArray().Any(b => b.TryGetProperty("id", out var id) && id.GetString() == Bucket))
                    return;
            }
            else
                log.LogWarning("Не вдалося отримати список бакетів: {Status} {Text}", listResp.StatusCode, await listResp.Content.ReadAsStringAsync());
        }

        using var r = Request(HttpMethod.Post, $"{_o.BaseUrl}/storage/v1/bucket");
        r.Content = JsonContent.Create(new { id = Bucket, name = Bucket, @public = true, file_size_limit = 5 * 1024 * 1024 });
        using var resp = await http.SendAsync(r);
        if (!resp.IsSuccessStatusCode)
        {
            var text = await resp.Content.ReadAsStringAsync();
            if (!text.Contains("already exists", StringComparison.OrdinalIgnoreCase) && !text.Contains("Duplicate", StringComparison.OrdinalIgnoreCase))
                log.LogWarning("Не вдалося створити бакет {Bucket}: {Status} {Text}", Bucket, resp.StatusCode, text);
        }
    }

    /// <summary>Завантажує файл і повертає його публічну адресу.</summary>
    public async Task<string> UploadAsync(Stream content, string contentType, string extension)
    {
        string path = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{extension}";
        using var r = Request(HttpMethod.Post, $"{_o.BaseUrl}/storage/v1/object/{Bucket}/{path}");
        r.Content = new StreamContent(content);
        r.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var resp = await http.SendAsync(r);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Storage: {resp.StatusCode} {await resp.Content.ReadAsStringAsync()}");
        return $"{_o.BaseUrl}/storage/v1/object/public/{Bucket}/{path}";
    }
}
