using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Data;

/// <summary>
/// Демо-дані для розробки: багато публічних тестів за кількома темами,
/// щоб на головній було видно гортання рядів.
/// Запуск:  dotnet run -- --seed-demo    Прибрати:  dotnet run -- --unseed-demo
/// Усі демо-тести позначені описом <see cref="Marker"/>, тож видаляються лише вони.
/// </summary>
public static class DemoSeeder
{
    public const string Marker = "[demo] Згенеровано для перевірки гортання";

    static readonly Dictionary<string, string[]> Topics = new()
    {
        ["Географія"] = ["Столиці Європи", "Річки світу", "Гори та вершини", "Океани й моря", "Країни Азії", "Клімат Землі", "Острови", "Пустелі", "Географія України"],
        ["Історія"] = ["Київська Русь", "Козацька доба", "Стародавній Рим", "Друга світова війна", "Середньовіччя", "Великі відкриття", "Стародавній Єгипет", "Історія XX століття"],
        ["Математика"] = ["Дроби", "Рівняння", "Геометрія: трикутники", "Відсотки", "Степені й корені", "Логарифми", "Таблиця множення", "Площі фігур"],
        ["Біологія"] = ["Клітина", "Ботаніка", "Анатомія людини", "Генетика", "Тварини світу", "Екосистеми", "Мікроорганізми", "Еволюція"],
        ["Англійська мова"] = ["Present Simple", "Неправильні дієслова", "Phrasal verbs", "Лексика: подорожі", "Артиклі", "Conditionals", "Лексика: їжа", "Past Continuous"],
        ["Фізика"] = ["Закони Ньютона", "Електрика", "Оптика", "Термодинаміка", "Одиниці вимірювання", "Механіка", "Магнетизм", "Звук і хвилі"]
    };

    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.Tests.AnyAsync(t => t.Description == Marker))
        {
            Console.WriteLine("Демо-тести вже є. Спершу: dotnet run -- --unseed-demo");
            return;
        }
        var author = await db.Profiles.OrderBy(p => p.CreatedAt).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Немає жодного профілю — спершу зареєструйтеся в застосунку.");

        var codes = new HashSet<string>(await db.Tests.Select(t => t.AccessCode).ToListAsync());
        var rnd = new Random();
        var n = 0;
        foreach (var (topic, titles) in Topics)
        foreach (var title in titles)
        {
            string code;
            do code = Queries.NewAccessCode(); while (!codes.Add(code));

            var test = new Test
            {
                AuthorId = author.Id,
                Title = title,
                Description = Marker,
                Topic = topic,
                Visibility = Visibility.Public,
                AccessCode = code,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-n),
                UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-n)
            };
            var count = rnd.Next(3, 11);
            for (var i = 0; i < count; i++)
            {
                var correct = rnd.Next(3);
                test.Questions.Add(new Question
                {
                    Position = i,
                    Type = QuestionType.Single,
                    Text = $"{title}: питання {i + 1}",
                    Options = Enumerable.Range(0, 3).Select(k => new AnswerOption
                    {
                        Position = k,
                        Text = $"Варіант {(char)('А' + k)}",
                        IsCorrect = k == correct
                    }).ToList()
                });
            }
            db.Tests.Add(test);
            n++;
        }
        await db.SaveChangesAsync();
        Console.WriteLine($"Додано {n} демо-тестів від «{author.DisplayName}».");
    }

    public static async Task UnseedAsync(AppDbContext db)
    {
        var removed = await db.Tests.Where(t => t.Description == Marker).ExecuteDeleteAsync();
        Console.WriteLine($"Видалено {removed} демо-тестів.");
    }
}
