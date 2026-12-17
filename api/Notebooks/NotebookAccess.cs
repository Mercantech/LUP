using System.Security.Claims;
using Mercantec.Tech.Api.Auth;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Api.Learning;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Notebooks;

/// <summary>One policy for document bodies, metadata, search, links, collaboration and private media.</summary>
public sealed class NotebookAccess(AppDbContext db)
{
    public IQueryable<NotebookDocument> ReadableDocuments(ClaimsPrincipal user)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return db.NotebookDocuments.Where(d => false);
        var teacher = UserClaims.IsTeacher(user);
        var projects = new ProjectAccess(db).ReadableProjects(user);
        return db.NotebookDocuments.Where(d => d.NotebookId == null ? teacher :
            d.Notebook!.ProjectId != null ? projects.Any(p => p.Id == d.Notebook.ProjectId) :
            teacher || d.Notebook.OwnerSub == sub || db.NotebookShares.Any(s => s.NotebookId == d.NotebookId
                && s.RecipientSub == sub && (s.PageId == null || s.PageId == d.Id)));
    }

    public Task<bool> CanReadAsync(Guid documentId, ClaimsPrincipal user, CancellationToken ct) =>
        ReadableDocuments(user).AnyAsync(d => d.Id == documentId, ct);

    public IQueryable<NotebookDocument> EditableDocuments(ClaimsPrincipal user)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return db.NotebookDocuments.Where(d => false);
        var teacher = UserClaims.IsTeacher(user);
        var access = new ProjectAccess(db);
        var projects = teacher ? access.ManageableProjects(user) : access.EditableProjects(user);
        // Keep the outer query single-table so cover changes can still use ExecuteUpdate.
        var books = db.Notebooks.Where(n => n.ProjectId == null ? n.OwnerSub == sub :
            projects.Any(p => p.Id == n.ProjectId));
        return db.NotebookDocuments.Where(d => d.NotebookId == null ? d.Kind == "template" && teacher :
            books.Any(n => n.Id == d.NotebookId));
    }

    public Task<bool> CanEditAsync(Guid documentId, ClaimsPrincipal user, CancellationToken ct) =>
        EditableDocuments(user).AnyAsync(d => d.Id == documentId, ct);

    public IQueryable<Notebook> ReadableWholeNotebooks(ClaimsPrincipal user)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return db.Notebooks.Where(n => false);
        var teacher = UserClaims.IsTeacher(user);
        var projects = new ProjectAccess(db).ReadableProjects(user);
        return db.Notebooks.Where(n => n.ProjectId != null ? projects.Any(p => p.Id == n.ProjectId) :
            teacher || n.OwnerSub == sub || db.NotebookShares.Any(s =>
                s.NotebookId == n.Id && s.RecipientSub == sub && s.PageId == null));
    }

    public Task<bool> CanCommentAsync(Guid documentId, ClaimsPrincipal user, CancellationToken ct)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return Task.FromResult(false);
        var teacher = UserClaims.IsTeacher(user);
        return ReadableDocuments(user).AnyAsync(d => d.Id == documentId && d.NotebookId != null
            && (teacher || d.Notebook!.ProjectId != null || d.Notebook.OwnerSub == sub), ct);
    }

    public Task<bool> CanShareNotebookAsync(Guid notebookId, ClaimsPrincipal user, CancellationToken ct)
    {
        if (UserClaims.GetSub(user) is not Guid sub) return Task.FromResult(false);
        return db.Notebooks.AnyAsync(n => n.Id == notebookId && n.ProjectId == null && n.OwnerSub == sub, ct);
    }
}
