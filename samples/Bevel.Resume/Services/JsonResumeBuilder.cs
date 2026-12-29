using Bevel.Resume.Data;

namespace Bevel.Resume.Services;

/// <summary>Builds a JSON Resume v1 document from the compiled Bevel datasets.</summary>
public static class JsonResumeBuilder
{
    public static object Build(ISiteData data, ISiteLinks links)
    {
        var profile = data.Profile;
        return new
        {
            basics = new
            {
                name = profile.Name,
                label = profile.Role,
                image = links.AbsoluteUrl(links.Asset(profile.Avatar)),
                email = profile.Email,
                url = links.AbsoluteUrl(links.Asset("/")),
                summary = profile.Summary,
                location = new { city = profile.Location },
                profiles = new[]
                {
                    new { network = "GitHub", username = profile.GithubHandle, url = profile.GithubUrl },
                    new { network = "LinkedIn", username = profile.LinkedInHandle, url = profile.LinkedInUrl }
                }
            },
            work = data.Roles.Select(r => new
            {
                name = r.Company,
                position = r.Title,
                startDate = r.StartDate.ToString("yyyy-MM-dd"),
                summary = r.Summary,
                highlights = r.Highlights,
                location = r.Location
            }),
            projects = data.Projects.Select(p => new
            {
                name = p.Title,
                description = p.Summary,
                highlights = new[] { p.Metric },
                keywords = p.Skills,
                url = links.AbsoluteUrl(links.To(p))
            }),
            skills = data.Skills.Categories.Select(g => new
            {
                name = g.Text,
                keywords = g.Items.Select(s => s.Name)
            }),
            education = profile.Education.Select(e => new
            {
                institution = e.School,
                studyType = e.Degree,
                area = e.Period
            })
        };
    }
}
