namespace Bevel.Resume.Data;

/// <summary>Computes career counts and years of experience after core datasets load.</summary>
[DependsOn("Roles", "Projects", "Skills", "Skills.Categories", "Talks")]
public sealed class ResumeMetricsLoader : IBevelDataLoader<ResumeMetrics>
{
    public string Name => "Metrics";

    public Task<ResumeMetrics> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var roles = context.Get<IReadOnlyList<Role>>("Roles");
        var projects = context.Get<IReadOnlyList<CaseStudy>>("Projects");
        var skills = context.Get<IReadOnlyList<SkillEntry>>("Skills");
        var categories = context.Get<IReadOnlyList<Group<SkillEntry>>>("Skills.Categories");
        var talks = context.Get<IReadOnlyList<Talk>>("Talks");

        var earliestYear = roles.Count > 0 ? roles.Min(role => role.StartDate.Year) : DateTime.UtcNow.Year;
        var years = Math.Max(1, DateTime.UtcNow.Year - earliestYear);

        var metrics = new ResumeMetrics(
            YearsExperience: years,
            RoleCount: roles.Count,
            CaseStudyCount: projects.Count,
            SkillCount: skills.Count,
            CategoryCount: categories.Count,
            TalkCount: talks.Count);

        context.Log($"Resume metrics: {metrics.YearsExperience} yrs, {metrics.CaseStudyCount} case studies, {metrics.SkillCount} skills.");
        return Task.FromResult(metrics);
    }
}
