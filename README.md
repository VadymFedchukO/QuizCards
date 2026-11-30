# QuizCards — веб-застосунок для тестів і флеш-карток

Курсова робота. C# (.NET 10): ASP.NET Core Web API + Blazor WebAssembly + EF Core, база даних і вхід — Supabase.

## Структура

```
src/
  QuizCards.Shared/   спільне для клієнта і сервера: DTO, типи, правила валідації
    Localization/     мови інтерфейсу: L.cs (переклад), En.cs (англійський словник)
  QuizCards.Server/   сервер (API)
    Controllers/      адреси API: /api/auth, /api/tests, /api/attempts, /api/decks, /api/home …
    Data/             таблиці (Entities.cs), AppDbContext.cs, міграції
    Services/         логіка: перевірка відповідей, спроби, Supabase
  QuizCards.Client/   інтерфейс у браузері (Blazor)
    Pages/            сторінки (.razor) — одна сторінка = один файл
    Components/       дрібні частини сторінок (картка тесту, вибір зображення …)
    Services/         вхід (AuthService) і запити до API (ApiClient)
    wwwroot/css/app.css  усі стилі
tests/QuizCards.Tests/  автоматичні тести (xUnit)
```

## Запуск

1. Створити проєкт на supabase.com. В Authentication → Sign In / Providers → Email вимкнути «Confirm email».
2. Заповнити `src/QuizCards.Server/appsettings.Development.json`:
   - `ConnectionStrings:Db` — Project Settings → Database → Connection string → **.NET**, режим **Session pooler** (підставити пароль БД);
   - `Supabase:Url`, `Supabase:AnonKey`, `Supabase:ServiceKey` — Project Settings → API.

   Цей файл не потрапляє в git — ключі не можна публікувати.
3. Запустити сервер (він сам створить таблиці й сховище для зображень):

   ```
   dotnet run --project src/QuizCards.Server
   ```

   і відкрити адресу, яку виведе консоль (наприклад, http://localhost:5xxx).

## Мови інтерфейсу

Перемикач «УКР | ENG» — праворуч угорі (на телефоні — у шапці). Вибір зберігається в браузері (localStorage).

Ключ перекладу — сам український текст: у розмітці пишемо `@L.T("Головна")`, текст із числами — `L.F("Запитання {0} з {1}", n, total)`,
множину — `L.P(n, "спроба", "спроби", "спроб")`. Англійські відповідники лежать у `src/QuizCards.Shared/Localization/En.cs`;
якщо перекладу немає, показується український текст. Сервер завжди відповідає українською, а клієнт перекладає його
повідомлення через `L.Server(...)` (числа в повідомленні підставляються в шаблон `{0}`). Вміст, який створюють користувачі
(назви тестів, запитання, картки), не перекладається.

## Тести

```
dotnet test
```
