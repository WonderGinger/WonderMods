using Celeste.Mod.WonderMods.StreakSessions;
using Celeste.Mod.WonderMods.Streaks;
using Xunit;

public class RunReaderTests
{
    const long Frame = StreakTime.FrameTicks;

    // a stand-in for SpeedrunTool's room timer
    bool completed, stopped;
    long time;
    int rooms = 8;
    readonly RunReader runs;

    public RunReaderTests() => runs = new RunReader(() => completed, () => time, () => stopped, () => rooms);

    Run? PlayTo(long frames)
    {
        Run? run = null;
        while (time < frames * Frame && run == null) { time += Frame; run = runs.Update(); }
        return run;
    }

    void Savestate()
    {
        completed = stopped = false;
        time = 0;
        runs.Start();
    }

    [Fact]
    public void Nothing_counts_without_a_savestate()
    {
        Assert.Null(PlayTo(50));
        completed = true;
        Assert.Null(runs.Update());
        Assert.Null(runs.Interrupt());
    }

    [Fact]
    public void A_load_before_the_timer_starts_ends_no_run()
    {
        Savestate();
        runs.Update();
        Assert.Null(runs.Interrupt());
    }

    [Fact]
    public void A_load_mid_run_ends_an_unfinished_run()
    {
        Savestate();
        Assert.Null(PlayTo(50));
        Assert.Equal(new Run(false, 0), runs.Interrupt());
        Assert.Null(runs.Interrupt());
    }

    [Fact]
    public void A_run_ends_once_on_the_frame_it_finishes()
    {
        Savestate();
        PlayTo(100);
        completed = true;
        time += Frame;   // the timer counts one more frame after the finish
        Assert.Equal(new Run(true, 100 * Frame), runs.Update());
        time += 5 * Frame;
        Assert.Null(runs.Update());
        Assert.Null(runs.Interrupt());   // the load after it ends nothing
    }

    [Fact]
    public void At_the_end_of_a_chapter_the_timers_time_is_final()
    {
        Savestate();
        PlayTo(100);
        completed = stopped = true;
        time += Frame;   // the ending frame counts
        Assert.Equal(new Run(true, 101 * Frame), runs.Update());
        Savestate();
        PlayTo(100);
        completed = stopped = true;   // or the timer stopped on the frame before
        Assert.Equal(new Run(true, 100 * Frame), runs.Update());
    }

    [Fact]
    public void A_finish_not_seen_frame_by_frame_is_read_at_the_load()
    {
        Savestate();
        completed = true;
        time = 81 * Frame;
        Assert.Equal(new Run(true, 80 * Frame), runs.Interrupt());
    }

    [Fact]
    public void Each_savestate_starts_a_fresh_run()
    {
        Savestate();
        PlayTo(10);
        completed = true;
        runs.Update();
        Savestate();
        PlayTo(20);
        completed = true;
        time += Frame;
        Assert.Equal(new Run(true, 20 * Frame), runs.Update());
    }

    [Fact]
    public void A_timer_reset_by_something_else_cancels_the_run()
    {
        Savestate();
        PlayTo(50);
        time = 0;   // a teleport, say
        Assert.Null(PlayTo(20));
        completed = true;
        Assert.Null(runs.Update());
    }

    [Fact]
    public void The_run_that_ended_is_kept_until_the_next_one_or_a_cancel()
    {
        Savestate();
        PlayTo(10);
        completed = true;
        var run = runs.Update();
        Assert.NotNull(run);
        Assert.Null(runs.Update());
        Assert.Equal(run, runs.Ended);
        Savestate();
        Assert.Null(runs.Ended);
        PlayTo(5);
        Assert.Equal(new Run(false, 0), runs.Interrupt());
        Assert.Equal(new Run(false, 0), runs.Ended);
        runs.Cancel();
        Assert.Null(runs.Ended);
    }

    [Fact]
    public void A_cancelled_run_never_ends()
    {
        Savestate();
        PlayTo(10);
        runs.Cancel();
        completed = true;
        Assert.Null(runs.Update());
        Assert.Null(runs.Interrupt());
    }

    Run? Finish(long frames)
    {
        PlayTo(frames);
        completed = true;
        time += Frame;
        return runs.Update();
    }

    [Fact]
    public void More_rooms_after_an_early_stop_let_the_run_go_on()
    {
        Savestate();
        Finish(100);
        Assert.False(runs.Reopen());
        rooms = 10;
        completed = false;
        Assert.True(runs.Reopen());
        Assert.Null(runs.Ended);
        Assert.False(runs.Reopen());
        Assert.Equal(new Run(true, 150 * Frame), Finish(150));
    }

    [Fact]
    public void Loading_a_reopened_run_leaves_it_unfinished()
    {
        Savestate();
        Finish(100);
        rooms = 10;
        completed = false;
        runs.Reopen();
        Assert.Equal(new Run(false, 0), runs.Interrupt());
    }

    [Fact]
    public void More_rooms_after_the_end_end_the_run_again_then()
    {
        Savestate();
        Finish(100);
        foreach (int more in new[] { 9, 10 })
        {
            time += 30 * Frame;
            rooms = more;
            Assert.True(runs.Reopen());
            long then = time;
            time += Frame;
            Assert.Equal(new Run(true, then), runs.Update());
        }
        Assert.False(runs.Reopen());
    }

    [Fact]
    public void Rooms_changed_during_a_run_only_matter_to_the_timer()
    {
        Savestate();
        PlayTo(50);
        rooms = 6;
        Assert.False(runs.Reopen());
        Assert.Equal(new Run(true, 100 * Frame), Finish(100));
        Assert.False(runs.Reopen());
    }

    [Fact]
    public void Only_a_finished_run_reopens()
    {
        Savestate();
        PlayTo(50);
        runs.Interrupt();
        rooms = 10;
        Assert.False(runs.Reopen());
        Savestate();
        Finish(100);
        runs.Cancel();
        rooms = 8;
        Assert.False(runs.Reopen());
    }
}
