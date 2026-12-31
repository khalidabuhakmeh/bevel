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
            work = data.Roles.Select(role => new
            {
                name = role.Company,
                position = role.Title,
                startDate = role.StartDate.ToString("yyyy-MM-dd"),
                summary = role.Summary,
                highlights = role.Highlights,
                location = role.Location
            }),
            projects = data.Projects.Select(caseStudy => new
            {
                name = caseStudy.Title,
                description = caseStudy.Summary,
                highlights = new[] { caseStudy.Metric },
                keywords = caseStudy.Skills,
                url = links.AbsoluteUrl(links.To(caseStudy))
            }),
            skills = data.Skills.Categories.Select(group => new
            {
                name = group.Text,
                keywords = group.Items.Select(skill => skill.Name)
            }),
            education = profile.Education.Select(entry => new
            {
                institution = entry.School,
                studyType = entry.Degree,
                area = entry.Period
            })
        };
    }
}
