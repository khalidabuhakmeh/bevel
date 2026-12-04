using System.Runtime.InteropServices;

namespace Bevel.Pagefind.Internal;

/// <summary>
///     Unix ancestor walk (security design A8, round 3): every directory from <c>/</c> down to the cache entry, plus the binary,
///     is checked with <c>lstat</c> semantics. Owner uid is not exposed by the BCL, so this calls the runtime's own
///     <c>libSystem.Native</c> (<c>SystemNative_LStat</c>, <c>SystemNative_GetEUid</c>): its <c>FileStatus</c> struct has one
///     layout on every OS/architecture, unlike libc's <c>struct stat</c>. If the entry points cannot be found the check fails closed.
/// </summary>
internal static class UnixPathTrust
{
    private const int S_IFMT = 0xF000, S_IFDIR = 0x4000, S_IFLNK = 0xA000, S_IFREG = 0x8000, S_ISVTX = 0x200, GroupOtherWrite = 0x12;
    private const int MaxLinkHops = 40;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileStatus
    {
        public int Flags;
        public int Mode;
        public uint Uid;
        public uint Gid;
        public long Size;
        public long ATime, ATimeNsec, MTime, MTimeNsec, CTime, CTimeNsec, BirthTime, BirthTimeNsec;
        public long Dev, RDev, Ino;
        public uint UserFlags;
    }

    [DllImport("libSystem.Native", EntryPoint = "SystemNative_LStat", CharSet = CharSet.Ansi)] // Ansi is UTF-8 on Unix
    private static extern int LStat(string path, out FileStatus status);

    [DllImport("libSystem.Native", EntryPoint = "SystemNative_GetEUid")]
    private static extern uint GetEUid();

    /// <summary>Why a path was rejected; <c>null</c> when trusted.</summary>
    public static string? Check(string directory, string? file)
    {
        if (OperatingSystem.IsWindows()) return null;
        try
        {
            var euid = GetEUid();
            var pending = new List<string>(Path.GetFullPath(directory).Split('/', StringSplitOptions.RemoveEmptyEntries));
            var current = "/";
            var hops = 0;
            var violation = CheckComponent("/", euid, allowSymlink: false, out _);
            if (violation is not null) return violation;

            var i = 0;
            while (i < pending.Count)
            {
                var part = pending[i++];
                if (part == ".") continue;
                if (part == "..") { current = ParentOf(current); continue; }
                var next = current == "/" ? "/" + part : current + "/" + part;
                var v = CheckComponent(next, euid, allowSymlink: current == "/", out var isLink);
                if (v is not null) return v;
                if (isLink)
                {
                    if (++hops > MaxLinkHops) return $"'{next}' leads through too many symbolic links";
                    var target = new FileInfo(next).LinkTarget ?? new DirectoryInfo(next).LinkTarget;
                    if (target is null) return $"'{next}' is a symbolic link that cannot be read";
                    var parts = target.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
                    pending.RemoveRange(0, i);
                    pending.InsertRange(0, parts);
                    i = 0;
                    if (target.StartsWith('/')) current = "/";
                    // else relative to the link's parent, which is "/" (links are only allowed at the top level)
                }
                else current = next;
            }

            if (file is not null)
            {
                var path = current == "/" ? "/" + Path.GetFileName(file) : current + "/" + Path.GetFileName(file);
                return CheckComponent(path, euid, allowSymlink: false, out _, expectFile: true);
            }

            return null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return $"file ownership cannot be read on this platform ({e.GetType().Name})";
        }
    }

    private static string ParentOf(string path)
    {
        var idx = path.LastIndexOf('/');
        return idx <= 0 ? "/" : path[..idx];
    }

    private static string? CheckComponent(string path, uint euid, bool allowSymlink, out bool isLink, bool expectFile = false)
    {
        isLink = false;
        if (LStat(path, out var st) != 0) return $"'{path}' cannot be inspected";
        var type = st.Mode & S_IFMT;
        var trustedOwner = st.Uid == euid || st.Uid == 0;
        if (type == S_IFLNK)
        {
            // Only root-owned aliases directly under "/" (/var -> /private/var, /home -> /var/home) are followed.
            if (!allowSymlink || st.Uid != 0) return $"'{path}' is a symbolic link";
            isLink = true;
            return null;
        }

        if (expectFile ? type != S_IFREG : type != S_IFDIR) return $"'{path}' is not a regular {(expectFile ? "file" : "directory")}";
        if (!trustedOwner) return $"'{path}' is owned by uid {st.Uid}, not the current user or root";
        if ((st.Mode & GroupOtherWrite) != 0)
        {
            var stickyRootDir = !expectFile && (st.Mode & S_ISVTX) != 0 && st.Uid == 0;
            if (!stickyRootDir) return $"'{path}' is writable by group or others";
        }

        return null;
    }
}
