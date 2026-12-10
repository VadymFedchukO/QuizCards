using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>
/// Оцінки: журнал групи для викладача і список завдань для учня.
/// Оцінка за тест обчислюється з найкращої завершеної спроби за 12-бальною шкалою;
/// викладач може замінити її своєю і додати коментар.
/// </summary>
[Route("api")]
public class GradesController(AppDbContext db) : ApiControllerBase
{
    const int MaxCommentLength = 300;

    /// <summary>Журнал оцінок групи: учні (усі учасники, крім автора) × тести, надані групі. Лише для автора групи.</summary>
    [HttpGet("groups/{id:guid}/gradebook")]
    public async Task<ActionResult<GradebookDto>> Gradebook(Guid id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (g.OwnerId != UserId) return Forbidden();

        var tests = await db.GroupTests
            .Where(x => x.GroupId == id)
            .OrderBy(x => x.AddedAt)
            .Select(x => new GradebookTestDto { TestId = x.TestId, Title = x.Test.Title, AddedAt = x.AddedAt, ExpiresAt = x.ExpiresAt })
            .ToListAsync();

        var students = await db.GroupMembers
            .Where(m => m.GroupId == id && m.UserId != g.OwnerId)
            .Join(db.Profiles, m => m.UserId, p => p.Id, (m, p) => new { p.Id, p.DisplayName, p.AvatarUrl })
            .OrderBy(p => p.DisplayName)
            .ToListAsync();

        var best = await BestResultsAsync(id, students.Select(s => s.Id).ToList());
        var manual = await db.GroupGrades.Where(x => x.GroupId == id).ToListAsync();

        var result = new GradebookDto { GroupId = g.Id, GroupName = g.Name, Tests = tests };
        foreach (var s in students)
        {
            var row = new GradebookStudentDto { UserId = s.Id, Name = s.DisplayName, AvatarUrl = s.AvatarUrl };
            foreach (var t in tests)
            {
                best.TryGetValue((s.Id, t.TestId), out var b);
                var m = manual.FirstOrDefault(x => x.UserId == s.Id && x.TestId == t.TestId);
                row.Cells.Add(new GradeCellDto
                {
                    TestId = t.TestId,
                    BestPercent = b?.Percent,
                    Attempts = b?.Count ?? 0,
                    AutoGrade = b is null ? null : Grades.FromPercent(b.Percent),
                    ManualGrade = m?.Grade,
                    Comment = m?.Comment
                });
            }
            var grades = row.Cells.Where(c => c.Grade != null).Select(c => (double)c.Grade!.Value).ToList();
            row.Average = grades.Count == 0 ? null : Math.Round(grades.Average(), 1);
            result.Students.Add(row);
        }
        return result;
    }

    /// <summary>Викладач виставляє оцінку вручну (Grade = null повертає автоматичну) і за бажанням коментар.</summary>
    [HttpPut("groups/{id:guid}/grades")]
    public async Task<IActionResult> SetGrade(Guid id, SetGradeRequest req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (g.OwnerId != UserId) return Forbidden();
        if (req.Grade is int v && (v < 1 || v > Grades.Max)) return Error($"Оцінка має бути від 1 до {Grades.Max}.");

        var comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
        if (comment?.Length > MaxCommentLength) return Error($"Коментар — до {MaxCommentLength} символів.");
        if (!await db.GroupTests.AnyAsync(x => x.GroupId == id && x.TestId == req.TestId)) return NotFoundError("Тест не надано цій групі");
        if (req.UserId == g.OwnerId || !await db.GroupMembers.AnyAsync(m => m.GroupId == id && m.UserId == req.UserId))
            return NotFoundError("Учня не знайдено в групі");

        var row = await db.GroupGrades.FirstOrDefaultAsync(x => x.GroupId == id && x.TestId == req.TestId && x.UserId == req.UserId);
        if (req.Grade is null && comment is null)
        {
            if (row != null) db.GroupGrades.Remove(row);
        }
        else
        {
            if (row is null)
            {
                row = new GroupGrade { GroupId = id, TestId = req.TestId, UserId = req.UserId };
                db.GroupGrades.Add(row);
            }
            row.Grade = req.Grade;
            row.Comment = comment;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// «Мої завдання» учня: тести, надані групам, у яких він учасник (але не автор).
    /// Спершу невиконані з найближчим терміном, далі виконані й прострочені.
    /// </summary>
    [HttpGet("assignments")]
    public async Task<List<AssignmentDto>> Assignments()
    {
        var now = DateTimeOffset.UtcNow;
        var shared = await db.GroupMembers
            .Where(m => m.UserId == UserId)
            .Join(db.Groups, m => m.GroupId, g => g.Id, (m, g) => g)
            .Where(g => g.OwnerId != UserId)
            .Join(db.GroupTests, g => g.Id, x => x.GroupId, (g, x) => new
            {
                GroupId = g.Id, GroupName = g.Name, x.TestId, x.Test.Title, x.Test.Topic,
                Questions = x.Test.Questions.Count, x.AddedAt, x.ExpiresAt,
                Teacher = db.Profiles.Where(p => p.Id == g.OwnerId).Select(p => p.DisplayName).FirstOrDefault() ?? ""
            })
            .ToListAsync();

        var testIds = shared.Select(x => x.TestId).Distinct().ToList();
        var attempts = await db.Attempts
            .Where(a => a.UserId == UserId && testIds.Contains(a.TestId) && a.Status != AttemptStatus.InProgress)
            .Select(a => new { a.TestId, a.StartedAt, a.Score, a.MaxScore })
            .ToListAsync();
        var groupIds = shared.Select(x => x.GroupId).Distinct().ToList();
        var manual = await db.GroupGrades.Where(x => x.UserId == UserId && groupIds.Contains(x.GroupId)).ToListAsync();

        var list = shared.Select(x =>
        {
            var mine = attempts
                .Where(a => a.TestId == x.TestId && a.StartedAt >= x.AddedAt && (x.ExpiresAt == null || a.StartedAt <= x.ExpiresAt))
                .Select(a => TestLogic.Percent(a.Score, a.MaxScore))
                .ToList();
            int? bestPercent = mine.Count == 0 ? null : mine.Max();
            var m = manual.FirstOrDefault(g => g.GroupId == x.GroupId && g.TestId == x.TestId);
            return new AssignmentDto
            {
                TestId = x.TestId, Title = x.Title, Topic = x.Topic, QuestionCount = x.Questions,
                GroupId = x.GroupId, GroupName = x.GroupName, TeacherName = x.Teacher,
                AddedAt = x.AddedAt, ExpiresAt = x.ExpiresAt,
                Status = StatusOf(bestPercent != null, x.ExpiresAt, now),
                BestPercent = bestPercent,
                Grade = m?.Grade ?? (bestPercent is int p ? Grades.FromPercent(p) : null),
                Comment = m?.Comment
            };
        });

        return list
            .OrderBy(a => a.Status == AssignmentStatus.Todo ? 0 : 1)
            .ThenBy(a => a.Status == AssignmentStatus.Todo ? a.ExpiresAt ?? DateTimeOffset.MaxValue : DateTimeOffset.MaxValue)
            .ThenByDescending(a => a.AddedAt)
            .ToList();
    }

    /// <summary>Стан завдання: виконано (є завершена спроба), прострочено (термін минув) або ще треба виконати.</summary>
    public static AssignmentStatus StatusOf(bool hasAttempt, DateTimeOffset? expiresAt, DateTimeOffset now) =>
        hasAttempt ? AssignmentStatus.Done
        : expiresAt != null && expiresAt <= now ? AssignmentStatus.Overdue
        : AssignmentStatus.Todo;

    record Best(int Percent, int Count);

    /// <summary>Найкращий відсоток кожного учня за кожен тест групи — серед спроб у час, поки тест був наданий групі.</summary>
    async Task<Dictionary<(Guid UserId, Guid TestId), Best>> BestResultsAsync(Guid groupId, List<Guid> userIds)
    {
        var windows = await db.GroupTests.Where(x => x.GroupId == groupId)
            .Select(x => new { x.TestId, x.AddedAt, x.ExpiresAt }).ToListAsync();
        var testIds = windows.Select(w => w.TestId).ToList();
        var attempts = await db.Attempts
            .Where(a => testIds.Contains(a.TestId) && userIds.Contains(a.UserId) && a.Status != AttemptStatus.InProgress)
            .Select(a => new { a.UserId, a.TestId, a.StartedAt, a.Score, a.MaxScore })
            .ToListAsync();

        var result = new Dictionary<(Guid, Guid), Best>();
        foreach (var w in windows)
        {
            foreach (var byUser in attempts
                         .Where(a => a.TestId == w.TestId && a.StartedAt >= w.AddedAt && (w.ExpiresAt == null || a.StartedAt <= w.ExpiresAt))
                         .GroupBy(a => a.UserId))
            {
                result[(byUser.Key, w.TestId)] = new Best(byUser.Max(a => TestLogic.Percent(a.Score, a.MaxScore)), byUser.Count());
            }
        }
        return result;
    }
}
