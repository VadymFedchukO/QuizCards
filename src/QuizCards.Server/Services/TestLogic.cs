using System.Text.Json;
using QuizCards.Server.Data;
using QuizCards.Shared;

namespace QuizCards.Server.Services;

/// <summary>Допоміжна логіка тестів: перевірка редактора, копіювання даних, підготовка до проходження.</summary>
public static class TestLogic
{
    /// <summary>Перевіряє дані з редактора. Повертає текст помилки або null, якщо все гаразд.</summary>
    public static string? Validate(TestEditDto d, bool hasPassword = false)
    {
        if (string.IsNullOrWhiteSpace(d.Title)) return "Вкажіть назву тесту.";
        if (string.IsNullOrWhiteSpace(d.Description)) return "Додайте опис тесту.";
        if (string.IsNullOrWhiteSpace(d.Topic)) return "Оберіть тему тесту.";
        if (d.Description.Trim().Length > Limits.Description) return $"Опис не може бути довшим за {Limits.Description} символів.";
        if (d.Questions.Count == 0) return "Додайте хоча б одне запитання.";
        if (d.TimeLimitSeconds is <= 0) return "Обмеження часу має бути більшим за 0.";
        if (d.MaxAttempts is <= 0) return "Кількість спроб має бути більшою за 0.";
        if (!VisibilityOptions.ForTests.Contains(d.Visibility)) return "Оберіть, хто бачить тест.";
        if (d.Visibility == Visibility.Password)
        {
            if (string.IsNullOrWhiteSpace(d.Password) && !hasPassword) return "Встановіть пароль для приватного тесту.";
            if (!string.IsNullOrWhiteSpace(d.Password) && d.Password.Trim().Length < 4) return "Пароль має містити щонайменше 4 символи.";
        }

        for (int i = 0; i < d.Questions.Count; i++)
        {
            var q = d.Questions[i];
            string n = $"Запитання {i + 1}: ";
            var filled = q.Options.Where(o => !string.IsNullOrWhiteSpace(o.Text)).ToList();

            if (string.IsNullOrWhiteSpace(q.Text)) return n + "введіть текст запитання.";
            if (q.Points <= 0) return n + "кількість балів має бути більшою за 0.";
            if (filled.Count != q.Options.Count) return n + "є порожні варіанти — заповніть або видаліть їх.";

            string? err = q.Type switch
            {
                QuestionType.Single when filled.Count < 2 => "потрібно щонайменше 2 варіанти.",
                QuestionType.Single when filled.Count(o => o.IsCorrect) != 1 => "позначте рівно одну правильну відповідь.",
                QuestionType.Multiple when filled.Count < 2 => "потрібно щонайменше 2 варіанти.",
                QuestionType.Multiple when !filled.Any(o => o.IsCorrect) => "позначте хоча б одну правильну відповідь.",
                QuestionType.TrueFalse when filled.Count != 2 || filled.Count(o => o.IsCorrect) != 1 => "оберіть, що правильно: «Так» чи «Ні».",
                QuestionType.ShortText when filled.Count < 1 => "додайте хоча б одну правильну відповідь.",
                QuestionType.Matching when filled.Count < 2 => "потрібно щонайменше 2 пари.",
                QuestionType.Matching when filled.Any(o => string.IsNullOrWhiteSpace(o.MatchText)) => "заповніть обидві частини кожної пари.",
                QuestionType.Ordering when filled.Count < 2 => "потрібно щонайменше 2 елементи.",
                QuestionType.FillBlanks when AnswerChecker.CountBlanks(q.Text) == 0 => $"позначте пропуски в тексті як «{AnswerChecker.Blank}».",
                QuestionType.FillBlanks when AnswerChecker.CountBlanks(q.Text) != filled.Count => "кількість відповідей має дорівнювати кількості пропусків.",
                _ => null
            };
            if (err != null) return n + err;
        }
        return null;
    }

    /// <summary>Переносить дані з редактора в сутність (оновлює наявні запитання, додає нові, видаляє зайві).</summary>
    public static void Apply(Test t, TestEditDto d)
    {
        t.Title = d.Title.Trim();
        t.Description = Clean(d.Description);
        t.Topic = Clean(d.Topic);
        t.CoverUrl = Clean(d.CoverUrl);
        t.Visibility = d.Visibility;
        if (d.Visibility != Visibility.Password) { t.PasswordHash = null; t.PasswordEncrypted = null; }
        else if (!string.IsNullOrWhiteSpace(d.Password)) t.PasswordHash = PasswordHasher.Hash(d.Password.Trim());
        t.TimeLimitSeconds = d.TimeLimitSeconds;
        t.MaxAttempts = d.MaxAttempts;
        t.ShuffleQuestions = d.ShuffleQuestions;
        t.ShuffleOptions = d.ShuffleOptions;
        t.ShowAnswers = d.ShowAnswers;
        t.UpdatedAt = DateTimeOffset.UtcNow;

        var keepIds = d.Questions.Where(q => q.Id.HasValue).Select(q => q.Id!.Value).ToHashSet();
        t.Questions.RemoveAll(q => !keepIds.Contains(q.Id));

        for (int i = 0; i < d.Questions.Count; i++)
        {
            var qd = d.Questions[i];
            var q = t.Questions.FirstOrDefault(x => qd.Id.HasValue && x.Id == qd.Id.Value);
            if (q is null)
            {
                q = new Question();
                t.Questions.Add(q);
            }

            q.Position = i;
            q.Type = qd.Type;
            q.Text = qd.Text.Trim();
            q.ImageUrl = Clean(qd.ImageUrl);
            q.Points = qd.Points;
            q.Settings.CaseSensitive = qd.CaseSensitive;
            q.Settings.PartialCredit = qd.PartialCredit;

            var keepOpt = qd.Options.Where(o => o.Id.HasValue).Select(o => o.Id!.Value).ToHashSet();
            q.Options.RemoveAll(o => !keepOpt.Contains(o.Id));
            for (int j = 0; j < qd.Options.Count; j++)
            {
                var od = qd.Options[j];
                var o = q.Options.FirstOrDefault(x => od.Id.HasValue && x.Id == od.Id.Value);
                if (o is null)
                {
                    o = new AnswerOption();
                    q.Options.Add(o);
                }
                o.Position = j;
                o.Text = od.Text.Trim();
                o.IsCorrect = od.IsCorrect;
                o.MatchText = qd.Type == QuestionType.Matching ? od.MatchText?.Trim() : null;
            }
        }
    }

    /// <summary>Дані для редактора.</summary>
    public static TestEditDto ToEditDto(Test t) => new()
    {
        Id = t.Id,
        Title = t.Title,
        Description = t.Description,
        Topic = t.Topic,
        CoverUrl = t.CoverUrl,
        Visibility = t.Visibility,
        HasPassword = t.PasswordHash != null,
        TimeLimitSeconds = t.TimeLimitSeconds,
        MaxAttempts = t.MaxAttempts,
        ShuffleQuestions = t.ShuffleQuestions,
        ShuffleOptions = t.ShuffleOptions,
        ShowAnswers = t.ShowAnswers,
        Questions = t.Questions.OrderBy(q => q.Position).Select(q => new QuestionEditDto
        {
            Id = q.Id,
            Type = q.Type,
            Text = q.Text,
            ImageUrl = q.ImageUrl,
            Points = q.Points,
            CaseSensitive = q.Settings.CaseSensitive,
            PartialCredit = q.Settings.PartialCredit,
            Options = q.Options.OrderBy(o => o.Position).Select(o => new OptionEditDto
            {
                Id = o.Id,
                Text = o.Text,
                IsCorrect = o.IsCorrect,
                MatchText = o.MatchText
            }).ToList()
        }).ToList()
    };

    /// <summary>
    /// Запитання для проходження — БЕЗ правильних відповідей.
    /// Порядок визначається зерном спроби, тому після перезавантаження сторінки він той самий.
    /// </summary>
    public static List<PlayQuestionDto> ToPlay(Test t, int seed)
    {
        var rng = new Random(seed);
        var questions = t.Questions.OrderBy(q => q.Position).ToList();
        if (t.ShuffleQuestions) questions = Shuffle(questions, rng);

        return questions.Select(q =>
        {
            var options = q.Options.OrderBy(o => o.Position).ToList();
            var dto = new PlayQuestionDto { Id = q.Id, Type = q.Type, Text = q.Text, ImageUrl = q.ImageUrl, Points = q.Points };

            switch (q.Type)
            {
                case QuestionType.Single:
                case QuestionType.Multiple:
                    if (t.ShuffleOptions) options = Shuffle(options, rng);
                    dto.Options = options.Select(o => new PlayOptionDto { Id = o.Id, Text = o.Text }).ToList();
                    break;
                case QuestionType.TrueFalse:
                    dto.Options = options.Select(o => new PlayOptionDto { Id = o.Id, Text = o.Text }).ToList();
                    break;
                case QuestionType.Ordering:
                    // Елементи завжди перемішуються, інакше відповідь була б очевидною.
                    var shuffled = Shuffle(options, rng);
                    if (shuffled.Select(o => o.Id).SequenceEqual(options.Select(o => o.Id)))
                        shuffled = shuffled.Skip(1).Append(shuffled[0]).ToList();
                    dto.Options = shuffled.Select(o => new PlayOptionDto { Id = o.Id, Text = o.Text }).ToList();
                    break;
                case QuestionType.Matching:
                    dto.Options = options.Select(o => new PlayOptionDto { Id = o.Id, Text = o.Text }).ToList();
                    dto.MatchChoices = Shuffle(options.Select(o => o.MatchText ?? "").ToList(), rng);
                    break;
                case QuestionType.FillBlanks:
                    dto.BlankCount = options.Count;
                    break;
            }
            return dto;
        }).ToList();
    }

    /// <summary>Текстовий опис відповіді користувача для сторінки результату.</summary>
    public static string DescribeAnswer(Question q, AnswerDto a)
    {
        var options = q.Options.OrderBy(o => o.Position).ToList();
        string byId(Guid id) => options.FirstOrDefault(o => o.Id == id)?.Text ?? "?";

        string text = q.Type switch
        {
            QuestionType.Single or QuestionType.TrueFalse or QuestionType.Multiple =>
                string.Join(", ", a.SelectedOptionIds.Select(byId)),
            QuestionType.ShortText => a.Text ?? "",
            QuestionType.Matching => string.Join("; ", options
                .Where(o => a.Matches.ContainsKey(o.Id))
                .Select(o => $"{o.Text} → {a.Matches[o.Id]}")),
            QuestionType.Ordering => string.Join(" → ", a.Order.Select(byId)),
            QuestionType.FillBlanks => string.Join(", ", a.Blanks.Where(b => !string.IsNullOrWhiteSpace(b))),
            _ => ""
        };
        return string.IsNullOrWhiteSpace(text) ? "—" : text;
    }

    /// <summary>Текстовий опис правильної відповіді.</summary>
    public static string DescribeCorrect(Question q)
    {
        var options = q.Options.OrderBy(o => o.Position).ToList();
        return q.Type switch
        {
            QuestionType.Single or QuestionType.TrueFalse or QuestionType.Multiple =>
                string.Join(", ", options.Where(o => o.IsCorrect).Select(o => o.Text)),
            QuestionType.ShortText => string.Join(" / ", options.SelectMany(o => AnswerChecker.Variants(o.Text))),
            QuestionType.Matching => string.Join("; ", options.Select(o => $"{o.Text} → {o.MatchText}")),
            QuestionType.Ordering => string.Join(" → ", options.Select(o => o.Text)),
            QuestionType.FillBlanks => string.Join(", ", options.Select(o => AnswerChecker.Variants(o.Text).FirstOrDefault() ?? "")),
            _ => ""
        };
    }

    public static AnswerDto ParseAnswer(string json)
    {
        try { return JsonSerializer.Deserialize<AnswerDto>(json, Json) ?? new AnswerDto(); }
        catch (JsonException) { return new AnswerDto(); }
    }

    public static string SerializeAnswer(AnswerDto a) => JsonSerializer.Serialize(a, Json);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static int Percent(decimal score, decimal max) =>
        max <= 0 ? 0 : (int)Math.Round(score / max * 100, MidpointRounding.AwayFromZero);

    /// <summary>Тривалість спроби в секундах; null, якщо спробу не завершено.</summary>
    public static int? DurationSeconds(DateTimeOffset startedAt, DateTimeOffset? finishedAt) =>
        finishedAt is { } f ? (int)Math.Max(0, (f - startedAt).TotalSeconds) : null;

    /// <summary>Середній час проходження в секундах; null, якщо немає жодної відомої тривалості.
    /// Як і в профілі, спроба рахується не довше 3 годин — щоб забута вкладка не спотворювала середнє.</summary>
    public static int? AverageSeconds(IEnumerable<int?> durations)
    {
        const int maxPerAttempt = 3 * 3600;
        var known = durations.Where(d => d != null).Select(d => Math.Min(d!.Value, maxPerAttempt)).ToList();
        return known.Count == 0 ? null : (int)Math.Round(known.Average());
    }

    static List<T> Shuffle<T>(List<T> items, Random rng)
    {
        var copy = items.ToList();
        for (int i = copy.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }
        return copy;
    }

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
