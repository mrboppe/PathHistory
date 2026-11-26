using PathHistory.Windows;
using Xunit;

namespace PathHistory.Tests;

public sealed class CaptureTests
{
    [Theory]
    [InlineData(true, 1, 1000u, 1100u, null, DialogOutcome.Confirmed)]
    [InlineData(true, 2, uint.MaxValue - 30, 10u, null, DialogOutcome.Confirmed)]
    [InlineData(true, 1, 1000u, 1100u, 1050u, DialogOutcome.Unknown)]
    [InlineData(true, 1, 2000u, 2100u, 1000u, DialogOutcome.Confirmed)]
    [InlineData(true, 0, 1000u, 1100u, null, DialogOutcome.Unknown)]
    [InlineData(true, 1, 1000u, 3500u, null, DialogOutcome.Unknown)]
    [InlineData(false, 1, 1000u, 1100u, null, DialogOutcome.Cancelled)]
    [InlineData(null, 1, 0u, 1100u, null, DialogOutcome.Unknown)]
    public void UsesOnlyFreshPositiveConfirmationWithoutAnInterveningPrompt(bool? signal, int count,
        uint invoke, uint close, uint? prompt, DialogOutcome expected)
    {
        Assert.Equal(expected, CaptureDecision.Evaluate(signal, count, invoke, close, prompt));
    }
}

public sealed class RecentItemsTests
{
    [Fact]
    public void ConfirmsOnlyTheDialogsOwnCandidates()
    {
        Assert.Equal([@"C:\Project\Plan.dgn"], ShellRecent.Match([@"c:\project\PLAN.DGN"], null, [@"C:\Project\Plan.dgn", @"C:\Other\a.txt"]));
        Assert.Empty(ShellRecent.Match([@"C:\Project\Plan.dgn"], null, [@"C:\Other\Plan.dgn"]));
        Assert.Empty(ShellRecent.Match([], null, [@"C:\Project\Plan.dgn"]));
    }

    [Fact]
    public void AcceptsAnExtensionAddedByTheApplication()
    {
        Assert.Equal([@"\\srv\share\1092976\Test.dgn"], ShellRecent.Match([@"\\srv\share\1092976\Test"], null, [@"\\srv\share\1092976\Test.dgn"]));
        Assert.Equal([@"C:\a\report.final.docx"], ShellRecent.Match([@"C:\a\report.final"], null, [@"C:\a\report.final.docx"]));
        Assert.Empty(ShellRecent.Match([@"C:\a\Test"], null, [@"C:\a\Testing.dgn"]));
        Assert.Empty(ShellRecent.Match([@"C:\a\Test"], null, [@"C:\a\Test.dgn.bak"]));
        Assert.Empty(ShellRecent.Match([@"C:\a\Test"], null, [@"C:\a\Test\inner.dgn"]));
    }

    [Fact]
    public void FallsBackToTheNewestRecordInTheDialogFolderOnly()
    {
        // The name was typed and accepted before the observer saw the final value.
        Assert.Equal([@"C:\Work\new name.txt"], ShellRecent.Match([@"C:\Work\draft.txt"], @"C:\Work", [@"C:\Work\new name.txt", @"C:\Work\older.txt"]));
        Assert.Empty(ShellRecent.Match([@"C:\Work\draft.txt"], @"C:\Work", [@"C:\Elsewhere\new.txt", @"C:\Work\older.txt"]));
        Assert.Empty(ShellRecent.Match([], @"C:\Work", [@"C:\Work\Sub\deep.txt"]));
        Assert.Equal([@"C:\Work\Folder"], ShellRecent.Match([@"C:\Work\Folder"], @"C:\Work", [@"C:\Work\Folder"]));
    }
}
