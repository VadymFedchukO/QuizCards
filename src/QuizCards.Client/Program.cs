using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using QuizCards.Client;
using QuizCards.Client.Services;
using Microsoft.JSInterop;
using QuizCards.Shared;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Сервер і клієнт працюють на одній адресі, тому базова адреса — адреса сторінки.
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

// Вхід користувача
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AuthService>());

// Запити до API
builder.Services.AddScoped<ApiClient>();

// Вікна підтвердження в стилі сайту
builder.Services.AddScoped<ConfirmService>();

var host = builder.Build();

// Мова інтерфейсу (УКР / ENG), обрана перемикачем у шапці; без вибору — українська.
var lang = await host.Services.GetRequiredService<IJSRuntime>().InvokeAsync<string>("quizLang.get");
L.Lang = lang == L.English ? L.English : L.Ukrainian;

await host.RunAsync();
