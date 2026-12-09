using System.Security.Cryptography;
using System.Text;

namespace Bevel.Docs.Data;

public static class ContributorAvatars
{
    /// <summary>Gravatar URL for an email (SHA-256 of the trimmed, lowercased address). <c>d=identicon</c> returns a generated image when there is no avatar.</summary>
    public static string UrlFor(string? email)
        => "https://gravatar.com/avatar/" +
           Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes((email ?? "").Trim().ToLowerInvariant()))) +
           "?s=64&d=identicon";
}
