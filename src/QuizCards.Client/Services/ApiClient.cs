using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using QuizCards.Shared;

namespace QuizCards.Client.Services;

/// <summary>Помилка від сервера з текстом для користувача.</summary>
public class ApiException(string message, HttpStatusCode status) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Обгортка над HttpClient: додає токен до кожного запиту
/// і перетворює помилки сервера на ApiException з українським текстом.
/// </summary>
public class ApiClient(HttpClient http, AuthService auth, NavigationManager nav)
{
    public async Task<T> GetAsync<T>(string url) =>
        (await ReadAsync<T>(await SendAsync(HttpMethod.Get, url, null)))!;

    public async Task<T> PostAsync<T>(string url, object? body = null) =>
        (await ReadAsync<T>(await SendAsync(HttpMethod.Post, url, body)))!;

    public async Task PostAsync(string url, object? body = null) =>
        (await SendAsync(HttpMethod.Post, url, body)).Dispose();

    public async Task PutAsync(string url, object body) =>
        (await SendAsync(HttpMethod.Put, url, body)).Dispose();

    public async Task DeleteAsync(string url) =>
        (await SendAsync(HttpMethod.Delete, url, null)).Dispose();

    /// <summary>Завантажує зображення і повертає його адресу.</summary>
    public async Task<string> UploadImageAsync(IBrowserFile file)
    {
        const long maxSize = 5 * 1024 * 1024;
        if (file.Size > maxSize) throw new ApiException(L.T("Файл більший за 5 МБ."), HttpStatusCode.BadRequest);

        var content = new MultipartFormDataContent();
        var fileContent = new StreamContent(file.OpenReadStream(maxSize));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
        content.Add(fileContent, "file", file.Name);

        var result = await ReadAsync<UploadResult>(await SendAsync(HttpMethod.Post, "api/images", content));
        return result!.Url;
    }

    async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is HttpContent content) request.Content = content;
        else if (body != null) request.Content = JsonContent.Create(body);

        var token = await auth.GetAccessTokenAsync();
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request);
        }
        catch (HttpRequestException)
        {
            throw new ApiException(L.T("Немає з'єднання з сервером."), HttpStatusCode.ServiceUnavailable);
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            await auth.LogoutAsync();
            nav.NavigateTo("/login");
            throw new ApiException(L.T("Сеанс завершився, увійдіть знову."), response.StatusCode);
        }

        if (!response.IsSuccessStatusCode)
            throw new ApiException((await ReadErrorAsync(response)).Message, response.StatusCode);

        return response;
    }

    static async Task<T?> ReadAsync<T>(HttpResponseMessage response)
    {
        using (response)
            return await response.Content.ReadFromJsonAsync<T>();
    }

    /// <summary>Читає {"message": "..."} із відповіді сервера.</summary>
    public static async Task<ApiError> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ApiError>();
            // Сервер відповідає українською — перекладаємо, якщо обрано англійську.
            if (!string.IsNullOrWhiteSpace(error?.Message)) return error with { Message = L.Server(error.Message) };
        }
        catch { /* відповідь не у форматі JSON */ }

        return new ApiError(response.StatusCode switch
        {
            HttpStatusCode.NotFound => L.T("Не знайдено."),
            HttpStatusCode.Forbidden => L.T("Немає доступу."),
            _ => L.F("Помилка сервера ({0}).", (int)response.StatusCode)
        });
    }
}
