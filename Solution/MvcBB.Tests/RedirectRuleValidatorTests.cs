using MvcBB.Shared.Models.Redirect;
using MvcBB.Shared.Services;

namespace MvcBB.Tests;

public class RedirectRuleValidatorTests
{
    private static RedirectRuleModel Rule(string source, string target, int id = 0, bool enabled = true) =>
        new() { Id = id, Source = source, Target = target, IsEnabled = enabled };

    private static IReadOnlyList<RedirectValidationError> Validate(RedirectRuleModel rule, params RedirectRuleModel[] others) =>
        RedirectRuleValidator.Validate(rule, others);

    [Fact]
    public void AGoodRule_IsAccepted()
    {
        Assert.Empty(Validate(Rule("/thread.php?threadid={threadId}", "Threads/Details/{threadId}")));
    }

    [Theory]
    [InlineData("http://evil.com/x")]
    [InlineData("https://evil.com")]
    [InlineData("//evil.com/x")]
    [InlineData("/\\evil.com")]
    [InlineData("\\\\evil.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:a@b.c")]
    [InlineData("/a/b\\c")]
    [InlineData("/a/\t/evil.com")]
    [InlineData("/a b")]
    [InlineData("/a\r\nSet-Cookie: x=1")]
    public void OpenRedirectTargets_AreRefused(string target)
    {
        var errors = Validate(Rule("/old", target));

        Assert.Contains(errors, e => e.Field == "Target");
    }

    [Theory]
    [InlineData("//evil.com/x")]
    [InlineData("http://evil.com/x")]
    [InlineData("/a\\b")]
    public void SourcesAreHeldToTheSameRule(string source)
    {
        Assert.Contains(Validate(Rule(source, "/new")), e => e.Field == "Source");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyAddresses_AreRefused(string value)
    {
        var errors = Validate(Rule(value, value));

        Assert.Contains(errors, e => e.Field == "Source");
        Assert.Contains(errors, e => e.Field == "Target");
    }

    [Fact]
    public void ATargetWithoutALeadingSlash_IsAccepted()
    {
        Assert.Empty(Validate(Rule("old/page", "new/page")));
    }

    [Fact]
    public void TooLongAddresses_AreRefused()
    {
        var errors = Validate(Rule("/" + new string('a', 600), "/ok"));

        Assert.Contains(errors, e => e.Field == "Source" && e.Message.Contains("500"));
    }

    [Fact]
    public void ATargetPlaceholder_ThatTheSourceDoesNotDefine_IsRefused()
    {
        var errors = Validate(Rule("/thread.php?threadid={id}", "/Threads/Details/{threadId}"));

        Assert.Contains(errors, e => e.Field == "Target" && e.Message.Contains("threadId"));
    }

    [Theory]
    [InlineData("/a/{x")]
    [InlineData("/a/{}")]
    [InlineData("/a/{1x}")]
    [InlineData("/a/{x}/{x}")]
    [InlineData("/a?{k}=1")]
    [InlineData("/a?novalue")]
    public void BrokenSources_AreRefused(string source)
    {
        Assert.Contains(Validate(Rule(source, "/new")), e => e.Field == "Source");
    }

    [Theory]
    [InlineData("/Admin/Dashboard")]
    [InlineData("/admin")]
    [InlineData("/Redirects")]
    [InlineData("/Account/Login")]
    public void ReservedSources_AreRefused(string source)
    {
        Assert.Contains(Validate(Rule(source, "/new")), e => e.Field == "Source" && e.Message.Contains("never apply"));
    }

    [Fact]
    public void ADuplicateSource_IsRefused_IgnoringCaseAndTheLeadingSlash()
    {
        var existing = Rule("/Old/Page", "/a", id: 1);

        Assert.Contains(Validate(Rule("old/page", "/b"), existing), e => e.Message.Contains("already uses"));
    }

    [Fact]
    public void EditingARule_DoesNotClashWithItself()
    {
        // The caller leaves the rule being edited out of "others".
        Assert.Empty(Validate(Rule("/old", "/new", id: 5)));
    }

    [Fact]
    public void ARuleThatRedirectsToItself_IsALoop()
    {
        var errors = Validate(Rule("/thread.php?threadid={id}", "/thread.php?threadid={id}"));

        Assert.Contains(errors, e => e.Field == "Target" && e.Message.Contains("loop"));
    }

    [Fact]
    public void ATargetThatTheRuleItselfMatchesAgain_IsALoop()
    {
        var errors = Validate(Rule("/old/{x}", "/old/{x}"));

        Assert.Contains(errors, e => e.Message.Contains("loop"));
    }

    [Fact]
    public void ATargetCoveredByAnotherRulesSource_ThatLeadsBack_IsALoop()
    {
        var existing = Rule("/b/{x}", "/a/{x}", id: 1);

        var errors = Validate(Rule("/a/{x}", "/b/{x}"), existing);

        Assert.Contains(errors, e => e.Field == "Target" && e.Message.Contains("loop"));
    }

    [Fact]
    public void ALongChain_IsFine_ButANever_EndingOneIsNot()
    {
        var rules = Enumerable.Range(1, 3).Select(i => Rule($"/step{i}", $"/step{i + 1}", id: i)).ToArray();

        Assert.Empty(Validate(Rule("/start", "/step1"), rules));

        // 12 hops is more than anyone should be following.
        var longChain = Enumerable.Range(1, 12).Select(i => Rule($"/hop{i}", $"/hop{i + 1}", id: i)).ToArray();
        Assert.Contains(Validate(Rule("/begin", "/hop1"), longChain), e => e.Message.Contains("chain"));
    }

    [Fact]
    public void DisabledRules_DoNotFormLoops()
    {
        var disabled = Rule("/b/{x}", "/a/{x}", id: 1, enabled: false);

        Assert.Empty(Validate(Rule("/a/{x}", "/b/{x}"), disabled));
    }

    [Fact]
    public void AMoreSpecificOtherRule_ThatSendsAwayFromTheSource_IsNotALoop()
    {
        var existing = Rule("/b/{x}", "/c/{x}", id: 1);

        Assert.Empty(Validate(Rule("/a/{x}", "/b/{x}"), existing));
    }

    [Fact]
    public void ASourceWithAFragment_IsRefused()
    {
        Assert.Contains(Validate(Rule("/a#top", "/b")), e => e.Field == "Source");
    }
}
