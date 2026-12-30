using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Resume.Services;

/// <summary>Custom Bevel dev-tools panel summarizing resume content and machine-readable exports.</summary>
public sealed class ResumeDevToolsPanel : IBevelDevToolsPanel
{
    public string Id => "resume.dossier";
    public string Title => "Dossier";
    public int Order => 50;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Site;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var data = context.Services.GetRequiredService<ISiteData>();
        var rows = data.Projects
            .Select(caseStudy => (IReadOnlyList<DevToolsCell>)
            [
                DevToolsCell.Mono(caseStudy.Year),
                DevToolsCell.Plain(caseStudy.Title),
                DevToolsCell.Plain(caseStudy.Metric),
                DevToolsCell.Badge(caseStudy.Featured ? "featured" : "archive",
                    caseStudy.Featured ? DevToolsTone.Success : DevToolsTone.Neutral)
            ])
            .ToList();

        var table = new DevToolsTableBlock(["Year", "Case study", "Headline metric", "Tier"], rows, "Case studies");
        var status = data.Profile.Available ? "Available for hire" : "Booked";
        return ValueTask.FromResult(DevToolsPanelResult.Ok(
            $"{status} · {data.Roles.Count} roles · {data.Projects.Count} case studies · {data.Skills.Count} skills",
            table));
    }
}
