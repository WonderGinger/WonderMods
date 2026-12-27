# WonderMods

My personal mod pack. I maintain this mod to support the practice methods I use.

At first, it was just a streak counter and the Return To Map Split button.
The streak counter is still here, but RTM split has moved to
[https://github.com/AxiomeVI/SomeSplitButtons](https://github.com/AxiomeVI/SomeSplitButtons) alongside the
other buttons Axiome added after seeing the RTM split button idea.

## Practice

Currently the only thing my mod really does is help with any% and all red berries speedrun consistency practice.
These tools are Streaks and Rank Pass, which will automate a lot of Speedrun Tool menuing and spreadsheet work,
hopefully making it more worth the time to do structured intentional practice.

Coming soon: IL gauntlets and more, but not in this mod. IL gauntlets happen largely in vanilla Celeste, and similarly the other tools
that need to work outside of the Everest context won't be included here.

Further reading: [How I prepared for the 2024 celeste any% open tournament](https://gist.github.com/WonderGinger/8df5904f296afb8d40f879767d0ebfe1)

Thanks to Astro and Axiome among others for help with the [Celeste Practice Sheet](https://docs.google.com/spreadsheets/d/1-n_znwRIokx32TMMwnW_0wiHUIExgZF1pEYu8VUhXBM)

### Streaks

Streaks are a fun and effective way to practice checkpoints in an environment that is closer to a fullgame run than normal checkpoint practice.

- **Target Streak**: The main idea is that you'll automatically not greed movement as much as you would when doing a checkpoint PB attempt when you have a streak of 1 or more to lose. Default: 5 for any%, 3 for ARB.
- **Time Limit**: You could spend forever trying to get a streak of a really fast time. More efficient would be to only spend a reasonable amount of time on each checkpoint, depending on its length.
  Use this setting to configure how much time you want to spend on each streak before moving on. Default: 60x Goal for any% (1 minute per second of gameplay, e.g. 15 second checkpoint -> 15 minute time limit), 24x Goal for ARB.
- **Clock Starts**: I find it nice to get time to warm up on the checkpoint at least briefly before the clock starts ticking. If "First Good Run" is set, then the clock will start ticking after your streak counter goes to 1.

Choose a Goal rank (or custom Goal time) that correlates with times you would be happy enough getting in a fullgame run, on the edge between "that was bad" and "that's good enough". Typically 2 or 3 ranks lower than your PBs. Note: custom goal times require writing the plan file (Settings > Open Folder).

### Rank Pass

Rank Pass is a way to derust or build confidence in a strat set. The goal is simply to get a streak of 1 in each checkpoint.

Choose a Goal rank that's 1-3 ranks lower than your PBs.

### Common

- **Category**: any% or all red berries. The below settings apply to each mode individually and are not shared.
- **Segments**: Enable or disable certain segments from your list, with toggles for segment groups such as 6b and 3000m for ease of use. By default Prologue is disabled and 8a start is too much of a headache to include.
- **Shuffle**: It's very common to move through the game from beginning to end or vice versa. Enable this and the segment order will be random.

### Cool stuff and things to know

- When you load a segment, Speedrun Tool Room Timer settings will be set for you and a quicksave will be used to drop you off at the beginning with a save state.
- If you want to change a Room Timer configuration: load a segment, change the Room Timer settings, and then select "**Change Setup**".
- ⚠️ 3000m segments are configured to not split on flag touches. If you prefer to split on flag touch, follow the instructions above, but otherwise change Speedrun Tool's "**Time Summit Flag**" setting to off.
- Some All Red Berries segments assume you will use the Some Split Buttons mod. If your room count seems off because you don't use that mod, make sure to **Change Setup**.

## AI use disclosure

I have a similar sentiment towards and experience with AI as Marlin, and I think he put things well in his AI usage disclosure for the Climb Trials mod on GameBanana: [https://gamebanana.com/mods/738178](https://gamebanana.com/mods/738178)
I'm a professional firmware engineer and AI tools are something I have been gaining experience with since 2025. I take a lot of care to wield this tool responsibly.

- AI was used for, to various degrees: writing most of the code, tests / validation tooling, code review
- AI was not used for: creative design, in-game text, practice methods, rank times ([Celeste Practice Sheet](https://docs.google.com/spreadsheets/d/1-n_znwRIokx32TMMwnW_0wiHUIExgZF1pEYu8VUhXBM))
