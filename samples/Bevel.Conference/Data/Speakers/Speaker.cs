namespace Bevel.Conference.Data;

#region speakers-record
[DataSource("Speakers", "./speakers.yaml", OrderBy = "Name")]
public sealed record Speaker(
    [Unique(IgnoreCase = true)] string Id,
    string Name,
    string Role,
    string Bio,
    string Handle,
    // Optional headshot, a path under wwwroot such as "/img/speakers/ada.jpg". Without one, SpeakerAvatar draws a monogram.
    string? Photo = null);
#endregion speakers-record
