using Bunit;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Components;
using Mercantec.Tech.Web.Learning;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Tests;

public sealed class TeacherTrialSubmissionTests
{
    private static TeacherTrial Session(string mode) => new(new QuestView(Guid.NewGuid(), Guid.NewGuid(),
        "Forklar dit valg", "", mode, true, null, true));

    [Fact]
    public void EitherAllowsSeparatePersonalWorkAndAnExplicitlySharedDraft()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var session = Session("either");
        var page = context.Render<TeacherTrialSubmission>(p => p.Add(c => c.Session, session));
        Assert.True(page.Find("option[value=group]").HasAttribute("disabled"));
        Assert.True(page.Find(".hand-in").HasAttribute("disabled"));
        session.Create("Test", true, "standard");
        page.Render(p => p.Add(c => c.Session, session));
        page.Find(".trial-draft textarea").Input("Majas egen besvarelse");
        page.Find(".save-draft").Click();
        session.Switch("Emil");
        page.Render(p => p.Add(c => c.Session, session));
        Assert.DoesNotContain("Majas egen besvarelse", page.Markup);
        Assert.True(page.Find(".hand-in").HasAttribute("disabled"));
        page.Find(".trial-owner").Change("group");
        page.Find(".trial-draft textarea").Input("Gruppekladde fra Emil");
        page.Find(".save-draft").Click();
        session.Switch("Maja");
        page.Render(p => p.Add(c => c.Session, session));
        Assert.Contains("Kladde gemt af Emil", page.Find(".trial-draft").TextContent);
        page.Find(".trial-owner").Change("individual");
        page.Find(".hand-in").Click();
        Assert.Contains("Majas egen besvarelse", page.Find(".trial-revision").TextContent);
        Assert.DoesNotContain("Gruppekladde fra Emil", page.Markup);
    }

    [Fact]
    public void AGroupSharesOneHistoryWithCommentsRevisionsAndOneApproval()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var session = Session("group");
        var approvals = new List<bool>();
        var page = context.Render<TeacherTrialSubmission>(p => p.Add(c => c.Session, session)
            .Add(c => c.OnApproved, (bool group) => approvals.Add(group)));
        Assert.Empty(page.FindAll(".hand-in, .trial-owner"));
        session.Create("Test", true, "standard");
        page.Render(p => p.Add(c => c.Session, session));
        page.Find(".trial-draft textarea").Input("Første forsøg");
        page.Find(".hand-in").Click();
        Assert.Contains("Afleveret af Maja", page.Find(".trial-receipt").TextContent);
        Assert.Empty(page.FindAll(".hand-in"));
        page.Find(".trial-review textarea").Input("Fint emne.");
        page.Find(".trial-comment").Click();
        page.Find(".trial-review textarea").Input("Husk testdata.");
        page.Find(".trial-revise").Click();
        Assert.Empty(approvals);
        session.Switch("Emil");
        page.Render(p => p.Add(c => c.Session, session));
        Assert.Equal(2, page.FindAll(".trial-revision blockquote").Count);
        page.Find(".trial-draft textarea").Input("Rettet med testdata");
        page.Find(".hand-in").Click();
        Assert.Contains("Afleveret af Emil", page.Find(".trial-receipt").TextContent);
        Assert.Contains("Version 2", page.Find(".trial-receipt").TextContent);
        Assert.Contains("Første forsøg", page.FindAll(".trial-revision")[1].TextContent);
        page.Find(".trial-approve").Click();
        session.Switch("Maja");
        page.Render(p => p.Add(c => c.Session, session));
        Assert.True(Assert.Single(approvals));
        Assert.Empty(page.FindAll(".hand-in, .trial-approve"));
        Assert.Contains("Godkendt", page.Find(".trial-receipt").TextContent);
    }

    [Fact]
    public void IndividualAttachmentStaysLocalAndCanBeSubmittedWithoutText()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var module = context.JSInterop.SetupModule("./js/trial-files.js");
        module.Setup<string[]>("attachments", _ => true).SetResult(["blob:trial-test"]);
        var session = Session("individual");
        var approvals = new List<bool>();
        var page = context.Render<TeacherTrialSubmission>(p => p.Add(c => c.Session, session)
            .Add(c => c.OnApproved, (bool group) => approvals.Add(group)));
        Assert.Empty(page.FindAll(".trial-owner"));
        page.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "svar.txt", null, "text/plain"));
        page.WaitForElement(".trial-attachment a");
        page.Find(".hand-in").Click();
        var file = page.Find(".trial-revision a");
        Assert.Equal("blob:trial-test", file.GetAttribute("href"));
        Assert.Equal("svar.txt", file.GetAttribute("download"));
        page.Find(".trial-approve").Click();
        Assert.False(Assert.Single(approvals));
    }
}
