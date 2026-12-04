namespace BackendProjectTemplate.Infrastructure.Notifications;

internal sealed record EmailTemplateRenderResult(string Subject, string HtmlBody);
