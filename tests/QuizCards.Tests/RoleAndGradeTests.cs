using QuizCards.Server.Controllers;
using QuizCards.Shared;

namespace QuizCards.Tests;

/// <summary>Права учня й викладача, 12-бальна шкала оцінок і стан завдань учня.</summary>
public class RoleAndGradeTests
{
    [Theory]
    [InlineData(UserRole.Student, Visibility.Private, true)]
    [InlineData(UserRole.Student, Visibility.Link, true)]
    [InlineData(UserRole.Student, Visibility.Password, true)]
    [InlineData(UserRole.Student, Visibility.Public, false)]
    [InlineData(UserRole.Teacher, Visibility.Public, true)]
    [InlineData(null, Visibility.Public, false)]
    public void OnlyTeacherCanPublish(UserRole? role, Visibility v, bool allowed) =>
        Assert.Equal(allowed, RoleRules.CanUse(role, v));

    [Fact]
    public void OnlyTeacherCanCreateGroups()
    {
        Assert.True(RoleRules.CanCreateGroups(UserRole.Teacher));
        Assert.False(RoleRules.CanCreateGroups(UserRole.Student));
        Assert.False(RoleRules.CanCreateGroups(null));
    }

    [Theory]
    [InlineData(100, 12)]
    [InlineData(96, 12)]
    [InlineData(95, 11)]
    [InlineData(75, 9)]
    [InlineData(50, 6)]
    [InlineData(46, 6)]
    [InlineData(45, 5)]
    [InlineData(13, 2)]
    [InlineData(12, 1)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(130, 12)]
    public void PercentToTwelvePointGrade(int percent, int grade) =>
        Assert.Equal(grade, Grades.FromPercent(percent));

    [Theory]
    [InlineData(1, "Початковий")]
    [InlineData(3, "Початковий")]
    [InlineData(4, "Середній")]
    [InlineData(7, "Достатній")]
    [InlineData(10, "Високий")]
    [InlineData(12, "Високий")]
    public void GradeLevels(int grade, string level) => Assert.Equal(level, Grades.Level(grade));

    [Fact]
    public void AssignmentStatus_DoneOverdueTodo()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(AssignmentStatus.Done, GradesController.StatusOf(true, now.AddDays(-1), now));
        Assert.Equal(AssignmentStatus.Overdue, GradesController.StatusOf(false, now.AddMinutes(-1), now));
        Assert.Equal(AssignmentStatus.Todo, GradesController.StatusOf(false, now.AddDays(1), now));
        Assert.Equal(AssignmentStatus.Todo, GradesController.StatusOf(false, null, now));
    }

    [Fact]
    public void GradeCell_ManualGradeWinsOverAutomatic()
    {
        Assert.Equal(9, new GradeCellDto { AutoGrade = 9 }.Grade);
        Assert.Equal(11, new GradeCellDto { AutoGrade = 9, ManualGrade = 11 }.Grade);
        Assert.Null(new GradeCellDto().Grade);
    }
}
