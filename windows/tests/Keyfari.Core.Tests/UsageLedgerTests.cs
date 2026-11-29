// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;

namespace Keyfari.Core.Tests;

public class UsageLedgerTests
{
    /// <summary>A day of November 2026.</summary>
    private static DateOnly Day(int day) => new(2026, 11, day);

    private static UsageLedger Ledger(params int[] activeDays)
    {
        var ledger = new UsageLedger();
        foreach (var day in activeDays) ledger.Record("example.exe", 1, isNewAction: true, Day(day));
        return ledger;
    }

    private static UsageLedger RoundTrip(UsageLedger ledger) => UsageLedger.FromJson(JsonNode.Parse(ledger.ToJson().ToJsonString()));

    [Fact]
    public void CountsClicksActionsDaysAndApplications()
    {
        var ledger = new UsageLedger();
        ledger.Record("a", 1, isNewAction: true, Day(1));
        // A double click is one action and two clicks.
        ledger.Record("b", 2, isNewAction: true, Day(1));
        ledger.Record("b", 1, isNewAction: true, Day(3));
        Assert.Equal(4, ledger.TotalClicks);
        Assert.Equal(3, ledger.TotalActions);
        Assert.Equal(2, ledger.ActiveDays);
        Assert.Equal(["b", "a"], ledger.AppsByClicks.Select(pair => pair.AppId));
        Assert.Equal([3, 1], ledger.AppsByClicks.Select(pair => pair.Clicks));
    }

    [Fact]
    public void ApplicationsWithEqualClicksAreInAlphabeticalOrder()
    {
        var ledger = new UsageLedger();
        ledger.Record("b", 1, isNewAction: true, Day(1));
        ledger.Record("a", 1, isNewAction: true, Day(1));
        Assert.Equal(["a", "b"], ledger.AppsByClicks.Select(pair => pair.AppId));
    }

    [Fact]
    public void ALaterSecondClickBelongsToTheSameAction()
    {
        var ledger = new UsageLedger();
        ledger.Record("a", 1, isNewAction: true, Day(1));
        ledger.Record("a", 1, isNewAction: false, Day(1));
        Assert.Equal(2, ledger.TotalClicks);
        Assert.Equal(1, ledger.TotalActions);
    }

    [Fact]
    public void AnActionWithoutAClickStillMakesTheDayActive()
    {
        var ledger = new UsageLedger();
        ledger.Record("", 0, isNewAction: true, Day(1));
        Assert.Equal(1, ledger.TotalActions);
        Assert.Equal(0, ledger.TotalClicks);
        Assert.Equal(1, ledger.ActiveDays);
        Assert.Empty(ledger.AppsByClicks);
    }

    [Fact]
    public void ClicksStandInForActionsInOlderData()
    {
        var ledger = UsageLedger.FromJson(JsonNode.Parse("""{"clicksByDay":{"2026-11-01":7},"clicksByApp":{"a":7}}"""));
        Assert.Equal(7, ledger.TotalActions);
        // A late second click must not make that eight.
        ledger.Record("a", 1, isNewAction: false, Day(2));
        Assert.Equal(7, ledger.TotalActions);
        ledger.Record("a", 1, isNewAction: true, Day(2));
        Assert.Equal(8, ledger.TotalActions);
        var again = RoundTrip(ledger);
        Assert.Equal(ledger.ToJson().ToJsonString(), again.ToJson().ToJsonString());
        Assert.Equal(8, again.TotalActions);
    }

    [Fact]
    public void WhatIsWrittenIsReadBackTheSame()
    {
        var ledger = new UsageLedger();
        ledger.Record("code.exe", 2, isNewAction: true, Day(3));
        ledger.Record("explorer.exe", 1, isNewAction: true, Day(4));
        ledger.Record("code.exe", 1, isNewAction: false, Day(4));
        var again = RoundTrip(ledger);
        Assert.Equal(ledger.ClicksByDay, again.ClicksByDay);
        Assert.Equal(ledger.ClicksByApp, again.ClicksByApp);
        Assert.Equal(ledger.TotalActions, again.TotalActions);
        Assert.Equal(
            """{"clicksByDay":{"2026-11-03":2,"2026-11-04":2},"clicksByApp":{"code.exe":3,"explorer.exe":1},"actions":2}""",
            ledger.ToJson().ToJsonString());
    }

    [Fact]
    public void EntriesThatCannotBeReadAreSkipped()
    {
        const string json = """
            {"clicksByDay": {"2026-11-01": 3, "yesterday": 4, "2026-11-02": -1, "2026-11-03": "5", "2026-13-01": 1, "2026-11-04": 2.5},
             "clicksByApp": {"": 2, "a.exe": 3, "b.exe": null},
             "actions": -4}
            """;
        var ledger = UsageLedger.FromJson(JsonNode.Parse(json));
        Assert.Equal(new Dictionary<string, int> { ["2026-11-01"] = 3 }, ledger.ClicksByDay);
        Assert.Equal(new Dictionary<string, int> { ["a.exe"] = 3 }, ledger.ClicksByApp);
        // A negative count of actions is not believed; the clicks stand in.
        Assert.Equal(3, ledger.TotalActions);

        Assert.Equal(0, UsageLedger.FromJson(null).TotalClicks);
        Assert.Equal(0, UsageLedger.FromJson(JsonNode.Parse("[1, 2]")).TotalClicks);
        Assert.Equal(0, UsageLedger.FromJson(JsonNode.Parse("""{"clicksByDay": [1]}""")).TotalClicks);
    }

    [Fact]
    public void TheCurrentStreakEndsTodayOrYesterday()
    {
        var ledger = Ledger(3, 4, 5);
        Assert.Equal(3, ledger.CurrentStreak(Day(5)));
        // Nothing yet today: the streak still stands.
        Assert.Equal(3, ledger.CurrentStreak(Day(6)));
        // A whole day missed: it is gone.
        Assert.Equal(0, ledger.CurrentStreak(Day(7)));
        Assert.Equal(0, new UsageLedger().CurrentStreak(Day(5)));
    }

    [Fact]
    public void TheLongestStreakIsTheLongestRunOfDays()
    {
        Assert.Equal(3, Ledger(1, 2, 5, 6, 7, 9).LongestStreak());
        Assert.Equal(1, Ledger(4).LongestStreak());
        Assert.Equal(0, new UsageLedger().LongestStreak());
    }

    [Fact]
    public void AStreakRunsAcrossTheEndOfAMonth()
    {
        var ledger = new UsageLedger();
        ledger.Record("a", 1, isNewAction: true, new DateOnly(2026, 10, 31));
        ledger.Record("a", 1, isNewAction: true, Day(1));
        Assert.Equal(2, ledger.LongestStreak());
        Assert.Equal(2, ledger.CurrentStreak(Day(1)));
    }

    [Fact]
    public void DayKeysRoundTripAndMalformedOnesAreSkipped()
    {
        Assert.Equal("2026-11-07", UsageLedger.DayKey(Day(7)));
        Assert.Equal(Day(7), UsageLedger.ParseDayKey("2026-11-07"));
        Assert.Null(UsageLedger.ParseDayKey("yesterday"));
    }

    [Fact]
    public void ActivityIsLaidOutByWeekStartingOnTheFirstWeekday()
    {
        // 22 November 2026 is a Sunday; with weeks starting on Monday it ends its week.
        var ledger = new UsageLedger();
        ledger.Record("a", 3, isNewAction: true, Day(22));
        ledger.Record("a", 5, isNewAction: true, Day(16));
        ledger.Record("a", 1, isNewAction: true, Day(9));

        var weeks = ledger.Activity(2, Day(22), DayOfWeek.Monday);
        // The week of 9 November, then the week of 16 November.
        Assert.Equal(2, weeks.Count);
        Assert.Equal([1, 0, 0, 0, 0, 0, 0], weeks[0]);
        Assert.Equal([5, 0, 0, 0, 0, 0, 3], weeks[1]);
    }

    [Fact]
    public void ActivityFollowsAWeekThatStartsOnSunday()
    {
        // With weeks starting on Sunday, 22 November begins a week of its own.
        var weeks = Ledger(22).Activity(1, Day(22), DayOfWeek.Sunday);
        Assert.Equal([1, null, null, null, null, null, null], Assert.Single(weeks));
    }

    [Fact]
    public void DaysThatHaveNotComeAreLeftOut()
    {
        // 18 November 2026 is a Wednesday.
        var weeks = Ledger(18).Activity(1, Day(18), DayOfWeek.Monday);
        Assert.Equal([0, 0, 1, null, null, null, null], Assert.Single(weeks));
        Assert.Empty(new UsageLedger().Activity(0, Day(18), DayOfWeek.Monday));
    }

    [Fact]
    public void ActivityLevelsAreQuartersOfTheBusiestDay()
    {
        Assert.Equal(0, UsageLedger.ActivityLevel(0, 40));
        Assert.Equal(1, UsageLedger.ActivityLevel(1, 40));
        Assert.Equal(1, UsageLedger.ActivityLevel(10, 40));
        Assert.Equal(2, UsageLedger.ActivityLevel(11, 40));
        Assert.Equal(3, UsageLedger.ActivityLevel(30, 40));
        Assert.Equal(4, UsageLedger.ActivityLevel(40, 40));
        Assert.Equal(0, UsageLedger.ActivityLevel(5, 0));
    }
}
