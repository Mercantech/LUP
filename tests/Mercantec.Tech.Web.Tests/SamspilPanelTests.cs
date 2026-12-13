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
        Assert.Equal("/samspil/resultat", panel.Find("a[href*='resultat']").GetAttribute("href"));
        api.OtherAccount = true;
        panel.Find("button").Click();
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
        editor.FindAll(".show-type input")[1].Change(true);
        Assert.Equal("/images/samspil-profiler.webp", editor.Find(".cv-samspil img").GetAttribute("src"));
        Assert.Contains("Virtuos (ISTP)", editor.Find(".cv-samspil").TextContent);
        editor.Find(".cv-toolbar button").Click();
        editor.WaitForAssertion(() => Assert.Equal(1, api.Saves));
        Assert.Equal(new CvSamspil("ISTP", "Vi gennemgår kode sammen hver fredag.", true, true), api.Draft.Samspil);
        Assert.Equal("Min profiltekst", api.Draft.Summary);
        editor.Dispose();

        api.Offline = true;
        var reopened = context.Render<StudentCvEditor>(p => p.Add(c => c.Subject, Subject).Add(c => c.OpenSamspil, true));
        reopened.WaitForAssertion(() => Assert.Single(reopened.FindAll(".samspil [role=alert]")));
        Assert.Contains("hver fredag", reopened.Find(".cv-samspil").TextContent);
        Assert.Single(reopened.FindAll(".cv-samspil img"));
        api.Offline = false;
        api.Result = new("ENFP", 150, DateTimeOffset.UtcNow);
        reopened.Find(".samspil > .actions:last-child button").Click();
        Assert.Contains("ENFP", reopened.Find(".samspil-result").TextContent);
        Assert.Contains("ISTP", reopened.Find(".cv-samspil").TextContent);
        context.Javascript.ConfirmResult = false;
        reopened.Find(".samspil-result button").Click();
        Assert.Contains("hver fredag", reopened.Find(".cv-samspil").TextContent);
        context.Javascript.ConfirmResult = true;
        reopened.Find(".samspil-result button").Click();
        Assert.DoesNotContain("hver fredag", reopened.Find(".cv-samspil").TextContent);
        Assert.DoesNotContain("ENFP", reopened.Find(".cv-samspil").TextContent);
        reopened.Find(".samspil button").Click();
        Assert.Empty(reopened.FindAll(".cv-samspil"));
        reopened.Find(".cv-toolbar button").Click();
        reopened.WaitForAssertion(() => Assert.Null(api.Draft.Samspil));
        Assert.Equal("Min profiltekst", api.Draft.Summary);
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
