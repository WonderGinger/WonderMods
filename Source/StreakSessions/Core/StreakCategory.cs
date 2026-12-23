using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// A segment as a category defines it (Categories/*.yaml, shipped with the mod).
public class CategorySegment
{
    public string Name { get; set; } = "";
    /// "Prologue", "1A" … "9A", "1B" … "8B", "1C" … "8C".
    public string Chapter { get; set; } = "";
    /// The game checkpoint it starts at, in English ("Huge Mess", "500 M"), or "Start".
    public string Start { get; set; } = "";
    /// The room runs start in, when it isn't the Start checkpoint's.
    public string StartRoom { get; set; } = "";
    /// Added to the room timer's time to match the goal: "1.581 s".
    public string Offset { get; set; } = "";
    /// A time limit of its own: "6 min".
    public string Limit { get; set; } = "";
    /// Its name on the standards sheet, when that isn't Name.
    public string SheetRow { get; set; } = "";
    /// SpeedrunTool's room timer: "next room" or "current room", and "6" rooms or "end point".
    public string Timer { get; set; } = "";
    public string Rooms { get; set; } = "";
    /// A quicksave shipped with the mod (Quicksaves/*.qs), by name.
    public string Quicksave { get; set; } = "";
    /// "no": not played unless switched on.
    public string Played { get; set; } = "";

    /// A field written with no value ("StartRoom:") reads as null; it means empty.
    internal void FillEmpty()
    {
        Name ??= ""; Chapter ??= ""; Start ??= ""; StartRoom ??= ""; Offset ??= ""; Limit ??= "";
        SheetRow ??= ""; Timer ??= ""; Rooms ??= ""; Quicksave ??= ""; Played ??= "";
    }
}

/// A choice between routes: each option is a set of segments, and Default (else the first
/// option) is played until the player picks another.
public class RouteChoice
{
    public string Choice { get; set; } = "";
    public Dictionary<string, List<string>> Options { get; set; } = new();
    public string Default { get; set; } = "";

    /// The option played when the player hasn't picked one.
    public string Picked => Options.ContainsKey(Default) ? Default : Options.Keys.FirstOrDefault() ?? "";

    /// An option's segments; none for an option it doesn't have.
    public List<string> Members(string option) => Options.TryGetValue(option ?? "", out var m) && m != null ? m : new();
}

public class CategoryDefaults
{
    public int? Target { get; set; }
    public string TimeLimit { get; set; } = "";
}

/// A category's segments and routes, as shipped with the mod. Players choose among them in plans.
public class StreakCategory
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// The standards sheet's tabs its ranks come from, comma-separated.
    public string Sheet { get; set; } = "";
    public CategoryDefaults Defaults { get; set; } = new();
    public List<RouteChoice> Routes { get; set; } = new();
    public List<CategorySegment> Checkpoints { get; set; } = new();

    public static StreakCategory Parse(string yaml)
    {
        var c = StreakLists.Yaml.Deserialize<StreakCategory>(yaml) ?? new StreakCategory();
        c.Id ??= ""; c.Title ??= ""; c.Sheet ??= "";
        c.Defaults ??= new();
        c.Defaults.TimeLimit ??= "";
        c.Routes = (c.Routes ?? new()).Where(r => r != null).ToList();
        foreach (var r in c.Routes) { r.Choice ??= ""; r.Default ??= ""; r.Options ??= new(); }
        c.Checkpoints = (c.Checkpoints ?? new()).Where(s => s != null).ToList();
        foreach (var s in c.Checkpoints) s.FillEmpty();
        return c;
    }

    /// What's wrong with it, for the build-time check of the shipped categories.
    public List<string> Problems(ICollection<string> shippedQuicksaves)
    {
        var problems = new List<string>();
        void Check(bool ok, string what) { if (!ok) problems.Add($"{Id}: {what}"); }
        Check(Id.Length > 0 && Title.Length > 0, "no Id or Title");
        Check(Defaults.TimeLimit.Length == 0 || StreakValues.Times(Defaults.TimeLimit) != null, $"TimeLimit '{Defaults.TimeLimit}'");
        var names = Checkpoints.Select(s => s.Name).ToList();
        foreach (var dup in names.GroupBy(n => n).Where(g => g.Count() > 1)) problems.Add($"{Id}: {dup.Key} twice");
        foreach (var s in Checkpoints)
        {
            string at = $"{s.Name}: ";
            Check(s.Name.Length > 0 && s.Chapter.Length > 0, at + "no Name or Chapter");
            Check(s.Start.Length > 0 || s.StartRoom.Length > 0, at + "no Start or StartRoom");
            Check(s.Offset.Length == 0 || StreakValues.Seconds(s.Offset) != null, at + $"Offset '{s.Offset}'");
            Check(s.Limit.Length == 0 || StreakValues.Minutes(s.Limit) != null, at + $"Limit '{s.Limit}'");
            Check(s.Timer.Length == 0 || StreakCheckpoint.ParseTimer(s.Timer) != null, at + $"Timer '{s.Timer}'");
            Check(s.Rooms.Length == 0 || StreakValues.Rooms(s.Rooms) != null, at + $"Rooms '{s.Rooms}'");
            Check(s.Played.Length == 0 || StreakValues.YesNo(s.Played) != null, at + $"Played '{s.Played}'");
            Check(s.Quicksave.Length == 0 || shippedQuicksaves.Contains(s.Quicksave), at + $"no shipped quicksave '{s.Quicksave}'");
        }
        foreach (var r in Routes)
        {
            Check(r.Options.Count > 0, $"{r.Choice}: no Options");
            Check(r.Default.Length == 0 || r.Options.ContainsKey(r.Default), $"{r.Choice}: Default '{r.Default}' isn't an option");
            foreach (string option in r.Options.Keys)
                foreach (string s in r.Members(option)) Check(names.Contains(s), $"{r.Choice}: {option}: no segment '{s}'");
        }
        foreach (var dup in Routes.SelectMany(r => r.Options.Keys.SelectMany(r.Members).Distinct()).GroupBy(n => n).Where(g => g.Count() > 1))
            problems.Add($"{Id}: {dup.Key} is in two route choices");
        return problems;
    }
}

/// A way to practise a category's segments: Target runs in a row at the goal, or one run at a rank.
public enum PracticeMethod { Streaks, RankPass }

/// The values the files write in words: "24x goal", "6 min", "1.581 s", "end point", "yes".
public static class StreakValues
{
    static double? Number(string text, params string[] units)
    {
        text = (text ?? "").Trim().ToLowerInvariant();
        foreach (string unit in units)
            if (text.EndsWith(unit)) { text = text[..^unit.Length].Trim(); break; }
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n >= 0 ? n : null;
    }

    /// A time limit in times the goal: "24x goal", "24x", "24"; "none" is 0.
    public static double? Times(string text) => (text ?? "").Trim().Equals("none", StringComparison.OrdinalIgnoreCase) ? 0 : Number(text, "x goal", "x");

    public static string TimesText(double times) => times <= 0 ? "none" : $"{times.ToString(CultureInfo.InvariantCulture)}x goal";

    /// "6 min", "6".
    public static int? Minutes(string text) => Number(text, "min") is double n && n == Math.Floor(n) ? (int)n : null;

    /// "1.581 s", "1.581".
    public static double? Seconds(string text) => Number(text, "s");

    /// "6", or "end point" (0).
    public static int? Rooms(string text) => (text ?? "").Trim().Equals("end point", StringComparison.OrdinalIgnoreCase) ? 0
        : Number(text) is double n && n == Math.Floor(n) && n <= 99 ? (int)n : null;

    public static string RoomsText(int rooms) => rooms == 0 ? "end point" : rooms.ToString(CultureInfo.InvariantCulture);

    /// "yes"/"no", "on"/"off", "true"/"false".
    public static bool? YesNo(string text) => (text ?? "").Trim().ToLowerInvariant() switch
    {
        "yes" or "on" or "true" => true,
        "no" or "off" or "false" => false,
        _ => null,
    };

    public static readonly PracticeMethod[] Methods = { PracticeMethod.Streaks, PracticeMethod.RankPass };

    /// "Streaks", "Rank pass".
    public static string MethodText(PracticeMethod method) => method == PracticeMethod.RankPass ? "Rank pass" : "Streaks";

    public static PracticeMethod? Method(string text) =>
        Methods.Where(m => MethodText(m).Equals((text ?? "").Trim(), StringComparison.OrdinalIgnoreCase)).Select(m => (PracticeMethod?)m).FirstOrDefault();

    /// "right away" (true) or "first good run" (false).
    public static bool? ClockRightAway(string text) => (text ?? "").Trim().ToLowerInvariant() switch
    {
        "right away" => true,
        "first good run" => false,
        _ => null,
    };
}
