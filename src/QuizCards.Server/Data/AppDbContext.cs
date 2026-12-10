using Microsoft.EntityFrameworkCore;
using QuizCards.Shared;

namespace QuizCards.Server.Data;

/// <summary>Контекст Entity Framework Core: набір таблиць і зв'язки між ними.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<Test> Tests => Set<Test>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();
    public DbSet<Deck> Decks => Set<Deck>();
    public DbSet<Card> Cards => Set<Card>();
    public DbSet<SavedItem> SavedItems => Set<SavedItem>();
    public DbSet<TestAccess> TestAccesses => Set<TestAccess>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<GroupTest> GroupTests => Set<GroupTest>();
    public DbSet<GroupDeck> GroupDecks => Set<GroupDeck>();
    public DbSet<GroupGrade> GroupGrades => Set<GroupGrade>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Переліки зберігаємо як текст ("Single", "Public"…), щоб у базі було зрозуміло.
        builder.Properties<QuestionType>().HaveConversion<string>();
        builder.Properties<Visibility>().HaveConversion<string>();
        builder.Properties<AttemptStatus>().HaveConversion<string>();
        builder.Properties<UserRole>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Profile>(e =>
        {
            e.Property(p => p.Id).ValueGeneratedNever();
            e.Property(p => p.PublicId).HasMaxLength(6);
            e.HasIndex(p => p.PublicId).IsUnique();
        });

        b.Entity<Test>(e =>
        {
            e.HasOne(t => t.Author).WithMany().HasForeignKey(t => t.AuthorId);
            e.HasMany(t => t.Questions).WithOne().HasForeignKey(q => q.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => t.AccessCode).IsUnique();
            e.HasIndex(t => t.AuthorId);
        });

        b.Entity<Question>(e =>
        {
            e.Property(q => q.Points).HasPrecision(6, 2);
            e.OwnsOne(q => q.Settings, s => s.ToJson()); // колонка settings типу jsonb
            e.HasMany(q => q.Options).WithOne().HasForeignKey(o => o.QuestionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(q => new { q.TestId, q.Position });
        });

        b.Entity<Attempt>(e =>
        {
            e.HasOne(a => a.Test).WithMany().HasForeignKey(a => a.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId);
            e.HasMany(a => a.Answers).WithOne().HasForeignKey(x => x.AttemptId).OnDelete(DeleteBehavior.Cascade);
            e.Property(a => a.Score).HasPrecision(8, 2);
            e.Property(a => a.MaxScore).HasPrecision(8, 2);
            e.HasIndex(a => a.TestId);
            e.HasIndex(a => new { a.UserId, a.TestId });
            // Не більше однієї незавершеної спроби тесту на користувача: подвійне «Почати»
            // не створить зайву спробу і не обійде обмеження кількості спроб.
            e.HasIndex(a => new { a.TestId, a.UserId })
                .IsUnique()
                .HasFilter("status = 'InProgress'")
                .HasDatabaseName("ix_attempts_one_in_progress");
        });

        b.Entity<AttemptAnswer>(e =>
        {
            e.Property(x => x.Response).HasColumnType("jsonb");
            e.Property(x => x.PointsAwarded).HasPrecision(6, 2);
            e.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.AttemptId, x.QuestionId }).IsUnique();
        });

        b.Entity<Deck>(e =>
        {
            e.HasOne(d => d.Author).WithMany().HasForeignKey(d => d.AuthorId);
            e.HasOne<Test>().WithMany().HasForeignKey(d => d.SourceTestId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(d => d.Cards).WithOne().HasForeignKey(c => c.DeckId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(d => d.AuthorId);
        });

        b.Entity<TestAccess>(e =>
        {
            e.HasKey(a => new { a.UserId, a.TestId });
            e.HasOne<Test>().WithMany().HasForeignKey(a => a.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Profile>().WithMany().HasForeignKey(a => a.UserId);
        });

        b.Entity<Group>(e =>
        {
            e.Property(g => g.Name).HasMaxLength(60);
            e.HasOne<Profile>().WithMany().HasForeignKey(g => g.OwnerId);
            e.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(g => g.Code).IsUnique();
        });

        b.Entity<GroupMember>(e =>
        {
            e.HasKey(m => new { m.GroupId, m.UserId });
            e.HasOne<Profile>().WithMany().HasForeignKey(m => m.UserId);
            e.HasIndex(m => m.UserId);
        });

        b.Entity<GroupTest>(e =>
        {
            e.HasKey(x => new { x.GroupId, x.TestId });
            e.HasOne<Group>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Test).WithMany().HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Profile>().WithMany().HasForeignKey(x => x.AddedById);
            e.HasIndex(x => x.TestId);
        });

        b.Entity<GroupDeck>(e =>
        {
            e.HasKey(x => new { x.GroupId, x.DeckId });
            e.HasOne<Group>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Deck).WithMany().HasForeignKey(x => x.DeckId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Profile>().WithMany().HasForeignKey(x => x.AddedById);
            e.HasIndex(x => x.DeckId);
        });

        b.Entity<GroupGrade>(e =>
        {
            e.HasKey(x => new { x.GroupId, x.TestId, x.UserId });
            e.Property(x => x.Comment).HasMaxLength(300);
            e.HasOne<Group>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Test>().WithMany().HasForeignKey(x => x.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Profile>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_group_grades_grade", "grade IS NULL OR grade BETWEEN 1 AND 12"));
        });

        b.Entity<SavedItem>(e =>
        {
            e.HasOne(s => s.Test).WithMany().HasForeignKey(s => s.TestId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(s => s.Deck).WithMany().HasForeignKey(s => s.DeckId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Profile>().WithMany().HasForeignKey(s => s.UserId);
            e.HasIndex(s => new { s.UserId, s.TestId }).IsUnique().HasFilter("test_id IS NOT NULL");
            e.HasIndex(s => new { s.UserId, s.DeckId }).IsUnique().HasFilter("deck_id IS NOT NULL");
        });
    }
}
