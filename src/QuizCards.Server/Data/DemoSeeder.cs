using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Data;

/// <summary>
/// Демо-дані для розробки: багато публічних тестів і наборів флешкарток за кількома темами,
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

    /// <summary>Демо-набори флешкарток: (тема, назва, [(лицьова сторона, зворотна)]).</summary>
    static readonly (string Topic, string Title, (string Front, string Back)[] Cards)[] Decks =
    [
        ("Географія", "Столиці світу",
        [
            ("Франція", "Париж"), ("Японія", "Токіо"), ("Канада", "Оттава"), ("Австралія", "Канберра"),
            ("Бразилія", "Бразиліа"), ("Туреччина", "Анкара"), ("Єгипет", "Каїр"), ("Норвегія", "Осло"),
            ("Аргентина", "Буенос-Айрес"), ("Південна Корея", "Сеул")
        ]),
        ("Географія", "Найбільші річки",
        [
            ("Найдовша річка Африки", "Ніл"), ("Найповноводніша річка світу", "Амазонка"),
            ("Найдовша річка Європи", "Волга"), ("Найдовша річка України", "Дніпро"),
            ("Річка, на якій стоїть Відень", "Дунай"), ("Найдовша річка Азії", "Янцзи"),
            ("Головна річка США", "Міссісіпі")
        ]),
        ("Історія", "Дати історії України",
        [
            ("Хрещення Русі", "988 рік"), ("Утворення Запорозької Січі (Хортиця)", "1556 рік"),
            ("Початок Національно-визвольної війни під проводом Б. Хмельницького", "1648 рік"),
            ("Акт злуки УНР і ЗУНР", "22 січня 1919 року"), ("Голодомор", "1932–1933 роки"),
            ("Аварія на ЧАЕС", "26 квітня 1986 року"), ("Акт проголошення незалежності України", "24 серпня 1991 року"),
            ("Ухвалення Конституції України", "28 червня 1996 року")
        ]),
        ("Математика", "Формули площ",
        [
            ("Площа квадрата", "S = a²"), ("Площа прямокутника", "S = a · b"),
            ("Площа трикутника", "S = ½ · a · h"), ("Площа кола", "S = π · r²"),
            ("Площа трапеції", "S = ½ · (a + b) · h"), ("Площа паралелограма", "S = a · h"),
            ("Площа ромба через діагоналі", "S = ½ · d₁ · d₂")
        ]),
        ("Математика", "Квадрати чисел",
        [
            ("11²", "121"), ("12²", "144"), ("13²", "169"), ("14²", "196"), ("15²", "225"),
            ("16²", "256"), ("17²", "289"), ("18²", "324"), ("19²", "361"), ("25²", "625")
        ]),
        ("Біологія", "Органели клітини",
        [
            ("Мітохондрія", "Виробляє енергію (АТФ) — «електростанція» клітини"),
            ("Рибосома", "Синтезує білки"), ("Ядро", "Зберігає спадкову інформацію (ДНК)"),
            ("Хлоропласт", "Здійснює фотосинтез у рослинних клітинах"),
            ("Апарат Гольджі", "Сортує, пакує й транспортує речовини"),
            ("Лізосома", "Перетравлює непотрібні речовини та органели"),
            ("Клітинна мембрана", "Відмежовує клітину й регулює обмін речовин")
        ]),
        ("Англійська мова", "Неправильні дієслова",
        [
            ("go", "went — gone"), ("see", "saw — seen"), ("take", "took — taken"), ("write", "wrote — written"),
            ("buy", "bought — bought"), ("think", "thought — thought"), ("begin", "began — begun"),
            ("speak", "spoke — spoken"), ("bring", "brought — brought"), ("forget", "forgot — forgotten")
        ]),
        ("Англійська мова", "Лексика: подорожі",
        [
            ("boarding pass", "посадковий талон"), ("luggage", "багаж"), ("departure", "відправлення, виліт"),
            ("arrival", "прибуття"), ("customs", "митниця"), ("one-way ticket", "квиток в один бік"),
            ("delay", "затримка"), ("sightseeing", "огляд визначних пам'яток")
        ]),
        ("Фізика", "Одиниці вимірювання СІ",
        [
            ("Сила", "ньютон (Н)"), ("Енергія, робота", "джоуль (Дж)"), ("Потужність", "ват (Вт)"),
            ("Тиск", "паскаль (Па)"), ("Сила струму", "ампер (А)"), ("Напруга", "вольт (В)"),
            ("Електричний опір", "ом (Ом)"), ("Частота", "герц (Гц)"), ("Температура (термодинамічна)", "кельвін (К)")
        ]),
        ("Фізика", "Основні формули механіки",
        [
            ("Другий закон Ньютона", "F = m · a"), ("Швидкість рівномірного руху", "v = s / t"),
            ("Кінетична енергія", "Eₖ = m · v² / 2"), ("Потенціальна енергія тіла над Землею", "Eₚ = m · g · h"),
            ("Імпульс тіла", "p = m · v"), ("Сила тяжіння", "F = m · g"), ("Механічна робота", "A = F · s")
        ])
    ];

    public static async Task SeedAsync(AppDbContext db)
    {
        var author = await db.Profiles.OrderBy(p => p.CreatedAt).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("Немає жодного профілю — спершу зареєструйтеся в застосунку.");

        await SeedDecksAsync(db, author);

        if (await db.Tests.AnyAsync(t => t.Description == Marker))
        {
            Console.WriteLine("Демо-тести вже є — пропускаю. Щоб перестворити: dotnet run -- --unseed-demo");
            return;
        }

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

    static async Task SeedDecksAsync(AppDbContext db, Profile author)
    {
        if (await db.Decks.AnyAsync(d => d.Description == Marker))
        {
            Console.WriteLine("Демо-набори карток уже є — пропускаю.");
            return;
        }
        var i = 0;
        foreach (var (topic, title, cards) in Decks)
        {
            db.Decks.Add(new Deck
            {
                AuthorId = author.Id,
                Title = title,
                Description = Marker,
                Topic = topic,
                Visibility = Visibility.Public,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-i++),
                Cards = cards.Select((c, k) => new Card { Position = k, Front = c.Front, Back = c.Back }).ToList()
            });
        }
        await db.SaveChangesAsync();
        Console.WriteLine($"Додано {Decks.Length} демо-наборів ({Decks.Sum(d => d.Cards.Length)} карток) від «{author.DisplayName}».");
    }

    public static async Task UnseedAsync(AppDbContext db)
    {
        var removed = await db.Tests.Where(t => t.Description == Marker).ExecuteDeleteAsync();
        var decks = await db.Decks.Where(d => d.Description == Marker).ExecuteDeleteAsync();
        Console.WriteLine($"Видалено {removed} демо-тестів і {decks} демо-наборів карток.");
    }
}
