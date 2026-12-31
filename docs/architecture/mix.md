# The mix, and playing it

Read this before you change when or how loud anything is heard, or how the script plays while it is edited. [overview.md](overview.md) shows how the parts fit together.

| File | What it does |
|---|---|
| `api/MixLayout.cs` | When everything starts and ends. `ClipAudio` and `MixClip` are here too |
| `api/HitEndings.cs` | How a sound that is made of hits stops |
| `api/MixRenderer.cs`, `api/Limiter.cs`, `api/Ramp.cs` | Add it together, a step at a time, with ramps and limiting |
| `api/LiveMix.cs` | Keeps the mix up to date with the document |
| `api/ScriptMix.cs` | One state of it: where each entry is, and what to do at a gap |
| `api/ClipCache.cs` | Decodes in the background |
| `api/MixPlayback.cs` | Plays a `ScriptMix`, and follows where it is |
| `api/MixLimits.cs`, `api/ScriptLoudness.cs`, `api/LoudnessMeter.cs` | The marks and the figures for volumes in the main window |
| `api/Loudness.cs`, `api/TempoChanger.cs`, `api/Panning.cs` | Volume, tempo and pitch, and pan |
| `api/VoiceEffect.cs` | What a voice or a sound is heard through |
| `api/SoundQueue.cs`, `gui/QueuePlayer.cs` | One sound by itself, repeated or not, without clicks |
| `gui/MixPlayer.cs`, `gui/SamplePlayer.cs`, `gui/AudioOutput.cs` | The speakers |

How the settings of a script, a section, an entry and a block are combined, all in `ScriptParser`:

| Setting | Combined by | Applied to | Sent to TaskAGI |
|---|---|---|---|
| Speed | the nearest one counts | speech | yes |
| Tempo | multiplying | speech, sounds and, for the script's own, the timing | no |
| Pitch | adding | speech and sounds | no |
| Pan | the nearest one counts | speech and sounds | no |
| Effect | the nearest one counts | speech and sounds | no |
| Volume | multiplying percentages | everything | no |

In `MainWindow`, look at `UpdateMix`, `OnPlayMix`, `FollowMix`, `MoveMix`, `ShowMixBusy` and `MarkLimits`.

## Laying it out

- `MixLayout` works out when each clip of speech or sound starts and how loud it is, and never changes once it is made, so other threads can read it. `MixRenderer` adds the clips together from any position, a few milliseconds at a time, and gives the same samples as from the start. Both the player and `Mixer`, which makes the file, use them, so what is heard is what is exported, except that the player is always in stereo, and that an export can have a loudness to reach, on purpose, as that is about the file and not about the script.
- `MixLayout` turns the ramps of cues into a `Ramp` for each `MixClip`, only after it has placed everything, as a `ramp-end` depends on what comes after it. Loops that join share one ramp, so a change to how they join has to keep both sides of it the same. The change at 15 decibels a second is only for loops that join without a ramp. A cue that is played by itself gets its ramps from `SoundQueue.AddRamps`, and `QueuePlayer` applies them.

- With a delay, a sound doesn't start where its cue is, so in `MixLayout` anything about a cue that plays one goes by its `start` and not by `now`. Cueing a sound cuts off or carries on what it last played, and that can turn out to be wrong: the delayed one may be stopped before it starts, or another may start sooner. `FindLast` then cancels it, and `SoundPlay.Undo` puts the one before back as it was. So whatever else `Add` changes in the clip before has to go in `Remember` too. `MixPart.SoundStart` is when the sound is first heard, and `Start` is where the cue is, or the sound if that comes sooner.

- A foley sound that a cue or the end of the script stops isn't cut off by the clock, because a hit that had only just begun was heard as a click, and people hid that with ramps. `MixLayout.AddEnding` gives it a `MixClip.Ending`: only the hits that had started by then, going on until they have died away. The two are the same where they meet, and cross over within a step, which also hides that a changed tempo, pitch or effect can't be joined exactly. `HitEndings.FindWait` decides when the script goes on. With a ramp, the ending starts where that has got to half. `MixLayout` runs in the window's thread after every change, so `HitEndings` only works with times there, and `LazyPieces` makes the audio when `MixLimits` or `MixRenderer` first reads it. `BlockClips` only has the main clip, so whatever needs `Echoes` needs `Ending` too. Files, music and weather stop as they always did.

- `MixPart.Run`, a `SoundRun`, is how a sound that a cue starts goes through its file or recipe, to light up its notes. It has to count whatever moves that: the trims, the tempo, and where a loop that joins another started. So anything new that does has to go in there too.

## Playing it while it is edited

- `LiveMix` is the mix of the script that is being edited. It takes what recipes make from the `SoundCache` that it shares with the windows, so a clip that has to be made again for its tempo or its trims doesn't have to be synthesized again. `MainWindow.Refresh` updates it, and it leaves out what has no speech or has a mistake. `ClipCache` decodes speech and sounds in the background, once each, from the entry that the user is in to the end and then from the start. The first few of those that are missing are urgent, as Play waits for them: they start even while others are being decoded, but only two at a time, as more slow each other down. When the user goes somewhere else, `LiveMix.PrepareFrom` changes the order at once, without waiting for the script to be laid out again. Until something that changed has been decoded, the mix from before goes on. While there is more to decode, it only raises `Decoded` a few times a second, because each time lays out the whole script again in the window's thread. `ScriptMix` is one state of it, with which entries can be heard and when, and `MixPlayback` follows it, pauses at what is missing, and keeps its place when the mix is replaced. `LiveMix.MustWait` says whether it is too early to play from a place, because something there or just after it is still being decoded, and `MainWindow.ShowMixBusy` then dims the button, with a spinner. Anywhere else can be played: `CatchUp` first replaces the mix from before the change with one that has gaps, where `MixPlayback` waits. None of them may ever ask TaskAGI for anything: they find speech with `SpeechCache.Find`, which only looks at what is kept.
- The pieces of an endless loop in `SoundQueue` are parts of the one copy of its audio, because the window lays out the script again after every change, and copying minutes of audio each time froze it. So nothing may ever change the samples of a `SoundPiece`.
- What the app prepares by itself, such as in `ClipCache` and `MixLimits`, runs with `BackgroundWork.Run` and not `Task.Run`, so that the window goes first when a small computer is busy. What the user waits for, such as Play in the panel or an export, stays on the usual threads. A `Parallel` loop that both can get to needs `TaskScheduler.Current` in its options, or it would go back to the usual threads.
- `MixPlayer` plays a mix and `SamplePlayer` a sample, both through `AudioOutput`, which is the only thing that uses SDL. They work on other threads, so a problem there is kept and thrown from the next call on the GUI's. Their tests use SDL's dummy device, which makes no sound.
- `MixPlayback.FindBack` decides where ⏮ goes, and `BackSeconds` is the time after which it goes to the start of the same entry. While it plays, it only goes to entries that it can stay at, or the next press would find the script in the same place again. Another press within `BackSeconds` of the last goes further back whatever has started since, because a short entry is over before anyone can press again. The time must not depend on how long the entry is: half of a short one was tried, and was too little time to press again. `Skip` goes through the time of the mix, so it passes over what isn't in that, and never waits for it.
- `SamplePlayer` goes to another place with a new `QueuePlayer`, which plays `SoundQueue.PiecesFrom` there. Those are exactly the samples that would have been heard after playing up to it, and the `Ramp` goes by the place from the start too. Only `QueuePlayer` adds the short fade that keeps the middle of a sound from clicking. So anything new that changes a sound over time has to go by the place as well.
- `AudioOutput.PrepareAsync` opens a device when the app starts, without a sound, because the first time takes more than a second, and the first piano key would be that late.

## Volume and limiting

- A volume is a percentage of how loud something sounds, not of its samples. Only `Loudness` turns one into what to multiply the audio by, so everything that applies or draws a volume has to use it.
- The volume of a character or a sound in a `Script` is multiplied by those of its section and of the script, in `ScriptParser`, and `SoundSampler.TryRead` does the same for a sound from a `ScriptDocument`. So use `LiveMix.OwnVolume` for what is on a line itself. `TrimWindow` does count the shared volumes, so that what it says about the limiter agrees with the marks. Anything new in `OptionsEntry` also has to go in `ScriptDocumentFile.CopyGood`, or the GUI would play without it.
- `LoudnessMeter` measures how loud audio is to listen to. `ClipAudio` keeps what it finds, and `LiveMix` has `ScriptLoudness` compare the characters and the sounds with the character who speaks for the longest, who is at 100%, for the figures beside them in the main window. Those only use speech that is kept, and only the volumes in `Voices` and `Sounds`.
- `Limiter` turns down what would be too loud. `MixRenderer` uses two for the mix, one that turns down only the sounds, to make room for the speech, and then one for everything, `SoundSampler.LoadToPlay` for a sound that is played by itself, and `Waveform` to draw what it does, so that all three agree about a sound that plays alone. `MixRenderer.StepsBefore` has to be long enough for both to settle, or playing from the middle would sound different.
- `MixLimits` finds which entries the limiter turns down and what volume would avoid it, for the marks in the main window. It asks `MixRenderer` what its limiters did, so it has to change with them. It goes through the whole mix, so `LiveMix` runs it in the background, a moment after a change that can be heard, and raises `LimitsFound`, which is apart from `Decoded` because it needs no new layout. An hour-long script that is limited throughout takes it about two seconds in a Release build.

## Pan

- Only `Panning` turns a pan into what to multiply each side by, for the mix and for what is played by itself. It isn't part of any audio that is decoded, so it stays out of the keys of `LiveMix` and out of `Mixer.ReadSample`, as the volume does, and a change to one is heard without decoding anything again.
- A pan can make one side louder than the audio is, so `MixClip.MostGain` counts it, and `ClipAudio.PeaksAt` is for a sound by itself. `MixLimits` leaves out whatever they say can't be too loud, so without them it would miss marks.
- A clip with a pan makes `MixLayout.Channels` 2. One without any takes the same way through `MixClip.AddTo` as before there was a pan, and must give the same samples.
- A loop that carries on goes to its new pan over `MixClip.PanLength`, from where the one before had got to. A `loop=0` has no pan, and `MixLayout` keeps it where that is.
- `TrimWindow` leaves it out, as it does the tempo, and so does a pronunciation that is played.

## Effects

- `VoiceEffect` is the only thing that knows what the effects are, and both readers, the messages and the panels take the names from it. Unlike a pan, an effect is part of the audio that is decoded, like a tempo, so it is in the keys of `LiveMix` and in `Mixer.ReadSample`, and never in the key of `SpeechCache`.
- `ClipAudio.LoadSpeech` finds where the speech ends before it applies the effect. Otherwise the last sounds could be too quiet to count as speech, and what comes after the dialog would move. `Subtitles` finds the words in `ClipAudio.Plain`, which is the speech without the effect, for the same reason.
- In a loop, the filters start as they are at its end, or there would be a click each time that it repeats.
- Loops that only differ in their effect are other audio, but the same place in both is the same moment, so `ClipAudio.IsSameButForEffect` lets them join. The new `MixClip` has the pieces of the old one too, from the same place on, and `AddPieces` blends from those to its own over `BlendLength`, under the same ramp and pan. So an effect must never change how long a loop is.
- A filter delays what it lets through a little, so the two partly cancel in the middle of a blend. For `through-door` and the storm of the example, that is 1.8 dB at most, and for `phone` and `radio` 3 to 4 dB. Measure it for a new effect.
- `phone`, `radio` and `loudspeaker` are distorted by how loud a clip is next to its own peak, so a quiet voice is as rough as a loud one. Afterwards `FindGain` makes the clip as loud as it was, so that an effect doesn't upset the volumes of a script. `MostGain` is its limit, or a rumble that the effect takes away would come back as noise.
- The echoes of `room`, `hall` and `cathedral` are a clip of their own, `ClipAudio.Echoes` and `MixClip.Echoes`, as they go on after the speech or the sound. Mixed into it, they would move the script, be cut off by a `pause=0`, hide from `SpeechTimer` where the words are, and move with the pan. `BlockClips` only has the main clip, so anything that goes through that and is about what is heard, as `MixLimits` and the tracks are, needs `Echoes` too.
- `distant` is made as loud as the clip was and then 9 dB quieter, so that how much a voice loses to its filters doesn't matter. Its gusts are always the same for the same clip, or playing and exporting would differ. In a loop, a whole number of them has to fit.
- The other loudspeakers of `loudspeaker` are among its echoes, as `Repeats`, so that they go on after the words. Its distortion cuts the sound off, so it works on some moments between the samples too, or it would add wrong notes.
- `thoughts` puts the sides of a voice 60 degrees out of phase. The speech stays as it is, with one channel, and what is added to one side and taken from the other is in the clip with the echoes, so it isn't panned. In mono it cancels out, which costs 1.2 dB. Never put them much further apart, or the voice is lost on one speaker.
- A loop has its echoes in it, those of its end at its start, so that nothing which joins loops has to know about them. Their only drawback is that they move with its pan.
- `SynthReverb` counts its echoes in samples, so `LoadToPlay` changes a sound to the rate of the mix first if it has an effect with echoes.
- It uses `SynthFilter` and `SynthReverb` from `SynthTools.cs`. Don't change that for an effect, as every synthesized sound that people have kept would be made again.
- `TrimWindow` leaves it out, and so does a pronunciation that is played, as for a pan.

## Tempo and pitch

- The tempo makes speech faster after it is generated, unlike the speed, which TaskAGI is sent, so it must never be part of the key in `SpeechCache`. `ScriptParser` multiplies those of the script, all the voices, the character and the dialog into `Dialog.Tempo`. `ClipAudio.LoadSpeech` applies it, with `TempoChanger`, to everything that is heard or exported, and `LiveMix` has it in the key of each clip. `TempoChanger` works best with one voice, and uses longer pieces for a sound. Only the script's tempo is also for its timing: `MixLayout` divides every number of seconds in the Script section by it, and so does `SoundSampler.TryRead` for a cue that is played by itself. So if the format gains another length of time there, divide that too. The trims of a sound are places in its file, so they stay as they are.
- The pitch is like the tempo, but the script itself has none, so it is in `SectionOptionsEntry` and not in `OptionsEntry`. It is in semitones, and those of all the voices, the character and the dialog are added in `Dialog.Pitch`. It must never be part of the key in `SpeechCache` either. `TempoChanger.Change` applies it along with the tempo, so that the audio is only cut into pieces once, and it never changes how long that is.
- The tempo of a sound is those of the script, all the sounds and itself multiplied, in `Sound.Tempo`. A cue multiplies that by its own in `Cue.Tempo`, which is what `SoundSample.Tempo` has. The pitch goes the same way, but is added. `SoundSampler` applies it after the trims, which are always in seconds of the file, and before a loop's ends are joined. `TrimWindow` leaves it out, because it is about the file as it is. A cue only carries on a loop with the same tempo and pitch, as anything else is other audio. A `loop=0` can't have either, and `MixLayout` gives it those of the loop beside it, or it would break that off.
