using System.Reflection;
using System.Text.Json;
using Bevel.Markdown;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

public class ProcessorTests
{
    private const string Md = "# Title\n\nHello **world** here.\n\n![alt](/img/a.png)\n\n## Sub\n\nMore words.";

    private static IServiceProvider With() => new ServiceCollection().AddBevelMarkdown().BuildServiceProvider();
    private static IServiceProvider Without() => new ServiceCollection().BuildServiceProvider();

    public static TheoryData<Type> Types => new()
    {
        typeof(WordCountProcessor), typeof(ReadingMinutesProcessor), typeof(HeadingsProcessor),
        typeof(ExcerptProcessor), typeof(PlainTextProcessor), typeof(FirstImageProcessor),
    };

    private static object Make(Type t, IServiceProvider sp) => Activator.CreateInstance(t, sp)!;

    [Theory, MemberData(nameof(Types))]
    public void Missing_registration_throws_BEVELMD001(Type t)
    {
        var ex = Assert.Throws<TargetInvocationException>(() => Make(t, Without()));
        var inner = Assert.IsType<BevelMarkdownException>(ex.InnerException);
        Assert.StartsWith("error BEVELMD001:", inner.Message);
        Assert.Contains("Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevelmd001/", inner.Message);
        Assert.Contains("AddBevelMarkdown", inner.Message);
        Assert.Contains("IBevelDataStartup.ConfigureServices", inner.Message);
        Assert.Contains("Program.cs", inner.Message);
        Assert.Contains("shared extension method", inner.Message);
    }

    [Fact]
    public void Processors_work_and_roundtrip_json()
    {
        var sp = With();
        var words = new WordCountProcessor(sp).Process(Md);
        Assert.True(words > 0);
        Assert.Equal(words, Rt(words));
        Assert.True(new ReadingMinutesProcessor(sp).Process(Md) >= 1);
        var headings = new HeadingsProcessor(sp).Process(Md);
        Assert.Equal(2, headings.Count);
        var back = Rt(headings.ToList())!;
        Assert.Equal(headings, back);
        var excerpt = new ExcerptProcessor(sp).Process(Md);
        Assert.Contains("Hello", excerpt);
        Assert.Equal(excerpt, Rt(excerpt));
        var plain = new PlainTextProcessor(sp).Process(Md);
        Assert.DoesNotContain("**", plain);
        Assert.Equal(plain, Rt(plain));
        var img = new FirstImageProcessor(sp).Process(Md);
        Assert.Equal("/img/a.png", img);
        Assert.Equal(img, Rt(img));
        Assert.Null(Rt(new FirstImageProcessor(sp).Process("no image")));
    }

    private static T? Rt<T>(T v) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v));

    [Fact]
    public void Public_api_hides_service_provider()
    {
        var asm = typeof(IBevelMarkdown).Assembly;
        var processors = new HashSet<Type> { typeof(WordCountProcessor), typeof(ReadingMinutesProcessor), typeof(HeadingsProcessor), typeof(ExcerptProcessor), typeof(PlainTextProcessor), typeof(FirstImageProcessor) };
        foreach (var t in processors) Assert.True(t.IsSealed && t.IsPublic);
        Assert.Null(asm.GetType("Bevel.Markdown.MarkdownProcessorBase"));
        Assert.False(asm.GetType("Bevel.Markdown.Internal.BevelMarkdownGuard")!.IsPublic);
        foreach (var t in asm.GetExportedTypes())
        {
            var members = t.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Cast<MethodBase>()
                .Concat(t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));
            foreach (var m in members)
            {
                if (!m.GetParameters().Any(p => p.ParameterType == typeof(IServiceProvider))) continue;
                Assert.True(m.IsConstructor && processors.Contains(t), $"{t.Name}.{m.Name} exposes IServiceProvider");
            }
        }
    }

    public sealed class MyExcerpt(IBevelMarkdown md) : IProcessor<string, string>
    {
        public string Process(string source) => md.Excerpt(source, 5);
    }

    [Fact]
    public void Custom_processor_with_direct_injection_works()
    {
        var p = ActivatorUtilities.CreateInstance<MyExcerpt>(With());
        Assert.False(string.IsNullOrEmpty(p.Process(Md)));
    }
}
