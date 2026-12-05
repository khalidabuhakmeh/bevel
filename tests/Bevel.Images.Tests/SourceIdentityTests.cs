using System.Text;
using Bevel.Images.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>
/// One served file must have one file-level memo identity however the URL spells it, and two files that differ only by
/// case on a case-sensitive volume must stay two. The real-disk tests run where the temp volume is case-insensitive
/// (macOS and Windows by default) and skip cleanly elsewhere.
/// </summary>
public sealed class SourceIdentityTests
{
    // ---- identity logic without a disk ----

    /// <summary>A fake file system: mutable directories with last-write stamps, and a clock. Old stamps and a late clock = a steady, trustworthy state.</summary>
    private sealed class FakeDisk
    {
        public static readonly DateTime Old = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public readonly Dictionary<string, string[]> Dirs = new(StringComparer.Ordinal);
        public readonly Dictionary<string, DateTime> Stamps = new(StringComparer.Ordinal);
        public readonly HashSet<string> StatFails = new(StringComparer.Ordinal);
        public DateTimeOffset Now = new(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public int Stats;

        public FakeDisk(params (string Dir, string[] Names)[] dirs)
        {
            foreach (var (d, n) in dirs)
            {
                Dirs[d] = n;
                Stamps[d] = Old;
            }
        }

        public SourceFileIdentity Identity() => new(
            dir => Dirs.TryGetValue(dir, out var n) ? n : throw new DirectoryNotFoundException(dir),
            dir =>
            {
                Stats++;
                if (StatFails.Contains(dir)) throw new IOException("stat failed");
                return Stamps.TryGetValue(dir, out var t) ? t : null;
            },
            () => Now);

        /// <summary>A change to the directory; <paramref name="stampMoves"/> false models a coarse timestamp that did not advance.</summary>
        public void Add(string dir, string name, bool stampMoves = true)
        {
            Dirs[dir] = [.. Dirs[dir], name];
            if (stampMoves) Stamps[dir] = Now.UtcDateTime;
        }
    }

    private static SourceFileIdentity Fake(params (string Dir, string[] Names)[] dirs) => new FakeDisk(dirs).Identity();

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "served");
    private static string P(params string[] parts) => Path.Combine([Root, .. parts]);

    [Fact]
    public void Case_variants_of_one_on_disk_name_share_an_identity()
    {
        var id = Fake((Root, ["Posts"]), (P("Posts"), ["PhotoGalleryBanner.jpg"]));
        var real = id.Canonical(Root, P("Posts", "PhotoGalleryBanner.jpg"));
        Assert.Equal(real, id.Canonical(Root, P("posts", "photogallerybanner.jpg")));
        Assert.Equal(real, id.Canonical(Root, P("POSTS", "PHOTOGALLERYBANNER.JPG")));
        Assert.Equal(P("Posts", "PhotoGalleryBanner.jpg"), real);
    }

    [Fact]
    public void On_a_case_sensitive_volume_two_files_differing_only_by_case_stay_two_identities()
    {
        var id = Fake((Root, ["pics"]), (P("pics"), ["hero.jpg", "Hero.jpg"]));
        var lower = id.Canonical(Root, P("pics", "hero.jpg"));
        var upper = id.Canonical(Root, P("pics", "Hero.jpg"));
        Assert.NotEqual(lower, upper);
        Assert.EndsWith("hero.jpg", lower);
        Assert.EndsWith("Hero.jpg", upper);
    }

    [Fact]
    public void Several_insensitive_candidates_without_an_exact_match_are_not_merged()
    {
        var id = Fake((Root, ["pics"]), (P("pics"), ["hero.jpg", "Hero.jpg"]));
        // 'HERO.JPG' matches two entries and neither exactly: left as written (such a URL would not resolve on a sensitive volume anyway).
        Assert.Equal(P("pics", "HERO.JPG"), id.Canonical(Root, P("pics", "HERO.JPG")));
    }

    [Fact]
    public void Unicode_forms_of_one_name_share_an_identity()
    {
        var nfc = "caf\u00e9.jpg";
        var nfd = "cafe\u0301.jpg";
        var id = Fake((Root, ["pics"]), (P("pics"), [nfc]));
        Assert.Equal(id.Canonical(Root, P("pics", nfc)), id.Canonical(Root, P("pics", nfd)));
        Assert.EndsWith(nfc, id.Canonical(Root, P("pics", nfd)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_cannot_be_matched_or_a_directory_that_cannot_be_read_keeps_its_spelling()
    {
        var id = Fake((Root, ["pics", "other"]), (P("pics"), ["a-long-file-name.jpg"])); // 'other' is listed but cannot be read
        Assert.Equal(P("other", "x.jpg"), id.Canonical(Root, P("other", "x.jpg"))); // unreadable directory
        Assert.Equal("/elsewhere/x.jpg", id.Canonical(Root, "/elsewhere/x.jpg")); // not under the root
        Assert.Equal(P("x.jpg"), id.Canonical("", P("x.jpg"))); // no root known
    }

    [Fact]
    public void Aliases_the_file_system_resolves_without_a_matching_entry_are_folded_so_their_spellings_share_a_key()
    {
        var id = Fake((Root, ["pics"]), (P("pics"), ["a-long-file-name.jpg"]));
        // Windows short names, and trailing dots/spaces that Windows ignores, resolve although no entry has that name.
        var short1 = id.Canonical(Root, P("pics", "ALONGF~1.JPG"));
        Assert.Equal(short1, id.Canonical(Root, P("pics", "alongf~1.jpg")));
        Assert.Equal(short1, id.Canonical(Root, P("pics", "AlongF~1.jpg")));
        var dots = id.Canonical(Root, P("pics", "a-long-file-name.jpg."));
        Assert.Equal(dots, id.Canonical(Root, P("pics", "a-long-file-name.jpg...")));
        Assert.Equal(dots, id.Canonical(Root, P("pics", "A-LONG-FILE-NAME.JPG ")));
        Assert.Equal(P("pics", "a-long-file-name.jpg"), id.Canonical(Root, P("pics", "a-long-file-name.jpg"))); // the real name is untouched
    }

    [Fact]
    public void A_file_created_after_the_listing_is_not_merged_with_a_case_variant_from_the_stale_listing()
    {
        var disk = new FakeDisk((Root, ["pics"]), (P("pics"), ["Hero.jpg"]));
        var id = disk.Identity();
        var first = id.Canonical(Root, P("pics", "Hero.jpg")); // listing taken: only Hero.jpg

        disk.Now = disk.Now.AddMinutes(5);
        disk.Add(P("pics"), "hero.jpg"); // a different file, created later; the directory's timestamp moves
        var second = id.Canonical(Root, P("pics", "hero.jpg"));

        Assert.NotEqual(first, second);
        Assert.EndsWith("hero.jpg", second);
        Assert.EndsWith("Hero.jpg", first);
    }

    [Fact]
    public void A_listing_taken_inside_the_margin_is_not_trusted_even_when_the_timestamp_did_not_move()
    {
        var disk = new FakeDisk((Root, ["pics"]), (P("pics"), ["Hero.jpg"]));
        disk.Stamps[P("pics")] = disk.Now.UtcDateTime.AddMilliseconds(-300); // modified 0.3s before the listing: racy
        var id = disk.Identity();
        var first = id.Canonical(Root, P("pics", "Hero.jpg"));

        disk.Add(P("pics"), "hero.jpg", stampMoves: false); // created in the same timestamp tick: the stamp is unchanged
        var second = id.Canonical(Root, P("pics", "hero.jpg"));

        Assert.NotEqual(first, second); // the stale listing was not used to merge
        Assert.EndsWith("hero.jpg", second);
    }

    [Fact]
    public void A_steady_old_listing_merges_many_spellings_with_one_directory_read()
    {
        var disk = new FakeDisk((Root, ["Posts"]), (P("Posts"), ["Hero.jpg"]));
        var id = disk.Identity();
        var real = id.Canonical(Root, P("Posts", "Hero.jpg"));
        var reads = id.DirectoryListings;
        for (var i = 0; i < 64; i++)
        {
            var name = new string("hero.jpg".Select((c, k) => (i >> (k % 6) & 1) == 1 ? char.ToUpperInvariant(c) : c).ToArray()) + (i % 2 == 0 ? "" : " ");
            Assert.Equal(real, id.Canonical(Root, P(i % 3 == 0 ? "posts" : "Posts", name.TrimEnd(' '))));
        }

        Assert.Equal(reads, id.DirectoryListings); // no further reads: the timestamp check is a stat, not a listing
        Assert.True(disk.Stats > 0);
    }

    [Fact]
    public void A_directory_modified_between_preparations_is_read_again_and_still_merges()
    {
        var disk = new FakeDisk((Root, ["Posts"]), (P("Posts"), ["Hero.jpg"]));
        var id = disk.Identity();
        var real = id.Canonical(Root, P("Posts", "Hero.jpg"));
        var reads = id.DirectoryListings;
        disk.Now = disk.Now.AddMinutes(5);
        disk.Add(P("Posts"), "unrelated.txt");
        Assert.Equal(real, id.Canonical(Root, P("Posts", "hero.jpg")));
        Assert.Equal(reads + 1, id.DirectoryListings);
    }

    [Fact]
    public void When_freshness_cannot_be_established_the_spelling_is_left_unmerged()
    {
        var disk = new FakeDisk((Root, ["Posts"]), (P("Posts"), ["Hero.jpg"]));
        var id = disk.Identity();
        id.Canonical(Root, P("Posts", "Hero.jpg"));
        disk.StatFails.Add(P("Posts"));
        // Listing is cached, the stat now fails and the re-read path is racy-free but the stamp cannot be compared: re-read, then it is fresh again.
        // To make the re-read itself fail, remove the directory from the fake disk.
        disk.Dirs.Remove(P("Posts"));
        Assert.Equal(P("Posts", "hero.jpg"), id.Canonical(Root, P("Posts", "hero.jpg")));
    }

    [Fact]
    public void Inside_the_margin_re_reads_are_bounded_per_directory_and_then_spellings_are_not_merged()
    {
        var disk = new FakeDisk((Root, ["Posts"]), (P("Posts"), ["Hero.jpg"]));
        disk.Stamps[P("Posts")] = disk.Now.UtcDateTime.AddMilliseconds(-100); // permanently racy
        var id = disk.Identity();
        var real = id.Canonical(Root, P("Posts", "Hero.jpg"));

        var merged = 0;
        var asked = 0;
        for (var i = 2; asked < 40; i++)
        {
            // Distinct case spellings of hero.jpg, none of them the on-disk spelling "Hero.jpg".
            var letters = "hero.jpg".Select((c, k) => char.IsLetter(c) && (i >> (k > 4 ? k - 1 : k) & 1) == 1 ? char.ToUpperInvariant(c) : c).ToArray();
            var name = new string(letters);
            if (name == "Hero.jpg") continue;
            asked++;
            if (id.Canonical(Root, P("Posts", name)) == real) merged++;
        }

        Assert.True(id.DirectoryListings <= 2 + SourceFileIdentity.MaxRelistsPerDirectory, $"{id.DirectoryListings} listings"); // root, Posts, plus at most the bound
        Assert.True(merged is > 0 and < 40); // the first few merged from fresh reads; once the bound is reached, the rest stay unmerged
    }

    [Fact]
    public void Each_directory_is_read_once_however_many_spellings_are_asked()
    {
        var id = Fake((Root, ["Posts"]), (P("Posts"), ["Hero.jpg"]));
        for (var i = 0; i < 200; i++) id.Canonical(Root, P("posts", i % 2 == 0 ? "hero.jpg" : "HERO.JPG"));
        id.Canonical(Root, P("Posts", "Hero.jpg"));
        Assert.Equal(2, id.DirectoryListings); // root and Posts
    }

    // ---- real disk, case-insensitive volumes ----

    private static bool CaseInsensitiveTempVolume()
    {
        var probe = Path.Combine(Path.GetTempPath(), "bevel-case-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(probe, "x");
        try
        {
            return File.Exists(probe.ToUpperInvariant());
        }
        finally
        {
            File.Delete(probe);
        }
    }

    /// <summary>Distinct spellings of <paramref name="url"/> obtained by toggling the case of its letters.</summary>
    private static List<string> Spellings(string url, int count)
    {
        var letters = url.Select((c, i) => (c, i)).Where(static x => char.IsLetter(x.c)).Select(static x => x.i).Take(16).ToArray();
        var list = new List<string>();
        for (var mask = 0; list.Count < count && mask < (1 << letters.Length); mask++)
        {
            var chars = url.ToCharArray();
            for (var b = 0; b < letters.Length; b++)
                if ((mask & (1 << b)) != 0) chars[letters[b]] = char.IsUpper(chars[letters[b]]) ? char.ToLowerInvariant(chars[letters[b]]) : char.ToUpperInvariant(chars[letters[b]]);
            list.Add(new string(chars));
        }

        return list;
    }

    private async Task AssertOneFileOneWork(string url)
    {
        Assert.SkipUnless(CaseInsensitiveTempVolume(), "The temp volume is case-sensitive.");
        using var baseline = new MarkdownHardeningTests.Rig(assetPrefixes: ["/posts"]);
        using (var one = baseline.NewScope()) Assert.NotNull(await one.Md(url));
        var probes1 = baseline.Encoder.Probes;
        var calls1 = baseline.CacheCalls;

        using var rig = new MarkdownHardeningTests.Rig(assetPrefixes: ["/posts"]);
        var resolver = rig.Sp.GetRequiredService<ImageSourceResolver>();
        var spellings = Spellings(url, 64);
        var resolvable = spellings.Where(u => resolver.TryResolve(u).Success).ToList();
        Assert.True(resolvable.Count >= 30, $"only {resolvable.Count} spellings resolve; the test needs a case-insensitive lookup");

        using var scope = rig.NewScope();
        var results = new List<BevelResponsiveImage?>();
        foreach (var u in spellings) results.Add(await scope.Md(u));

        Assert.Equal(probes1, rig.Encoder.Probes); // one probe and one set of cache calls for the one file
        Assert.Equal(calls1, rig.CacheCalls);
        Assert.Equal(1, results.Count(static r => r is not null)); // one processed image
        Assert.Equal(2, rig.Collector.Snapshot(scope.Run).Count);
        // Every other resolvable spelling stays plain with a BEVEL134 warning (its variant paths differ only by case).
        Assert.Equal(resolvable.Count - 1, rig.Log.Count(static m => m.StartsWith("warning BEVEL134:", StringComparison.Ordinal)));
    }

    [Fact]
    public Task One_asset_folder_file_in_many_case_spellings_costs_one_probe_and_one_set_of_cache_calls() =>
        AssertOneFileOneWork("/posts/a/hero.jpg");

    [Fact]
    public Task One_wwwroot_file_in_many_case_spellings_costs_one_probe_and_one_set_of_cache_calls() =>
        AssertOneFileOneWork("/pics/baseline.jpg");

    [Fact]
    public async Task The_directory_reads_do_not_multiply_with_the_spellings()
    {
        Assert.SkipUnless(CaseInsensitiveTempVolume(), "The temp volume is case-sensitive.");
        using var rig = new MarkdownHardeningTests.Rig(assetPrefixes: ["/posts"]);
        using var scope = rig.NewScope();
        foreach (var u in Spellings("/posts/a/hero.jpg", 64)) await scope.Md(u);
        Assert.True(scope.Preparer.DirectoryListings <= 3, $"{scope.Preparer.DirectoryListings} directory listings");
    }

    [Fact]
    public async Task A_directory_modified_between_two_preparations_is_read_again_and_still_merges()
    {
        Assert.SkipUnless(CaseInsensitiveTempVolume(), "The temp volume is case-sensitive.");
        using var rig = new MarkdownHardeningTests.Rig(assetPrefixes: ["/posts"]);
        using var scope = rig.NewScope();
        Assert.NotNull(await scope.Md("/posts/a/hero.jpg"));
        var listings = scope.Preparer.DirectoryListings;
        var calls = rig.CacheCalls;

        await File.WriteAllTextAsync(Path.Combine(rig.Root, "Data", "Posts", "a", "note.txt"), "unrelated", TestContext.Current.CancellationToken); // changes the directory's timestamp
        Assert.Null(await scope.Md("/posts/a/HERO.JPG")); // another spelling of the same file: plain (BEVEL134), but identified as the same file

        Assert.Equal(listings + 1, scope.Preparer.DirectoryListings); // the changed directory was read again
        Assert.Equal(calls, rig.CacheCalls); // and the spelling was merged: no second preparation
    }

    [Fact]
    public async Task A_different_file_created_later_under_a_case_variant_name_gets_its_own_dimensions_and_variants()
    {
        // The reviewer's scenario; needs a case-sensitive volume (Linux CI), skipped elsewhere.
        Assert.SkipUnless(!CaseInsensitiveTempVolume(), "The temp volume is case-insensitive.");
        using var rig = new MarkdownHardeningTests.Rig(assetPrefixes: ["/posts"]);
        var fixtures = Path.Combine(GoldenImage.RepoRoot, "tests", "Fixtures", "Images");
        var dir = Path.Combine(rig.Root, "Data", "Posts", "a2");
        Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(fixtures, "baseline.jpg"), Path.Combine(dir, "Hero.jpg")); // 640x480
        Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddHours(-1));
        using var scope = rig.NewScope();

        var first = await scope.Md("/posts/a2/Hero.jpg");
        File.Copy(Path.Combine(fixtures, "large-24mp.jpg"), Path.Combine(dir, "hero.jpg")); // a different image: 6000x4000
        var second = await scope.Md("/posts/a2/hero.jpg");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal((640, 480), (first.Width, first.Height));
        Assert.Equal((6000, 4000), (second.Width, second.Height));
        Assert.NotEqual(first.SrcSet, second.SrcSet);
        Assert.All(second.SrcSet.Split(", "), c => Assert.StartsWith("/posts/a2/hero.", c));
        Assert.All(first.SrcSet.Split(", "), c => Assert.StartsWith("/posts/a2/Hero.", c));
        Assert.Equal(first.SrcSet.Split(", ").Length + second.SrcSet.Split(", ").Length, rig.Collector.Snapshot(scope.Run).Count);
    }

    // ---- a faulted shared task evicts itself ----

    [Fact]
    public async Task A_shared_preparation_that_faults_after_every_waiter_cancelled_is_evicted_and_a_later_request_retries_cleanly()
    {
        var encoder = new FaultingGatedEncoder();
        using var rig = new MarkdownHardeningTests.Rig(encoder: encoder);
        using var scope = rig.NewScope();
        using var cts = new CancellationTokenSource();

        // The component policy lets the IO failure propagate, so the shared task faults.
        var waiter = scope.Preparer.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), cts.Token).AsTask();
        await encoder.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiter); // the only waiter stopped waiting
        Assert.True(scope.Preparer.MemoCount > 0); // the in-flight work was not evicted by the cancellation

        encoder.FailNext = true;
        encoder.Release.SetResult();
        while (scope.Preparer.MemoCount > 0) await Task.Delay(1, TestContext.Current.CancellationToken); // the fault evicts itself

        var retry = await scope.Preparer.PrepareAsync(new PrepareRequest("/pics/baseline.jpg"), TestContext.Current.CancellationToken);
        Assert.NotEmpty(retry.Variants); // clean retry, not the old fault
    }

    private sealed class FaultingGatedEncoder : MarkdownHardeningTests.CountingEncoder
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool FailNext;
        private int _first;

        protected override async Task BeforeProbeAsync()
        {
            if (Interlocked.Exchange(ref _first, 1) != 0) return; // only the first probe is gated and may fail
            Entered.TrySetResult();
            await Release.Task;
            if (FailNext) throw new IOException("probe failed");
        }
    }
}
