using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<StudentCvDraft> StudentCvDrafts => Set<StudentCvDraft>();
    public DbSet<AccountBadge> AccountBadges => Set<AccountBadge>();
    public DbSet<Forloeb> Forloeb => Set<Forloeb>();
    public DbSet<HoldLearningGoal> HoldLearningGoals => Set<HoldLearningGoal>();
    public DbSet<Hold> Hold => Set<Hold>();
    public DbSet<HoldFavorite> HoldFavorites => Set<HoldFavorite>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<HoldLectioSource> HoldLectioSources => Set<HoldLectioSource>();

    public DbSet<ChristmasGift> ChristmasGifts => Set<ChristmasGift>();
    public DbSet<GiftContact> GiftContacts => Set<GiftContact>();
    public DbSet<PollRound> PollRounds => Set<PollRound>();
    public DbSet<PollResponse> PollResponses => Set<PollResponse>();
    public DbSet<ProfileName> ProfileNames => Set<ProfileName>();
    public DbSet<GitHubAccountProfile> GitHubAccountProfiles => Set<GitHubAccountProfile>();
    public DbSet<FavoriteShortcutList> FavoriteShortcutLists => Set<FavoriteShortcutList>();
    public DbSet<OlcDisplay> OlcDisplays => Set<OlcDisplay>();
    public DbSet<OlcScreenState> OlcScreens => Set<OlcScreenState>();
    public DbSet<DailyQuote> DailyQuotes => Set<DailyQuote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DailyQuote>(e =>
        {
            e.ToTable("daily_quotes", t => t.HasCheckConstraint("ck_daily_quote_visible", "NOT \"Dismissed\" OR \"Day\" IS NULL"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.SubmittedByName).HasMaxLength(200);
            e.Property(x => x.Text).HasMaxLength(DailyQuoteInput.TextLimit);
            e.Property(x => x.Source).HasMaxLength(DailyQuoteInput.SourceLimit);
            e.Property(x => x.ReferenceUrl).HasMaxLength(512);
            e.HasIndex(x => x.SubmittedBySub);
            e.HasIndex(x => x.Day).IsUnique();
            e.HasIndex(x => x.LastAutomaticDay).IsUnique();
        });
        modelBuilder.Entity<OlcScreenState>(e =>
        {
            e.ToTable("olc_screens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(48);
            e.Property(x => x.Theme).HasMaxLength(16);
            e.HasIndex(x => x.LastSeenUtc);
        });
        modelBuilder.Entity<OlcDisplay>(e =>
        {
            e.ToTable("olc_display", t => t.HasCheckConstraint("ck_olc_display_singleton", "\"Id\" = 1"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Theme).HasMaxLength(16);
            e.Property(x => x.Message).HasMaxLength(140);
            e.Property(x => x.Revision).IsConcurrencyToken();
            e.Property(x => x.LayoutJson).HasColumnType("jsonb");
            e.Property(x => x.ExtrasJson).HasColumnType("jsonb");
            e.Property(x => x.DeploymentCount).HasDefaultValue(3);
            e.Property(x => x.ShowCommitMessages).HasDefaultValue(true);
            e.Property(x => x.ScheduleCount).HasDefaultValue(6);
            e.HasData(new OlcDisplay
            {
                Id = 1, Theme = "local", ShowSchedule = true, ShowTeachers = true, ShowDeployments = true, PageSeconds = 15
            });
        });
        modelBuilder.Entity<StudentCvDraft>(e =>
        {
            e.ToTable("student_cv_drafts");
            e.HasKey(x => x.UserSub);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Content).HasColumnType("jsonb");
        });
        ConfigurePracticalQuestions(modelBuilder);
        ConfigureAvatarProfiles(modelBuilder);
        ConfigureHomeGame(modelBuilder);
        ConfigureCity(modelBuilder);
        ConfigureStudentDirectory(modelBuilder);
        ConfigureProfilePhotos(modelBuilder);
        ConfigureGitHubClassroom(modelBuilder);
        ConfigureClassroomRosters(modelBuilder);
        modelBuilder.Entity<GitHubAccountProfile>(e =>
        {
            e.ToTable("github_account_profiles");
            e.HasKey(x => new { x.UserSub, x.GitHubId });
            e.Property(x => x.PublicProfileJson).HasColumnType("jsonb");
            e.HasIndex(x => x.GitHubId).IsUnique();
        });
        ConfigureUploadedGames(modelBuilder);
        ConfigureWordle(modelBuilder);
        ConfigureDailyGames(modelBuilder);
        ConfigureDailyGameRanking(modelBuilder);
        ConfigureArcadeSnake(modelBuilder);
        ConfigureArcadeGames(modelBuilder);
        ConfigureEasterHunt(modelBuilder);
        ConfigureKnowledgeChecks(modelBuilder);
        ConfigureCtf(modelBuilder);
        ConfigureSocialGames(modelBuilder);
        ConfigureSocialInvitations(modelBuilder);
        ConfigureActionCenter(modelBuilder);
        ConfigureOnboarding(modelBuilder);
        modelBuilder.Entity<AccountBadge>(e =>
        {
            e.ToTable("account_badges");
            e.HasIndex(x => x.ShareToken).IsUnique();
            e.Property(x => x.SharedName).HasMaxLength(200);
            e.HasIndex(x => new { x.UserSub, x.BadgeId, x.Rank }).IsUnique();
            e.HasIndex(x => new { x.HoldId, x.Status });
            e.Property(x => x.Evidence).HasMaxLength(700);
            e.Property(x => x.BadgeId).HasMaxLength(64);
            e.Property(x => x.Status).HasMaxLength(16);
        });
        ConfigureLearning(modelBuilder);
        ConfigureGroupSets(modelBuilder);
        ConfigureHoldCalendar(modelBuilder);
        ConfigureTeachingCourses(modelBuilder);
        ConfigureElectives(modelBuilder);
        ConfigureQuestAudience(modelBuilder);
        ConfigureNotion(modelBuilder);
        ConfigureLiveCourse(modelBuilder);
        ConfigureNotionMcp(modelBuilder);
        ConfigureEditorAi(modelBuilder);
        ConfigureEditorAiContext(modelBuilder);
        ConfigureNotebooks(modelBuilder);
        ConfigureGroupProjects(modelBuilder);
        ConfigureProjectNotebook(modelBuilder);
        ConfigureProjectGit(modelBuilder);
        ConfigureDeployments(modelBuilder);
        ConfigureProjectMedia(modelBuilder);
        ConfigureNotebookCovers(modelBuilder);
        ConfigureCharacterGeneratedArtwork(modelBuilder);
        ConfigureReferences(modelBuilder);
        ConfigureDrawings(modelBuilder);
        ConfigureNotionGroupsMedia(modelBuilder);
        ConfigurePreviews(modelBuilder);
        ConfigureEmojis(modelBuilder);
        ConfigureExtensionUploads(modelBuilder);
        modelBuilder.Entity<FavoriteShortcutList>(entity =>
        {
            entity.ToTable("favorite_shortcut_lists");
            entity.HasKey(list => list.UserSub);
            entity.Property(list => list.UserSub).ValueGeneratedNever();
            entity.Property(list => list.ItemsJson).IsRequired();
        });
        modelBuilder.Entity<ProfileName>(e =>
        {
            e.ToTable("profile_names");
            e.HasKey(x => x.UserSub);
            e.Property(x => x.UserSub).ValueGeneratedNever();
            e.Property(x => x.DisplayName).HasMaxLength(ProfileNameRules.MaxLength).IsRequired();
        });
        modelBuilder.Entity<PollRound>(e =>
        {
            e.ToTable("poll_rounds");
            e.HasKey(x => x.Id);
            e.Property(x => x.Question).HasMaxLength(200).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(12).IsRequired();
            e.Property(x => x.State).HasMaxLength(12).IsRequired();
            e.Property(x => x.ResultsMode).HasMaxLength(16).IsRequired();
            e.Property(x => x.OptionsJson).IsRequired();
            e.HasIndex(x => new { x.HoldId, x.CreatedAtUtc });
            e.HasOne(x => x.Hold).WithMany().HasForeignKey(x => x.HoldId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PollResponse>(e =>
        {
            e.ToTable("poll_responses");
            e.HasKey(x => new { x.PollId, x.UserSub });
            e.Property(x => x.Text).HasMaxLength(280);
            e.HasIndex(x => x.UserSub);
            e.HasOne(x => x.Poll).WithMany(x => x.Responses).HasForeignKey(x => x.PollId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GiftContact>(e =>
        {
            e.ToTable("gift_contacts");
            e.HasKey(x => x.UserSub);
            e.Property(x => x.DisplayName).HasMaxLength(120).IsRequired();
        });
        modelBuilder.Entity<ChristmasGift>(e =>
        {
            e.ToTable("christmas_gifts", table => table.HasCheckConstraint("CK_gifts_different_people", "\"SenderSub\" <> \"RecipientSub\""));
            e.HasKey(x => x.Id);
            e.Property(x => x.SenderName).HasMaxLength(120).IsRequired();
            e.Property(x => x.RecipientName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(16).IsRequired();
            e.Property(x => x.Wrapping).HasMaxLength(16).IsRequired();
            e.Property(x => x.Theme).HasMaxLength(16).IsRequired().HasDefaultValue("unknown");
            e.Property(x => x.Message).HasMaxLength(240).IsRequired();
            e.HasIndex(x => new { x.RecipientSub, x.CreatedAtUtc });
            e.HasIndex(x => new { x.SenderSub, x.CreatedAtUtc });
            e.HasIndex(x => new { x.SenderSub, x.Theme, x.RecipientSub });
        });
        modelBuilder.Entity<Forloeb>(e =>
        {
            e.ToTable("forloeb");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasIndex(x => x.CreatedBySub);
        });

        modelBuilder.Entity<Hold>(e =>
        {
            e.ToTable("hold");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.TemplateSlug).HasMaxLength(64);
            e.Property(x => x.LectioHoldKey).HasMaxLength(128);
            e.HasIndex(x => x.ForloebId).IsUnique();
            e.HasIndex(x => x.LectioHoldKey);
            e.HasOne(x => x.Forloeb)
                .WithOne(x => x.Hold)
                .HasForeignKey<Hold>(x => x.ForloebId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HoldLearningGoal>(e =>
        {
            e.ToTable("hold_learning_goals");
            e.HasKey(g => new { g.HoldId, g.SourceVersion, g.SubjectCode, g.Number });
            e.HasOne<Hold>().WithMany().HasForeignKey(g => g.HoldId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HoldLectioSource>(e =>
        {
            e.ToTable("hold_lectio_sources");
            e.HasKey(x => x.Id);
            e.Property(x => x.LectioHoldKey).HasMaxLength(128).IsRequired();
            e.Property(x => x.LectioHoldName).HasMaxLength(200);
            e.HasIndex(x => x.LectioHoldKey).IsUnique();
            e.HasIndex(x => x.HoldId);
            e.HasOne(x => x.Hold)
                .WithMany(x => x.LectioSources)
                .HasForeignKey(x => x.HoldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HoldFavorite>(e =>
        {
            e.ToTable("hold_favorites");
            e.HasKey(x => new { x.UserSub, x.HoldId });
            e.HasOne<Hold>().WithMany().HasForeignKey(x => x.HoldId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Membership>(e =>
        {
            e.ToTable("memberships");
            e.HasKey(x => x.Id);
            e.Property(x => x.Source).HasMaxLength(32).IsRequired();
            e.Property(x => x.LectioId).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            // Claimed: én række pr. Auth-bruger på holdet
            e.HasIndex(x => new { x.HoldId, x.UserSub })
                .IsUnique()
                .HasFilter("\"UserSub\" IS NOT NULL");
            // Shadow/lectio: én række pr. Lectio-id på holdet
            e.HasIndex(x => new { x.HoldId, x.LectioId })
                .IsUnique()
                .HasFilter("\"LectioId\" IS NOT NULL");
            e.HasIndex(x => x.UserSub);
            e.HasIndex(x => x.LectioId);
            e.HasOne(x => x.Hold)
                .WithMany(x => x.Memberships)
                .HasForeignKey(x => x.HoldId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
