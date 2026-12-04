using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Bevel.Pagefind.Internal;

/// <summary>One allow/deny entry of a synthetic ACL. <paramref name="InheritOnly"/> entries do not apply to the node itself.</summary>
internal sealed record WindowsAce(string Sid, bool IsAllow, int Rights, bool InheritOnly = false);

/// <summary>A path component: reparse flag, owner SID and ACL.</summary>
internal sealed record WindowsNode(string Path, bool IsReparsePoint, string OwnerSid, IReadOnlyList<WindowsAce> Aces);

/// <summary>
///     Windows path rules (security design round 4) as a pure function over a descriptor model, so they run on any OS.
///     <see cref="Check"/> takes the chain from the volume root (index 0) to the binary (last); nodes at or after
///     <c>cacheRootIndex</c> are "cannot be modified", earlier ones "cannot be replaced".
/// </summary>
internal static class WindowsPathPolicy
{
    public const int FileWriteData = 0x2, FileAppendData = 0x4, FileWriteEa = 0x10, FileDeleteChild = 0x40, FileWriteAttributes = 0x100;
    public const int Delete = 0x10000, WriteDac = 0x40000, WriteOwner = 0x80000;
    public const int GenericAll = 0x10000000, GenericWrite = 0x40000000;

    private const int ReplaceRights = Delete | WriteDac | WriteOwner;
    private const int ModifyRights = FileWriteData | FileAppendData | FileWriteEa | FileWriteAttributes | FileDeleteChild | ReplaceRights;

    public const string System = "S-1-5-18";
    public const string Administrators = "S-1-5-32-544";
    public const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    /// <summary>Returns the first violation ("path ... identity ..."), or <c>null</c> when the chain is trusted.</summary>
    public static string? Check(IReadOnlyList<WindowsNode> chain, int cacheRootIndex, string currentUserSid)
    {
        bool Trusted(string sid) => sid == currentUserSid || sid is System or Administrators or TrustedInstaller;

        for (var i = 1; i < chain.Count; i++)
        {
            var node = chain[i];
            var parent = chain[i - 1];
            if (node.IsReparsePoint) return $"'{node.Path}' is a reparse point (symbolic link or junction)";
            if (!Trusted(node.OwnerSid)) return $"'{node.Path}' is owned by {node.OwnerSid}, which is not the current user, SYSTEM or Administrators";

            var mask = i >= cacheRootIndex ? ModifyRights : ReplaceRights;
            foreach (var ace in node.Aces)
            {
                if (!ace.IsAllow || ace.InheritOnly || Trusted(ace.Sid)) continue;
                if (Grants(ace.Rights, mask))
                    return $"'{node.Path}' can be {(i >= cacheRootIndex ? "modified" : "replaced")} by {ace.Sid}";
            }

            foreach (var ace in parent.Aces)
            {
                if (!ace.IsAllow || ace.InheritOnly || Trusted(ace.Sid)) continue;
                if (Grants(ace.Rights, FileDeleteChild))
                    return $"'{parent.Path}' lets {ace.Sid} delete or rename its children, including '{node.Path}'";
            }
        }

        return null;
    }

    private static bool Grants(int rights, int mask) => (rights & (mask | GenericAll | GenericWrite)) != 0;

    /// <summary>Reads the real descriptors for each component from the volume root to <paramref name="binary"/> and checks them.</summary>
    [SupportedOSPlatform("windows")]
    public static string? CheckReal(string cacheEntryDirectory, string cacheRoot, string? binary)
    {
        var full = Path.GetFullPath(cacheEntryDirectory);
        var volume = Path.GetPathRoot(full)!;
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cacheRoot));
        var parts = full[volume.Length..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        var chain = new List<WindowsNode>();
        var path = volume;
        var cacheIndex = 1;
        chain.Add(Read(path, isDirectory: true));
        foreach (var part in parts)
        {
            path = Path.Combine(path, part);
            chain.Add(Read(path, isDirectory: true));
            if (string.Equals(path, rootFull, StringComparison.OrdinalIgnoreCase)) cacheIndex = chain.Count - 1;
        }

        if (binary is not null) chain.Add(Read(Path.GetFullPath(binary), isDirectory: false));
        var me = WindowsIdentity.GetCurrent().User!.Value;
        return Check(chain, cacheIndex, me);
    }

    [SupportedOSPlatform("windows")]
    private static WindowsNode Read(string path, bool isDirectory)
    {
        FileSystemInfo info = isDirectory ? new DirectoryInfo(path) : new FileInfo(path);
        var reparse = info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null;
        FileSystemSecurity security = isDirectory ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        var owner = (security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier)?.Value ?? "unknown";
        var aces = new List<WindowsAce>();
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            aces.Add(new WindowsAce(
                rule.IdentityReference.Value,
                rule.AccessControlType == AccessControlType.Allow,
                (int)rule.FileSystemRights,
                rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)));
        }

        return new WindowsNode(path, reparse, owner, aces);
    }
}
