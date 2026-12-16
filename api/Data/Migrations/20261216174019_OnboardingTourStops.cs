using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OnboardingTourStops : Migration
    {
        // Match the complete original seed. Locally edited steps keep their text and position.
        private const string Defaults = """
            WITH defaults(id, audience, stop, old_order, old_title, old_text, new_order, new_title, new_text) AS (
                VALUES
                    (-1, 'student', 'welcome',
                     1, 'Velkommen til LUP', 'Start i Mine hold. Her finder du dine forløb, quests og afleveringer. Under Mine handlinger kan du se, hvad der venter på dig.',
                     1, 'Velkommen til LUP', 'Hej! Jeg er LUPP. Mine venner og jeg viser dig, hvor du finder dine opgaver, skriver noter og ser feedback.'),
                    (-2, 'teacher', 'welcome',
                     1, 'Velkommen til LUP', 'Start i Mine hold for at åbne undervisning, quests og afstemninger. Under Til opfølgning finder du afleveringer, der venter på feedback.',
                     1, 'Velkommen til LUP', 'Hej! Jeg er LUPP. Mine venner og jeg viser dig, hvor du opretter hold, deler noter og følger op på afleveringer.'),
                    (-3, 'student', 'courses',
                     2, 'Find dine opgaver', 'Åbn et hold og vælg Quests og afleveringer. Her kan du læse opgaven og aflevere dit arbejde. Kig i Mine handlinger for at følge op på feedback.',
                     2, 'Mine hold', 'Her dukker dit hold op, når din underviser har tilføjet dig. Vælg »Quests og afleveringer« på holdet for at se dine opgaver.'),
                    (-4, 'student', 'notes',
                     3, 'Saml dine noter', 'Åbn Din notesbog fra forsiden for at samle faglige noter. Brug Skriv logbog til at fortælle, hvad du har arbejdet med, og hvad du har lært.',
                     3, 'Notesbøger', 'Jeg skriver mine idéer ned, mens jeg husker dem. Vælg »Mine og delte«, og åbn »Min notesbog« for at skrive noter og logbog.'),
                    (-5, 'student', 'help',
                     4, 'Gør LUP til dit eget', 'Brug Favoritter på forsiden til dine vigtigste sider. I avatarmenuen finder du din profil og Hjælp, når du har brug for at finde vej igen.',
                     5, 'Hjælp', 'Tak for turen! Du finder os igen i avatarmenuen under »Hjælp«. Vælg »Start rundvisningen«, hvis du vil med en gang til.'),
                    (-6, 'teacher', 'courses',
                     2, 'Planlæg og del undervisning', 'Åbn et hold for at finde forløb, quests, materialer og kalender. I Notesbøger og forløbseditor kan du skrive og udgive undervisningssider.',
                     2, 'Mine hold', 'Vælg »Nyt hold« for at komme i gang. Har du allerede et hold? Brug genvejen »Forløb« på holdet til at åbne undervisningen.'),
                    (-7, 'teacher', 'notifications',
                     3, 'Følg elevernes arbejde', 'Brug Til opfølgning til at finde afleveringer, der venter på feedback. I Elevnotesbøger kan du læse og kommentere elevernes noter og logbøger.',
                     4, 'Notifikationer', 'Mangler en aflevering feedback? Tryk på klokken, og vælg »Se alle notifikationer«. Her kan du gå direkte til elevens arbejde.'),
                    (-8, 'teacher', 'tools',
                     4, 'Find værktøjerne igen', 'Åbn Underviserværktøjer fra avatarmenuen for at finde kalender, afstemninger og videnstjek. Her kan du også genåbne denne guide og se elevernes onboarding.',
                     5, 'Underviserværktøjer', 'Skal klassen også med på tur? Åbn »Underviserværktøjer« i avatarmenuen, og vælg »Se onboarding for elever«.'),
                    (-9, 'student', 'notifications',
                     NULL, NULL, NULL,
                     4, 'Notifikationer', 'Har du fået feedback? Tryk på klokken, og vælg »Se alle notifikationer«. Her finder du også nye opgaver og frister.'),
                    (-10, 'teacher', 'notes',
                     NULL, NULL, NULL,
                     3, 'Notesbøger', 'Jeg samler teorien ét sted. Vælg »Ny notesbog« for at skrive og udgive sider, eller åbn »Elevnotesbøger« for at læse elevernes noter.')
            )
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Stop",
                table: "onboarding_steps",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql(Defaults + """

                UPDATE onboarding_steps AS s
                SET "SortOrder" = d.new_order, "Title" = d.new_title, "Text" = d.new_text, "Stop" = d.stop
                FROM defaults AS d
                WHERE s."Id" = d.id AND s."Audience" = d.audience
                  AND s."SortOrder" = d.old_order AND s."Title" = d.old_title AND s."Text" = d.old_text;
                """);

            migrationBuilder.Sql(Defaults + """

                INSERT INTO onboarding_steps ("Id", "Audience", "SortOrder", "Stop", "Title", "Text")
                SELECT id, audience, new_order, stop, new_title, new_text FROM defaults
                WHERE old_order IS NULL
                ON CONFLICT ("Id") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Defaults + """

                DELETE FROM onboarding_steps
                WHERE ("Id", "Audience", "SortOrder", "Stop", "Title", "Text") IN
                    (SELECT id, audience, new_order, stop, new_title, new_text FROM defaults WHERE old_order IS NULL);
                """);

            migrationBuilder.Sql(Defaults + """

                UPDATE onboarding_steps AS s
                SET "SortOrder" = d.old_order, "Title" = d.old_title, "Text" = d.old_text
                FROM defaults AS d
                WHERE d.old_order IS NOT NULL AND s."Id" = d.id AND s."Audience" = d.audience
                  AND s."SortOrder" = d.new_order AND s."Stop" = d.stop
                  AND s."Title" = d.new_title AND s."Text" = d.new_text;
                """);

            migrationBuilder.DropColumn(
                name: "Stop",
                table: "onboarding_steps");
        }
    }
}
