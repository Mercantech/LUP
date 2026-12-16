using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mercantec.Tech.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DailyQuotePool : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "InPool",
                table: "daily_quotes",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LastAutomaticDay",
                table: "daily_quotes",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceUrl",
                table: "daily_quotes",
                type: "character varying(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_daily_quotes_LastAutomaticDay",
                table: "daily_quotes",
                column: "LastAutomaticDay",
                unique: true);

            // Only seed on migration. Runtime restarts must respect a teacher's changes.
            var created = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
            foreach (var item in StarterQuotes)
            {
                migrationBuilder.InsertData(
                    table: "daily_quotes",
                    columns: ["Id", "SubmittedBySub", "CreatedUtc", "Text", "Source", "ReferenceUrl", "Dismissed", "InPool"],
                    values: new object[] { item.Id, Guid.Empty, created, item.Text, item.Author, item.Reference, false, true });
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var item in StarterQuotes)
                migrationBuilder.DeleteData("daily_quotes", "Id", item.Id);

            migrationBuilder.DropIndex(
                name: "IX_daily_quotes_LastAutomaticDay",
                table: "daily_quotes");

            migrationBuilder.DropColumn(
                name: "InPool",
                table: "daily_quotes");

            migrationBuilder.DropColumn(
                name: "LastAutomaticDay",
                table: "daily_quotes");

            migrationBuilder.DropColumn(
                name: "ReferenceUrl",
                table: "daily_quotes");
        }

        private static readonly (Guid Id, string Author, string Text, string Reference)[] StarterQuotes =
        [
                (new Guid("d37b26d1-d24e-4128-93aa-000000000001"), "Mahatma Gandhi",
                    "Al læring begynder med sund nysgerrighed og med at blive ved med at stille spørgsmål.",
                    "https://www.mkgandhi.org/voiceoftruth/basiceducation.php"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000002"), "Bjarne Stroustrup",
                    "Man lærer at programmere ved at skrive programmer.",
                    "https://stroustrup.com/programming_preface.pdf#page=3"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000003"), "Helen Keller",
                    "Alene kan vi gøre så lidt. Sammen kan vi gøre så meget.",
                    "https://www.afb.org/about-afb/history/helen-keller/helen-keller-quotes/helen-keller-quotes-progress"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000004"), "Isaac Newton",
                    "Hvis jeg har set længere, er det, fordi jeg har stået på skuldrene af giganter.",
                    "https://newtonproject.ox.ac.uk/view/texts/normalized/OTHE00018"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000005"), "Astrid Lindgren",
                    "Alt stort, der er sket i verden, skete først i et menneskes fantasi.",
                    "https://www.astridlindgren.com/se/citat"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000006"), "Konfucius",
                    "Er det ikke en glæde at lære noget og blive ved med at øve sig på det?",
                    "https://ctext.org/analects/xue-er"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000007"), "Marie Curie",
                    "Vi må holde ud og frem for alt tro på os selv.",
                    "https://www.mariecurie.org.uk/about-us/our-history/marie-curie-the-scientist"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000008"), "Niels Bohr",
                    "Hvor er det herligt, at vi er stødt på et paradoks. Nu er der håb om fremskridt.",
                    "https://nbarchive.ku.dk/outreach/bohr-quotations/"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000009"), "Malala Yousafzai",
                    "Ét barn, én lærer, én pen og én bog kan ændre verden.",
                    "https://malala.org/news-and-voices/malala-un-speech"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000010"), "Seneca",
                    "Vi lærer selv, mens vi underviser andre.",
                    "https://en.wikisource.org/wiki/Moral_letters_to_Lucilius/Letter_7"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000011"), "Dronning Margrethe II",
                    "Vi har evnen til at skabe og til at tænke selv.",
                    "https://www.kongehuset.dk/nyheder/laes-h-m-dronningens-nytaarstale-2023"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000012"), "Albert Einstein",
                    "Jeg har ingen særlige evner. Jeg er bare lidenskabeligt nysgerrig.",
                    "https://ethz.ch/content/dam/ethz/associates/ethlibrary-dam/documents/Standorteundmedien/Plattformen/EinsteinOnline/Princeton/Korrespondenz-mit-Carl-Seelig/1952-03-11-Brief-Einstein-an-Seelig-Hs_304_9.pdf"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000013"), "Benjamin Franklin",
                    "Små hug fælder store egetræer.",
                    "https://www.gutenberg.org/cache/epub/43855/pg43855-images.html"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000014"), "Eleanor Roosevelt",
                    "Du må gøre det, du tror, du ikke kan.",
                    "https://www.fdrlibrary.org/polio"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000015"), "Svend Brinkmann",
                    "Det kræver mod at stå ved sine begrænsninger.",
                    "https://www.dansketaler.dk/tale/svend-brinkmanns-tale-ved-folkemoedet-2021"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000016"), "Maya Angelou",
                    "Når du lærer noget, så lær det videre. Når du får noget, så giv.",
                    "https://www.mayaangelou.com/celebrate-90-years/"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000017"), "Aristoteles",
                    "Det, vi skal lære, før vi kan gøre det, lærer vi ved at gøre det.",
                    "https://classics.mit.edu/Aristotle/nicomachaen.2.ii.html"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000018"), "Kong Frederik X",
                    "Selv har jeg mange gange lånt en andens blik og fået øje på noget nyt.",
                    "https://www.kongehuset.dk/nyheder/laes-h-m-kongens-nytaarstale-2024"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000019"), "Martin Luther King Jr.",
                    "Uddannelsens opgave er derfor at lære os at tænke grundigt og kritisk.",
                    "https://kinginstitute.stanford.edu/king-papers/documents/purpose-education"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000020"), "Jane Austen, Stolthed og fordom",
                    "Mit mod vokser, hver gang nogen prøver at skræmme mig.",
                    "https://www.gutenberg.org/files/1342/1342-h/1342-h.htm"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000021"), "Barack Obama",
                    "Vær ikke bange for at stille spørgsmål. Vær ikke bange for at bede om hjælp, når du har brug for det.",
                    "https://obamawhitehouse.archives.gov/mediaresources/PreparedSchoolRemarks"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000022"), "H.C. Andersen, Den grimme ælling",
                    "Det gør ikke noget at være født i andegården, når man kun har ligget i et svaneæg!",
                    "https://tekster.kb.dk/text/adl-texts-hcaeventyr02val-shoot-workid60936.pdf#page=5"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000023"), "Ralph Waldo Emerson",
                    "Intet stort er nogensinde blevet udrettet uden begejstring.",
                    "https://www.gutenberg.org/cache/epub/16643/pg16643-images.html"),
                (new Guid("d37b26d1-d24e-4128-93aa-000000000024"), "Nelson Mandela",
                    "Uddannelse er det stærkeste våben, du kan bruge til at ændre verden.",
                    "https://www.nelsonmandela.org/nm100-education"),
        ];
    }
}
