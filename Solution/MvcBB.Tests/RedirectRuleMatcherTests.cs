using MvcBB.Shared.Models.Redirect;
using MvcBB.Shared.Services;

namespace MvcBB.Tests;

public class RedirectRuleMatcherTests
{
    private static RedirectRuleModel Rule(int id, string source, string target, bool permanent = true, bool enabled = true) =>
        new() { Id = id, Source = source, Target = target, IsPermanent = permanent, IsEnabled = enabled };

    private static RedirectMatch? Match(string path, string? query, params RedirectRuleModel[] rules) =>
        RedirectRuleMatcher.Create(rules).Match(path, query);

    [Fact]
    public void QueryPlaceholder_IsCaptured_AndFilledIntoTheTarget()
    {
        var match = Match("/thread.php", "?threadid=42", Rule(1, "/thread.php?threadid={threadId}", "Threads/Details/{threadId}"));

        Assert.NotNull(match);
        Assert.Equal("/Threads/Details/42", match!.Location);
        Assert.Equal(1, match.Rule.Id);
    }

    [Fact]
    public void PostIdRule_TargetsTheExistingGoToPostAction_AndIsAccepted()
    {
        var rule = Rule(1, "/thread.php?postid={postId:int}", "Threads/GoToPost?postId={postId}");

        Assert.Empty(RedirectRuleValidator.Validate(rule, Array.Empty<RedirectRuleModel>()));
        Assert.Equal("/Threads/GoToPost?postId=25309", Match("/thread.php", "?postid=25309", rule)!.Location);
        Assert.Null(Match("/thread.php", "?postid=abc", rule));
    }

    [Fact]
    public void PathPlaceholder_IsCaptured()
    {
        var match = Match("/forum/7/topics", null, Rule(1, "/forum/{boardId}/topics", "/Boards/Details/{boardId}"));

        Assert.Equal("/Boards/Details/7", match!.Location);
    }

    [Fact]
    public void Matching_IgnoresCase_InPathAndQueryName_ButKeepsTheCapturedValue()
    {
        var match = Match("/THREAD.PHP", "ThreadID=AbC", Rule(1, "/thread.php?threadid={id}", "/Threads/Details/{id}"));

        Assert.Equal("/Threads/Details/AbC", match!.Location);
    }

    [Fact]
    public void ATrailingSlash_IsIgnored()
    {
        var rule = Rule(1, "/old/page", "/new");

        Assert.NotNull(Match("/old/page/", null, rule));
        Assert.NotNull(Match("/Old/Page", null, rule));
        Assert.Null(Match("/old/page/more", null, rule));
    }

    [Fact]
    public void ExtraQueryValues_AreIgnored_ButARequiredOneMustBePresent()
    {
        var rule = Rule(1, "/thread.php?threadid={id}", "/Threads/Details/{id}");

        Assert.NotNull(Match("/thread.php", "?page=2&threadid=5&s=abc", rule));
        Assert.Null(Match("/thread.php", "?page=2", rule));
        Assert.Null(Match("/thread.php", null, rule));
    }

    [Fact]
    public void AQueryLiteral_MustMatchItsValue()
    {
        var rule = Rule(1, "/index.php?action=login", "/Account/Login");

        Assert.NotNull(Match("/index.php", "?action=LOGIN", rule));
        Assert.Null(Match("/index.php", "?action=logout", rule));
    }

    [Fact]
    public void ARuleWithoutAQuery_MatchesWhateverQueryTheRequestCarries()
    {
        var rule = Rule(1, "/forum.php", "/Boards");

        Assert.NotNull(Match("/forum.php", "?x=1&y=2", rule));
        Assert.NotNull(Match("/forum.php", null, rule));
    }

    [Fact]
    public void IntPlaceholders_OnlyMatchDigits()
    {
        var rule = Rule(1, "/thread.php?threadid={id:int}", "/Threads/Details/{id}");

        Assert.Equal("/Threads/Details/9", Match("/thread.php", "threadid=9", rule)!.Location);
        Assert.Null(Match("/thread.php", "threadid=nine", rule));
        Assert.Null(Match("/thread.php", "threadid=9x", rule));
    }

    [Fact]
    public void ThePlaceholders_CanBeUsedMoreThanOnce_AndInTheTargetsQuery()
    {
        var match = Match("/a/3/b/4", null, Rule(1, "/a/{x}/b/{y}", "/Search?x={x}&y={y}&again={x}"));

        Assert.Equal("/Search?x=3&y=4&again=3", match!.Location);
    }

    [Fact]
    public void CapturedValues_AreEscaped_SoTheyCanNeverBreakOutOfThePath()
    {
        // A value full of slashes, a host and spaces stays one harmless path segment.
        var match = Match("/thread.php", "threadid=%2F%2Fevil.com%2Fx%20y", Rule(1, "/thread.php?threadid={id}", "/Threads/Details/{id}"));

        Assert.Equal("/Threads/Details/%2F%2Fevil.com%2Fx%20y", match!.Location);
        Assert.True(RedirectRuleText.IsSafeLocation(match.Location));
    }

    [Fact]
    public void ATargetThatStartsWithAPlaceholder_CannotBecomeAnotherSite()
    {
        var match = Match("/go/%2F%2Fevil.com", null, Rule(1, "/go/{where}", "{where}"));

        Assert.NotNull(match);
        Assert.StartsWith("/", match!.Location);
        Assert.False(match.Location.StartsWith("//", StringComparison.Ordinal));
        Assert.DoesNotContain("evil.com/", match.Location);
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    public void DotSegments_AreNotCaptured(string value)
    {
        Assert.Null(Match("/go/" + value, null, Rule(1, "/go/{x}", "/Threads/{x}")));
    }

    [Fact]
    public void ThePlusSignInAQuery_IsASpace()
    {
        var match = Match("/search.php", "q=hello+world", Rule(1, "/search.php?q={term}", "/Search?query={term}"));

        Assert.Equal("/Search?query=hello%20world", match!.Location);
    }

    [Fact]
    public void DisabledRules_AreIgnored()
    {
        Assert.Null(Match("/old", null, Rule(1, "/old", "/new", enabled: false)));
    }

    [Fact]
    public void AMoreSpecificRule_WinsOverAMoreGeneralOne_WhateverTheOrder()
    {
        var general = Rule(1, "/thread.php", "/Boards");
        var specific = Rule(2, "/thread.php?threadid={id}", "/Threads/Details/{id}");

        Assert.Equal("/Threads/Details/3", Match("/thread.php", "threadid=3", general, specific)!.Location);
        Assert.Equal("/Threads/Details/3", Match("/thread.php", "threadid=3", specific, general)!.Location);
        Assert.Equal("/Boards", Match("/thread.php", null, general, specific)!.Location);
    }

    [Fact]
    public void TheOlderRule_WinsAnExactTie()
    {
        var first = Rule(1, "/x/{a}", "/first/{a}");
        var second = Rule(2, "/x/{b}", "/second/{b}");

        Assert.Equal("/first/1", Match("/x/1", null, second, first)!.Location);
    }

    [Fact]
    public void RulesWithABrokenSourceOrTarget_AreSkipped_NotThrown()
    {
        var matcher = RedirectRuleMatcher.Create(new[]
        {
            Rule(1, "/a/{x", "/b"),
            Rule(2, "/c/{x}", "/d/{y}"),
            Rule(3, "/e/{x}/{x}", "/f"),
            Rule(4, "/ok", "/fine")
        });

        Assert.Equal(1, matcher.Count);
        Assert.NotNull(matcher.Match("/ok", null));
    }

    [Fact]
    public void ARootSource_MatchesOnlyTheRoot()
    {
        var rule = Rule(1, "/", "/Boards");

        Assert.NotNull(Match("/", null, rule));
        Assert.Null(Match("/anything", null, rule));
    }

    [Fact]
    public void EmptyMatcher_AndEmptyPath_MatchNothing()
    {
        Assert.Null(RedirectRuleMatcher.Empty.Match("/x", null));
        Assert.Null(Match("", null, Rule(1, "/x", "/y")));
    }

    [Fact]
    public void AnAbsurdlyLongPath_IsNotMatched()
    {
        Assert.Null(Match("/" + new string('a', 5000), null, Rule(1, "/{x}", "/y")));
    }

    [Theory]
    [InlineData("/Admin", true)]
    [InlineData("/admin/Dashboard", true)]
    [InlineData("/Redirects/Edit/3", true)]
    [InlineData("/Account/Login", true)]
    [InlineData("/Administrators", false)]
    [InlineData("/Account/Register", false)]
    [InlineData("/Threads/Details/1", false)]
    public void ReservedPaths_AreRecognised(string path, bool expected)
    {
        Assert.Equal(expected, RedirectRuleText.IsReservedPath(path));
    }

    [Theory]
    [InlineData("/Threads/1", true)]
    [InlineData("/", true)]
    [InlineData("//evil.com", false)]
    [InlineData("/\\evil.com", false)]
    [InlineData("http://evil.com", false)]
    [InlineData("", false)]
    [InlineData("/a\tb", false)]
    public void SafeLocations_AreOnlyLocalPaths(string location, bool expected)
    {
        Assert.Equal(expected, RedirectRuleText.IsSafeLocation(location));
    }
}
