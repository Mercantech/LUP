using Mercantec.Tech.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Data;

public partial class AppDbContext
{
    public DbSet<OnboardingStep> OnboardingSteps => Set<OnboardingStep>();
    public DbSet<OnboardingDismissal> OnboardingDismissals => Set<OnboardingDismissal>();

    private static void ConfigureOnboarding(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OnboardingStep>(step =>
        {
            step.ToTable("onboarding_steps");
            step.HasKey(x => x.Id);
            step.Property(x => x.Audience).HasMaxLength(12).IsRequired();
            step.Property(x => x.Stop).HasMaxLength(32);
            step.Property(x => x.Title).HasMaxLength(120).IsRequired();
            step.Property(x => x.Text).HasMaxLength(1000).IsRequired();
            step.HasData(
                new OnboardingStep
                {
                    Id = -1,
                    Audience = OnboardingStep.Student,
                    SortOrder = 1,
                    Stop = "welcome",
                    Title = "Velkommen til LUP",
                    Text = "Hej! Jeg er LUPP. Mine venner og jeg viser dig, hvor du finder dine opgaver, skriver noter og ser feedback."
                },
                new OnboardingStep
                {
                    Id = -2,
                    Audience = OnboardingStep.Teacher,
                    SortOrder = 1,
                    Stop = "welcome",
                    Title = "Velkommen til LUP",
                    Text = "Hej! Jeg er LUPP. Mine venner og jeg viser dig, hvor du opretter hold, deler noter og følger op på afleveringer."
                },
                new OnboardingStep
                {
                    Id = -3,
                    Audience = OnboardingStep.Student,
                    SortOrder = 2,
                    Stop = "courses",
                    Title = "Mine hold",
                    Text = "Her dukker dit hold op, når din underviser har tilføjet dig. Vælg »Quests og afleveringer« på holdet for at se dine opgaver."
                },
                new OnboardingStep
                {
                    Id = -4,
                    Audience = OnboardingStep.Student,
                    SortOrder = 3,
                    Stop = "notes",
                    Title = "Notesbøger",
                    Text = "Jeg skriver mine idéer ned, mens jeg husker dem. Vælg »Mine og delte«, og åbn »Min notesbog« for at skrive noter og logbog."
                },
                new OnboardingStep
                {
                    Id = -9,
                    Audience = OnboardingStep.Student,
                    SortOrder = 4,
                    Stop = "notifications",
                    Title = "Notifikationer",
                    Text = "Har du fået feedback? Tryk på klokken, og vælg »Se alle notifikationer«. Her finder du også nye opgaver og frister."
                },
                new OnboardingStep
                {
                    Id = -5,
                    Audience = OnboardingStep.Student,
                    SortOrder = 5,
                    Stop = "help",
                    Title = "Hjælp",
                    Text = "Tak for turen! Du finder os igen i avatarmenuen under »Hjælp«. Vælg »Start rundvisningen«, hvis du vil med en gang til."
                },
                new OnboardingStep
                {
                    Id = -6,
                    Audience = OnboardingStep.Teacher,
                    SortOrder = 2,
                    Stop = "courses",
                    Title = "Mine hold",
                    Text = "Vælg »Nyt hold« for at komme i gang. Har du allerede et hold? Brug genvejen »Forløb« på holdet til at åbne undervisningen."
                },
                new OnboardingStep
                {
                    Id = -10,
                    Audience = OnboardingStep.Teacher,
                    SortOrder = 3,
                    Stop = "notes",
                    Title = "Notesbøger",
                    Text = "Jeg samler teorien ét sted. Vælg »Ny notesbog« for at skrive og udgive sider, eller åbn »Elevnotesbøger« for at læse elevernes noter."
                },
                new OnboardingStep
                {
                    Id = -7,
                    Audience = OnboardingStep.Teacher,
                    SortOrder = 4,
                    Stop = "notifications",
                    Title = "Notifikationer",
                    Text = "Mangler en aflevering feedback? Tryk på klokken, og vælg »Se alle notifikationer«. Her kan du gå direkte til elevens arbejde."
                },
                new OnboardingStep
                {
                    Id = -8,
                    Audience = OnboardingStep.Teacher,
                    SortOrder = 5,
                    Stop = "tools",
                    Title = "Underviserværktøjer",
                    Text = "Skal klassen også med på tur? Åbn »Underviserværktøjer« i avatarmenuen, og vælg »Se onboarding for elever«."
                });
        });

        modelBuilder.Entity<OnboardingDismissal>(dismissal =>
        {
            dismissal.ToTable("onboarding_dismissals");
            dismissal.HasKey(x => x.UserSub);
            dismissal.Property(x => x.UserSub).ValueGeneratedNever();
        });
    }
}
