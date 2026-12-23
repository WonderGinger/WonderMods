
using System;
using System.Collections.Generic;
using static Celeste.Mod.WonderMods.Streaks.StreakMessages;

namespace Celeste.Mod.WonderMods.Streaks;

public class StreakState
{
    public int Count { get; set; } = 0;
    public int Best { get; set; } = 0;

    public StreakState Clone()
    {
        return new StreakState()
        {
            Count = this.Count,
            Best = this.Best,
        };
    }
}

public static class StreakCounter 
{
    private static StreakState Cur = new();
    private static LinkedList<StreakState> State = new([new StreakState()]);

    public static void ResetCount()
    {
        int streakCount = GetCount();
        if (0 != streakCount) {
            Say(string.Format("{0} ({1})", DialogIds.StreakCounterResetId.DialogClean(), streakCount));
        }
        Cur.Count = 0;
        AddState();
    }

    public static void Reset()
    {
        Cur = new StreakState();
        State = new([new StreakState()]);
    }

    private static void AddState()
    {
        State.AddFirst(Cur.Clone());
        if (State.Count > 100) {
            State.RemoveLast();
        }
    }

    public static int GetCount() 
    {
        return State.First.Value.Count;
    }

    public static int GetBest() 
    {
        return State.First.Value.Best;
    }

    public static void Add()
    {
        int streakCount = Math.Min(GetCount() + 1, 0xffff);
        bool best = streakCount >= GetBest();
        Cur.Count = streakCount;
        if (best) Cur.Best = streakCount;
        AddState();
        string message = string.Format("{0}: {1}", DialogIds.StreakCounterId.DialogClean(), streakCount);
        Say(best ? message : $"{message} ({GetBest()})");
    }

    public static bool UndoCount()
    {
        if (State.Count <= 1)
        {
            return false;
        }
        State.RemoveFirst();
        Cur = State.First.Value.Clone(); 

        Say(string.Format("{0}: {1} ({2})", DialogIds.StreakCounterId.DialogClean(), GetCount(), GetBest()));
        return true;
    }
}
