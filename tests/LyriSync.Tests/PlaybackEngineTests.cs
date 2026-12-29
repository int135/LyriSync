using LyriSync.Core;

namespace LyriSync.Tests;

public class PlaybackEngineTests
{
    private sealed class Rig
    {
        public DateTime Now { get; private set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public PlaybackEngine Engine { get; }
        public LyricsDocument Lyrics { get; }
        public bool Connected { get; set; } = true;
        public bool Playing { get; set; } = true;
        public long PositionMs { get; set; }

        public Rig(bool autoPause, double pauseSeconds = 5)
        {
            Engine = new PlaybackEngine(autoPause, pauseSeconds);
            Lyrics = CreateLyrics();
            Engine.SetLyrics(Lyrics);
        }

        public PlaybackSnapshot Snapshot => new()
        {
            Connected = Connected,
            IsPlaying = Playing,
            Status = Playing ? "playing" : "paused",
            PositionMs = PositionMs,
            DurationMs = 10000,
            CapturedAtUtc = Now,
        };

        public void Advance(double ms) => Now = Now.AddMilliseconds(ms);

        public List<EngineAction> Tick(long? positionMs = null, bool? playing = null, double advanceMs = 80, bool execute = true)
        {
            Advance(advanceMs);
            if (positionMs is not null) PositionMs = positionMs.Value;
            if (playing is not null) Playing = playing.Value;
            var actions = Engine.Tick(Snapshot, Now).ToList();
            if (execute) Execute(actions);
            return actions;
        }

        public List<EngineAction> Execute(IEnumerable<EngineAction> actions, long seekLandingOffsetMs = 300)
        {
            var list = actions.ToList();
            foreach (var action in list)
            {
                switch (action.Kind)
                {
                    case EngineActionKind.Play:
                        Playing = true;
                        break;
                    case EngineActionKind.Pause:
                        Playing = false;
                        break;
                    case EngineActionKind.Seek:
                        PositionMs = action.TargetMs + seekLandingOffsetMs;
                        Playing = action.PlayAfter;
                        break;
                }
            }
            return list;
        }

        public List<EngineAction> Invoke(Func<PlaybackSnapshot, DateTime, IReadOnlyList<EngineAction>> command, bool execute = true)
        {
            var actions = command(Snapshot, Now).ToList();
            if (execute) Execute(actions);
            return actions;
        }
    }

    // Three 1-second lines spaced two seconds apart: 1000–2000, 3000–4000, 5000–6000.
    // Each has two word tokens (the second word starts 500 ms into the line).
    private static LyricsDocument CreateLyrics()
    {
        var doc = new LyricsDocument { Title = "Test", Artist = "Unit" };
        for (var i = 0; i < 3; i++)
        {
            var start = 1000 + i * 2000;
            var line = new LyricSentence
            {
                Index = i,
                StartMs = start,
                EndMs = start + 1000,
                PlainText = $"line{i} mark{i}",
                Script = "en",
            };
            line.Tokens.Add(new LyricToken { Index = 0, Kind = "word", Text = $"line{i}", StartMs = start, EndMs = start + 400 });
            line.Tokens.Add(new LyricToken { Index = 1, Kind = "space", Text = " ", StartMs = start + 400, EndMs = start + 500 });
            line.Tokens.Add(new LyricToken { Index = 2, Kind = "word", Text = $"mark{i}", StartMs = start + 500, EndMs = start + 1000 });
            doc.Sentences.Add(line);
        }
        doc.WordCount = 6;
        return doc;
    }

    [Fact]
    public void Auto_pause_pauses_at_line_end_resumes_after_five_seconds_and_does_not_refire()
    {
        var rig = new Rig(autoPause: true, pauseSeconds: 5);
        rig.Tick(1100, advanceMs: 0); // seed position after lyrics appear
        Assert.Empty(rig.Tick(1900, advanceMs: 900));
        Assert.True(rig.Playing);

        var actions = rig.Tick(1970);
        var action = Assert.Single(actions);
        Assert.Equal(EngineActionKind.Pause, action.Kind);
        Assert.True(rig.Engine.CountdownActive);
        Assert.Equal("resume", rig.Engine.GetView(rig.Snapshot, rig.Now).CountdownMode);
        Assert.False(rig.Playing);

        Assert.Empty(rig.Tick(1970, playing: false, advanceMs: 2000));
        var view = rig.Engine.GetView(rig.Snapshot, rig.Now);
        Assert.InRange(view.CountdownRemainingMs, 2900, 3000);

        actions = rig.Tick(1970, playing: false, advanceMs: 3100);
        Assert.Equal(EngineActionKind.Play, Assert.Single(actions).Kind);
        Assert.False(rig.Engine.CountdownActive);
        Assert.True(rig.Playing);

        // The same line must not pause again after the countdown resumes playback.
        Assert.Empty(rig.Tick(1980));
        Assert.Empty(rig.Tick(2100));
        Assert.Empty(rig.Tick(2500));
    }

    [Fact]
    public void Loop_only_seeks_to_the_line_start_at_the_boundary_and_repeats()
    {
        var rig = new Rig(autoPause: false);
        rig.Tick(1100, advanceMs: 0);
        rig.Invoke((s, now) => rig.Engine.SetLoop(true, s, now));
        Assert.True(rig.Engine.LoopEnabled);
        Assert.Equal(0, rig.Engine.LoopSentence);

        Assert.Empty(rig.Tick(1900, advanceMs: 900));
        var action = Assert.Single(rig.Tick(1970));
        Assert.Equal(EngineActionKind.Seek, action.Kind);
        Assert.Equal(1000, action.TargetMs);
        Assert.True(action.PlayAfter);
        Assert.False(rig.Engine.CountdownActive);
        Assert.Equal(1300, rig.PositionMs);
        Assert.True(rig.Engine.LoopReplayPending);
        Assert.Equal(0, rig.Engine.LoopReplayEpoch);
        Assert.True(rig.Engine.GetView(rig.Snapshot, rig.Now).LoopReplayPending);

        // After landing and seeding, the next boundary loops the same line again.
        Assert.Empty(rig.Tick(1300));
        Assert.False(rig.Engine.LoopReplayPending);
        Assert.Equal(1, rig.Engine.LoopReplayEpoch);
        Assert.Empty(rig.Tick(1900, advanceMs: 900));
        var second = Assert.Single(rig.Tick(1970));
        Assert.Equal(EngineActionKind.Seek, second.Kind);
        Assert.Equal(1000, second.TargetMs);
        Assert.Equal("loop-sentence", second.Reason);
        Assert.True(rig.Engine.LoopReplayPending);
        Assert.Empty(rig.Tick(1300));
        Assert.False(rig.Engine.LoopReplayPending);
        Assert.Equal(2, rig.Engine.LoopReplayEpoch);
    }

    [Fact]
    public void Loop_and_auto_pause_wait_five_seconds_and_restart_the_same_line()
    {
        var rig = new Rig(autoPause: true, pauseSeconds: 5);
        rig.Tick(1100, advanceMs: 0);
        rig.Invoke((s, now) => rig.Engine.SetLoop(true, s, now));

        var pause = Assert.Single(rig.Tick(1970, advanceMs: 900));
        Assert.Equal(EngineActionKind.Pause, pause.Kind);
        Assert.True(rig.Engine.CountdownActive);
        Assert.Equal("loop", rig.Engine.GetView(rig.Snapshot, rig.Now).CountdownMode);

        Assert.Empty(rig.Tick(1970, playing: false, advanceMs: 4950));
        var restart = Assert.Single(rig.Tick(1970, playing: false, advanceMs: 100));
        Assert.Equal(EngineActionKind.Seek, restart.Kind);
        Assert.Equal(1000, restart.TargetMs);
        Assert.True(restart.PlayAfter);
        Assert.False(rig.Engine.CountdownActive);
        Assert.Equal(1300, rig.PositionMs);
        Assert.True(rig.Engine.LoopReplayPending);
        Assert.True(rig.Engine.GetView(rig.Snapshot, rig.Now).LoopReplayPending);

        Assert.Empty(rig.Tick(1300));
        Assert.False(rig.Engine.LoopReplayPending);
        Assert.Equal(1, rig.Engine.LoopReplayEpoch);
        var nextCycle = Assert.Single(rig.Tick(1970, advanceMs: 900));
        Assert.Equal(EngineActionKind.Pause, nextCycle.Kind);
        Assert.True(rig.Engine.CountdownActive);
        Assert.Equal("loop", rig.Engine.GetView(rig.Snapshot, rig.Now).CountdownMode);
    }

    [Fact]
    public void Loop_replay_stays_pending_while_the_old_tail_is_still_reported()
    {
        var rig = new Rig(autoPause: false);
        rig.Tick(1100, advanceMs: 0);
        rig.Invoke((s, now) => rig.Engine.SetLoop(true, s, now));

        var seek = Assert.Single(rig.Tick(1970, execute: false));
        Assert.Equal(EngineActionKind.Seek, seek.Kind);
        Assert.True(rig.Engine.LoopReplayPending);

        // A stale SMTC sample from the previous round must not seed the new round or
        // advance the replay epoch.
        Assert.Empty(rig.Tick(1970, advanceMs: 100));
        Assert.True(rig.Engine.LoopReplayPending);
        Assert.Equal(0, rig.Engine.LoopReplayEpoch);

        rig.Execute(new[] { seek });
        Assert.Empty(rig.Tick(1300));
        Assert.False(rig.Engine.LoopReplayPending);
        Assert.Equal(1, rig.Engine.LoopReplayEpoch);
        Assert.False(rig.Engine.GetView(rig.Snapshot, rig.Now).LoopReplayPending);
    }

    [Fact]
    public void Word_click_seeks_to_word_and_cursor_survives_a_stale_snapshot()
    {
        var rig = new Rig(autoPause: true);
        rig.Tick(1100, advanceMs: 0);

        var actions = rig.Invoke((s, now) => rig.Engine.SeekToWord(1, 2, s, now), execute: false);
        var action = Assert.Single(actions);
        Assert.Equal(EngineActionKind.Seek, action.Kind);
        Assert.Equal(3500, action.TargetMs);
        Assert.True(action.PlayAfter);
        Assert.Equal(1, rig.Engine.CursorSentence);

        // Before the seek has landed, an old SMTC sample must not pull the cursor back.
        rig.Advance(80);
        Assert.Empty(rig.Engine.Tick(rig.Snapshot, rig.Now));
        Assert.Equal(1, rig.Engine.CursorSentence);

        rig.Execute(actions);
        Assert.Equal(3800, rig.PositionMs);
        Assert.True(rig.Playing);
        Assert.Empty(rig.Tick(3800, advanceMs: 80)); // seed new position
        rig.Advance(2000);
        Assert.Empty(rig.Tick(3800, advanceMs: 0));
        Assert.Equal(1, rig.Engine.CursorSentence);
    }

    [Fact]
    public void Prev_and_next_follow_cursor_clamp_at_ends_and_move_with_loop_when_enabled()
    {
        var rig = new Rig(autoPause: false);
        // No lyrics-time tick yet: pressing previous at the intro is a no-op; next starts line 0.
        Assert.Empty(rig.Invoke((s, now) => rig.Engine.SkipSentence(-1, s, now), execute: false));
        var first = rig.Invoke((s, now) => rig.Engine.SkipSentence(1, s, now), execute: false);
        Assert.Equal(1000, Assert.Single(first).TargetMs);
        Assert.Equal(0, rig.Engine.CursorSentence);

        rig.Execute(first);
        rig.Tick(1300, advanceMs: 80);
        rig.Advance(1700); // let the cursor lock expire
        Assert.Empty(rig.Tick(1300, advanceMs: 0));

        var next = rig.Invoke((s, now) => rig.Engine.SkipSentence(1, s, now), execute: false);
        Assert.Equal(3000, Assert.Single(next).TargetMs);
        Assert.Equal(1, rig.Engine.CursorSentence);
        rig.Execute(next);
        rig.Tick(3300, advanceMs: 80);
        rig.Advance(1700);
        rig.Tick(3300, advanceMs: 0);

        var last = rig.Invoke((s, now) => rig.Engine.SkipSentence(1, s, now), execute: false);
        Assert.Equal(5000, Assert.Single(last).TargetMs);
        rig.Execute(last);
        rig.Tick(5300, advanceMs: 80);
        rig.Advance(1700);
        rig.Tick(5300, advanceMs: 0);

        Assert.Empty(rig.Invoke((s, now) => rig.Engine.SkipSentence(1, s, now), execute: false));

        // Enabling loop locks to the current line; navigation moves both cursor and loop target.
        rig.Invoke((s, now) => rig.Engine.SetLoop(true, s, now));
        Assert.Equal(2, rig.Engine.LoopSentence);
        var back = rig.Invoke((s, now) => rig.Engine.SkipSentence(-1, s, now), execute: false);
        Assert.Equal(3000, Assert.Single(back).TargetMs);
        Assert.Equal(1, rig.Engine.LoopSentence);
        Assert.Equal(1, rig.Engine.CursorSentence);
    }

    [Fact]
    public void Toggle_play_and_disabling_auto_pause_both_cancel_a_running_countdown()
    {
        var rig = new Rig(autoPause: true);
        rig.Tick(1100, advanceMs: 0);
        rig.Tick(1970, advanceMs: 900);
        Assert.True(rig.Engine.CountdownActive);

        var play = rig.Invoke((s, now) => rig.Engine.TogglePlay(s), execute: false);
        Assert.Equal(EngineActionKind.Play, Assert.Single(play).Kind);
        Assert.False(rig.Engine.CountdownActive);
        rig.Execute(play);
        Assert.True(rig.Playing);
        rig.Tick(2000);

        // Reach the second line's boundary and trigger auto-pause again.
        var secondPause = rig.Tick(3970, advanceMs: 1970);
        Assert.Equal(EngineActionKind.Pause, Assert.Single(secondPause).Kind);
        Assert.True(rig.Engine.CountdownActive);

        var resume = rig.Invoke((s, now) => rig.Engine.SetAutoPause(false, s, now), execute: false);
        Assert.Equal(EngineActionKind.Play, Assert.Single(resume).Kind);
        Assert.False(rig.Engine.AutoPauseEnabled);
        Assert.False(rig.Engine.CountdownActive);
    }

    [Fact]
    public void External_rewind_rearms_auto_pause_and_large_forward_jump_does_not_fire_skipped_lines()
    {
        var rig = new Rig(autoPause: true);
        rig.Tick(1100, advanceMs: 0);
        rig.Tick(1970, advanceMs: 900);
        rig.Tick(1970, playing: false, advanceMs: 4900);
        rig.Tick(1970, playing: false, advanceMs: 200);
        Assert.True(rig.Playing);
        rig.Tick(2100);

        // Simulate the user dragging QQ Music back into the same line.
        rig.Advance(100);
        rig.PositionMs = 1200;
        Assert.Empty(rig.Engine.Tick(rig.Snapshot, rig.Now));
        Assert.Empty(rig.Tick(1900, advanceMs: 700));
        var refired = rig.Tick(1970, advanceMs: 70);
        Assert.Equal(EngineActionKind.Pause, Assert.Single(refired).Kind);
        rig.Execute(refired);
        rig.Tick(1970, playing: false, advanceMs: 4900);
        rig.Tick(1970, playing: false, advanceMs: 200);
        rig.Tick(2100);

        // A big forward jump (e.g. dragging the progress bar into line 2) must not pause
        // for line 1's boundary that was skipped over.
        rig.Advance(100);
        rig.PositionMs = 3800; // delta 1700; move further to make it unmistakable
        rig.PositionMs = 4700; // delta 2600 from 2100
        Assert.Empty(rig.Engine.Tick(rig.Snapshot, rig.Now));
        Assert.True(rig.Playing);
        Assert.False(rig.Engine.CountdownActive);
    }

    [Fact]
    public void Last_line_also_pauses_once_and_does_not_stall_playback_on_resume()
    {
        var rig = new Rig(autoPause: true, pauseSeconds: 5);
        rig.Tick(5100, advanceMs: 0); // start inside the last line
        Assert.Empty(rig.Tick(5900, advanceMs: 800));
        var pause = rig.Tick(5970, advanceMs: 70);
        Assert.Equal(EngineActionKind.Pause, Assert.Single(pause).Kind);
        Assert.Empty(rig.Tick(5970, playing: false, advanceMs: 4900));
        var resume = rig.Tick(5970, playing: false, advanceMs: 200);
        Assert.Equal(EngineActionKind.Play, Assert.Single(resume).Kind);
        Assert.True(rig.Playing);
        Assert.Empty(rig.Tick(5980));
        Assert.Empty(rig.Tick(6200));
    }

    [Fact]
    public void Loop_mode_keeps_the_view_pinned_to_the_loop_target_during_a_floor_second_tail()
    {
        var rig = new Rig(autoPause: false);
        rig.Tick(1100, advanceMs: 0);
        rig.Invoke((s, now) => rig.Engine.SetLoop(true, s, now));
        // Whole-second seek back to line 0 (start 1000 ms) can temporarily still report
        // a position inside line 1, or just before line 0. The view must not flicker.
        rig.PositionMs = 4500;
        var view = rig.Engine.GetView(rig.Snapshot, rig.Now);
        Assert.Equal(0, view.ActiveSentence);
        Assert.Equal(0, view.LoopSentence);

        rig.PositionMs = 500;
        view = rig.Engine.GetView(rig.Snapshot, rig.Now);
        Assert.Equal(0, view.ActiveSentence);
    }

    [Fact]
    public void Countdown_survives_a_late_paused_position_refresh_from_smtc()
    {
        var rig = new Rig(autoPause: true, pauseSeconds: 5);
        rig.Tick(1100, advanceMs: 0);
        var pause = rig.Tick(1970, advanceMs: 900);
        Assert.Equal(EngineActionKind.Pause, Assert.Single(pause).Kind);
        Assert.False(rig.Playing);
        Assert.True(rig.Engine.CountdownActive);

        // QQ Music sometimes reports "Paused" first and then corrects the timeline
        // position a second or two later. That must not be mistaken for user navigation.
        Assert.Empty(rig.Tick(2700, playing: false, advanceMs: 1900));
        Assert.True(rig.Engine.CountdownActive);
        Assert.Empty(rig.Tick(2700, playing: false, advanceMs: 1500));
        Assert.True(rig.Engine.CountdownActive);

        var resume = rig.Tick(2700, playing: false, advanceMs: 1700);
        Assert.Equal(EngineActionKind.Play, Assert.Single(resume).Kind);
        Assert.True(rig.Playing);
        Assert.False(rig.Engine.CountdownActive);
    }
}
