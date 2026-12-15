using System.Net;
using System.Net.Http.Json;
using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Students;
using Microsoft.Extensions.DependencyInjection;

namespace Mercantec.Tech.Web.Tests;

public sealed class SamspilPanelTests
{
    private static readonly Guid Subject = LearningUiTestContext.AccountId;

    [Fact]
    public async Task Profile_requires_an_explicit_lookup_and_offers_the_current_result_only()
    {
        using var api = new SamspilApi { Result = null };
        using var context = await LearningUiTestContext.CreateAsync(api);
        var panel = context.Render<SamspilPanel>(p => p.Add(c => c.Subject, Subject));
        Assert.Equal(0, api.Requests);
        Assert.Equal("/samspil/test", panel.Find("a.action").GetAttribute("href"));
        Assert.Empty(panel.FindAll("a[target='_blank']"));
        panel.Find("button").Click();
        Assert.Contains("ingen aktuel test", panel.Find("[role=status]").TextContent);
        Assert.Empty(panel.FindAll("a[href*='student/cv']"));
        api.Result = new("XXXX", 30, DateTimeOffset.UtcNow);
        panel.Find("button").Click();
        Assert.Contains("Midterprofil (XXXX)", panel.Find(".samspil-result").TextContent);
        Assert.Equal("/student/cv?samspil=1", panel.Find(".samspil-result a").GetAttribute("href"));
        Assert.Equal("/samspil/resultat", panel.Find(".samspil-result a[href*='resultat']").GetAttribute("href"));
        Assert.Contains("30 svar", panel.Find(".result-meta").TextContent);
        Assert.Empty(panel.FindAll(".suggestion, .writing-tip, .privacy"));
        Assert.Single(panel.FindAll(".samspil-stories"));
        Assert.Single(panel.FindAll("a[href='/samspil/software']"));
        Assert.Single(panel.FindAll("a[href='/samspil/typer']"));
        Assert.Single(panel.FindAll("a[href='/samspil/test']"));
        api.OtherAccount = true;
        panel.Find("button[aria-label='Hent resultatet igen']").Click();
        Assert.NotEmpty(panel.FindAll("[role=alert]"));
        Assert.DoesNotContain("XXXX", panel.Markup);
    }

    [Fact]
    public async Task Cv_is_opt_in_editable_and_survives_reload_retest_and_outage()
    {
        using var api = new SamspilApi();
        using var context = await LearningUiTestContext.CreateAsync(api, configure: services => services.AddSingleton<ProfilePhotoClient>());
        var editor = context.Render<StudentCvEditor>(p => p.Add(c => c.Subject, Subject).Add(c => c.OpenSamspil, true));
        editor.WaitForAssertion(() => Assert.Contains("Virtuos", editor.Find(".samspil-result").TextContent));
        Assert.Empty(editor.FindAll(".cv-sheet .cv-samspil"));
        Assert.Equal(0, api.Saves);
        editor.Find(".samspil-result button").Click();
        Assert.Contains("prøve tingene af", editor.Find(".cv-samspil").TextContent);
        Assert.DoesNotContain("ISTP", editor.Find(".cv-sheet").TextContent);
        editor.Find(".samspil textarea").Input("Vi gennemgår kode sammen hver fredag.");
        Assert.Empty(editor.FindAll(".cv-samspil img"));
        editor.FindAll(".show-type input")[0].Change(true);
        Assert.Equal("Virtuos (ISTP)", editor.Find(".cv-samspil h4").TextContent);
        editor.FindAll(".show-type input")[1].Change(true);
        Assert.Equal("/images/samspil-profiler.webp", editor.Find(".cv-samspil img").GetAttribute("src"));
        Assert.Equal("Virtuos (ISTP)", editor.Find(".cv-samspil h4").TextContent);
        editor.Find(".cv-toolbar button").Click();
        editor.WaitForAssertion(() => Assert.Equal(1, api.Saves));
        Assert.Equal(new CvSamspil("ISTP", "Vi gennemgår kode sammen hver fredag.", true, true), api.Draft.Samspil);
        Assert.Equal("Min profiltekst", api.Draft.Summary);
        editor.Dispose();

        api.Offline = true;
        var reopened = context.Render<StudentCvEditor>(p => p.Add(c => c.Subject, Subject).Add(c => c.OpenSamspil, true));
        reopened.WaitForAssertion(() => Assert.Single(reopened.FindAll(".samspil [role=alert]")));
        Assert.Contains("hver fredag", reopened.Find(".cv-samspil").TextContent);
        Assert.Equal("Virtuos (ISTP)", reopened.Find(".cv-samspil h4").TextContent);
        Assert.Single(reopened.FindAll(".cv-samspil img"));
        api.Offline = false;
        api.Result = new("ENFP", 150, DateTimeOffset.UtcNow);
        reopened.Find(".samspil > .actions:last-child button").Click();
        Assert.Contains("ENFP", reopened.Find(".samspil-result").TextContent);
        Assert.Contains("ISTP", reopened.Find(".cv-samspil").TextContent);
        reopened.Find(".other-copy input[value=software]").Change("software");
        Assert.Contains(SamspilCopy.For("ENFP").Suggestion, reopened.Find(".samspil-result").TextContent);
        Assert.Contains(SamspilSoftwareCase.CvFor("ISTP"), reopened.Find(".other-copy").TextContent);
        context.Javascript.ConfirmResult = false;
        reopened.Find(".samspil-result button").Click();
        Assert.Contains("hver fredag", reopened.Find(".cv-samspil").TextContent);
        context.Javascript.ConfirmResult = true;
        reopened.Find(".samspil-result button").Click();
        Assert.DoesNotContain("hver fredag", reopened.Find(".cv-samspil").TextContent);
        Assert.DoesNotContain("ENFP", reopened.Find(".cv-samspil").TextContent);
        reopened.Find(".samspil .cv-remove").Click();
        Assert.Empty(reopened.FindAll(".cv-samspil"));
        reopened.Find(".cv-toolbar button").Click();
        reopened.WaitForAssertion(() => Assert.Null(api.Draft.Samspil));
        Assert.Equal("Min profiltekst", api.Draft.Summary);
    }

    [Fact]
    public async Task Software_preview_is_optional_and_replacing_custom_text_preserves_display_choices()
    {
        using var api = new SamspilApi();
        using var context = await LearningUiTestContext.CreateAsync(api, configure: services => services.AddSingleton<ProfilePhotoClient>());
        var editor = context.Render<StudentCvEditor>(p => p.Add(c => c.Subject, Subject).Add(c => c.OpenSamspil, true));
        editor.WaitForAssertion(() => Assert.Single(editor.FindAll(".proposal")));
        var text = SamspilSoftwareCase.CvFor("ISTP");
        editor.Find(".proposal input[value=software]").Change("software");
        Assert.Equal(text, editor.Find(".proposal .suggestion").TextContent.Trim());
        Assert.Empty(editor.FindAll(".cv-samspil"));
        editor.Find(".proposal button").Click();
        Assert.Contains(text, editor.Find(".cv-samspil").TextContent);
        Assert.DoesNotContain("ISTP", editor.Find(".cv-samspil").TextContent);
        editor.Find(".samspil textarea").Input("Vi testede appen sammen.");
        editor.FindAll(".show-type input")[1].Change(true);
        editor.Find(".proposal input[value=general]").Change("general");
        context.Javascript.ConfirmResult = false;
        editor.Find(".proposal button").Click();
        Assert.Contains("Vi testede appen sammen.", editor.Find(".cv-samspil").TextContent);
        context.Javascript.ConfirmResult = true;
        editor.Find(".proposal button").Click();
        Assert.Contains(SamspilCopy.For("ISTP").Suggestion, editor.Find(".cv-samspil").TextContent);
        Assert.Single(editor.FindAll(".cv-samspil img"));
        Assert.DoesNotContain("ISTP", editor.Find(".cv-samspil").TextContent);
        Assert.Equal(0, api.Saves);
    }

    [Fact]
    public async Task Software_shows_every_type_without_reading_a_student_profile()
    {
        using var api = new SamspilApi();
        using var context = await LearningUiTestContext.CreateAsync(api);
        var page = context.Render<SamspilWorkspace>(p => p.Add(c => c.Subject, Subject).Add(c => c.Section, "software"));
        Assert.Equal(16, page.FindAll(".cast button").Count);
        var proposals = new HashSet<string>();
        var descriptions = new HashSet<string>();
        var positions = new HashSet<string>();
        foreach (var code in SamspilCopy.Codes)
        {
            page.Find($".cast button[aria-label*='{code}']").Click();
            var item = SamspilSoftwareCase.For(code);
            var article = page.Find(".reader").TextContent;
            foreach (var part in new[] { item.Focus, item.Reason, item.Example, item.Pitfall, item.Practice, item.Cv })
            {
                Assert.False(string.IsNullOrWhiteSpace(part));
                Assert.Contains(part, article);
            }
            Assert.True(proposals.Add(item.Cv));
            var scene = page.Find(".reader .software-scene img");
            Assert.Equal("/images/samspil-software.webp", scene.GetAttribute("src"));
            Assert.Equal(item.Alt, scene.GetAttribute("alt"));
            Assert.True(descriptions.Add(item.Alt));
            Assert.False(string.IsNullOrWhiteSpace(item.Alt));
            var index = SamspilCopy.For(code).Portraits[0];
            var position = $"--column:{index % 4};--row:{index / 4}";
            Assert.Equal(position, page.Find(".reader .software-scene").GetAttribute("style"));
            Assert.Equal(position, page.Find("dialog .software-scene").GetAttribute("style"));
            Assert.True(positions.Add(position));
        }
        var mixed = context.Render<SamspilSoftware>(p => p.Add(c => c.Code, "INXP"));
        Assert.Empty(mixed.FindAll(".reader"));
        Assert.Empty(mixed.FindAll(".software-scene"));
        Assert.Equal(3, mixed.FindAll("option").Count);
        mixed.Find("select").Change("INFP");
        Assert.Contains("INFP", mixed.Find(".reader").TextContent);
        Assert.Equal(SamspilSoftwareCase.For("INFP").Alt, mixed.Find(".reader .software-scene img").GetAttribute("alt"));
        Assert.DoesNotContain(SamspilSoftwareCase.CvFor("INXP"), proposals);
        Assert.Equal(0, api.Requests);
    }

    [Fact]
    public void Every_profile_has_a_suggestion_and_midpoints_do_not_assign_a_type()
    {
        var names = new HashSet<string>();
        foreach (var energy in "EIX")
        foreach (var information in "NSX")
        foreach (var decision in "TFX")
        foreach (var approach in "JPX")
        {
            string code = $"{energy}{information}{decision}{approach}";
            var copy = SamspilCopy.For(code);
            Assert.InRange(copy.Suggestion.Length, 1, CvSamspil.MaxLength);
            Assert.InRange(SamspilSoftwareCase.CvFor(code).Length, 1, CvSamspil.MaxLength);
            Assert.Equal(code.Contains('X'), copy.Name == "Midterprofil");
            if (!code.Contains('X')) Assert.True(names.Add(copy.Name));
        }
        Assert.Equal(16, names.Count);
    }

    private sealed class SamspilApi : HttpMessageHandler
    {
        public SamspilResult? Result = new("ISTP", 60, DateTimeOffset.UtcNow);
        public bool Offline, OtherAccount;
        public int Requests, Saves;
        public CvDraft Draft = new("Ada", "", "Min profiltekst", "", [], []);
        private Guid _version;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/me/samspil")
            {
                Requests++;
                Assert.Equal(Subject.ToString(), request.Headers.GetValues(ProfileNameRules.SubjectHeader).Single());
                if (Offline) return new(HttpStatusCode.ServiceUnavailable);
                return Json(new SamspilProfile(OtherAccount ? Guid.NewGuid() : Subject, Result));
            }
            if (request.RequestUri.AbsolutePath != "/api/me/cv") return new(HttpStatusCode.NotFound);
            if (request.Method == HttpMethod.Get)
                return Json(new StudentCv(Subject, _version, Draft, [], [], new(new DateOnly(2026, 12, 13), [], null)));
            var save = await request.Content!.ReadFromJsonAsync<SaveCv>(ct);
            Assert.Equal(Subject, save!.Subject);
            Assert.Equal(_version, save.Version);
            Draft = save.Draft;
            Saves++;
            return Json(_version = Guid.NewGuid());
        }

        private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
    }
}
