using Bevel.Docs.Data;
using Xunit;

namespace Bevel.Docs.Tests;

public sealed class ContributorAvatarsTests
{
    [Fact]
    public void Email_is_trimmed_lowercased_and_hashed_with_sha256() =>
        Assert.Equal(
            "https://gravatar.com/avatar/973dfe463ec85785f5f95af5ba3906eedb2d931c24e69824a89ea65dba4e813b?s=64&d=identicon",
            ContributorAvatars.UrlFor("  Test@Example.com "));

    [Fact]
    public void Empty_email_still_gets_a_url() =>
        Assert.StartsWith("https://gravatar.com/avatar/e3b0c44298fc1c14", ContributorAvatars.UrlFor(null));
}
