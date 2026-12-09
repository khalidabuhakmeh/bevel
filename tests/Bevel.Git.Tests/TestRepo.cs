using System.Diagnostics;

namespace Bevel.Git.Tests;

/// <summary>A temp git repository with pinned identities and dates. Hermetic: no global or system git config.</summary>
internal sealed class TestRepo : IDisposable
{
    public string Root { get; }
    public static bool GitAvailable { get; }

    static TestRepo()
    {
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", OperatingSystem.IsWindows() ? "NUL" : "/dev/null");
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", Path.GetTempPath().TrimEnd('/', '\\'));
        try
        {
            GitAvailable = Run(Path.GetTempPath(), null, "--version").Code == 0;
        }
        catch (Exception)
        {
            GitAvailable = false;
        }
    }

    public static void RequireGit()
    {
        if (!GitAvailable) Assert.Skip("git is not installed");
    }

    public TestRepo(bool init = true)
    {
        // Resolve symlinks (macOS /var -> /private/var) so paths match what git prints.
        var tmp = Path.GetFullPath(Path.GetTempPath());
        Root = Path.Combine(tmp, "bevel-git-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        if (init)
        {
            Git("init", "-q", "-b", "main");
            Git("config", "user.name", "Init");
            Git("config", "user.email", "init@example.com");
            Git("config", "commit.gpgsign", "false");
        }
    }

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(Root, true);
        }
        catch (Exception)
        {
            // best effort
        }
    }

    public string Path_(string rel) => Path.Combine(Root, rel.Replace('/', Path.DirectorySeparatorChar));

    public void Write(string rel, string text)
    {
        var p = Path_(rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    public string Git(params string[] args)
    {
        var (code, output, err) = Run(Root, null, args);
        if (code != 0) throw new InvalidOperationException($"git {string.Join(' ', args)} failed: {err}");
        return output;
    }

    /// <summary>Stages everything and commits with a pinned author and date. Returns the commit SHA.</summary>
    public string Commit(string message, string date, string author = "Ann", string email = "ann@example.com", bool allowEmpty = false)
    {
        Git("add", "-A");
        var env = new Dictionary<string, string>
        {
            ["GIT_AUTHOR_NAME"] = author, ["GIT_AUTHOR_EMAIL"] = email, ["GIT_AUTHOR_DATE"] = date,
            ["GIT_COMMITTER_NAME"] = author, ["GIT_COMMITTER_EMAIL"] = email, ["GIT_COMMITTER_DATE"] = date
        };
        var args = new List<string> { "commit", "-q", "-m", message };
        if (allowEmpty) args.Add("--allow-empty");
        var r = Run(Root, env, args.ToArray());
        if (r.Code != 0) throw new InvalidOperationException("git commit failed: " + r.Err);
        return Git("rev-parse", "HEAD").Trim();
    }

    public static (int Code, string Output, string Err) Run(string dir, IDictionary<string, string>? env, params string[] args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env is not null)
            foreach (var (k, v) in env) psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output, err.GetAwaiter().GetResult());
    }
}
