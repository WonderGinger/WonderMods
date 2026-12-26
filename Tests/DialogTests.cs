using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

/// The streak text in Dialog/English.txt against the keys the source uses.
public class DialogTests
{
    static string Root([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "..");

    static readonly string[] Lines = Regex.Matches(File.ReadAllText(Path.Combine(Root(), "Dialog", "English.txt")), @"^WM_STREAK_(\w+)=", RegexOptions.Multiline)
        .Select(m => m.Groups[1].Value).ToArray();

    // every ALL_CAPS string in the streak sessions' source is a key; OFF, AUTO and the like are part of one
    static readonly string[] Used = Directory.GetFiles(Path.Combine(Root(), "Source", "StreakSessions"), "*.cs", SearchOption.AllDirectories)
        .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"""([A-Z][A-Z_]+)""").Select(m => m.Groups[1].Value))
        .Except(new[] { "PROLOGUE", "EPILOGUE", "WR", "WM_STREAK_" }).Distinct().ToArray();

    [Fact]
    public void Every_key_used_has_a_line() => Assert.Empty(Used.Except(Lines));

    [Fact]
    public void No_line_is_empty() => Assert.Empty(Regex.Matches(File.ReadAllText(Path.Combine(Root(), "Dialog", "English.txt")), @"^(WM_\w+)=[ \t]*\r?$", RegexOptions.Multiline).Select(m => m.Groups[1].Value));

    [Fact]
    public void Every_line_is_used_once()
    {
        Assert.Empty(Lines.Except(Used).Except(new[] { "COUNTER", "COUNTER_RESET" }));
        Assert.Equal(Lines.Distinct().Count(), Lines.Length);
    }
}
