# Speech from TaskAGI

Read this before you change anything about generating, keeping, dividing or deleting speech. Mistakes here use up the user's minutes, or lose what they paid for. [TASKAGI_API.md](../TASKAGI_API.md) says how the service behaves.

| File | What it does |
|---|---|
| `api/TaskAgiClient.cs` | The requests, and trying again |
| `api/SpeechCache.cs` | The speech that is kept. The only way to generate any |
| `api/ScriptConverter.cs` | Checks a whole script, and gets all of its speech |
| `api/DialogSampler.cs` | The speech of one dialog, and its takes, from a `ScriptDocument` |
| `api/TakeKeeper.cs`, `api/ScriptTakes.cs` | Which take a dialog uses, and the totals of all of them |
| `api/SpeechDivider.cs`, `api/SpeechTimer.cs` | Cutting speech in two, and finding when words are said |
| `api/Mp3Joiner.cs`, `api/Mp3Volume.cs` | Work on the frames of MP3s without decoding them |
| `api/VoiceChoice.cs`, `api/VoiceDefaults.cs` | The voices to choose from, and those for characters without one |
| `api/ApiKey.cs`, `api/UsageMeter.cs` | The key, and the minutes that are used |
| `api/ProgressEstimate.cs` | How long something still takes, for exports too |
| `gui/GenerateWindow`, `gui/VoiceWindow`, `gui/SetKeyWindow`, `gui/DeleteTakesWindow`, `gui/DeleteAllTakesWindow` | The dialogs for these |

What is sent, and so what is in the key of the cache, is the text with its mood (`Dialog.RequestText`), the voice, the speed and the language. The number of the take is in the key too, from the second on. Volume, tempo, pitch, pan, effect, delay and pause aren't: they are applied to the audio afterwards, so changing them costs nothing.

In `MainWindow`, all of this starts from `GenerateAsync` and `PlaySpeechAsync`, which only Play and `OnNewTake` have generate anything. `DialogSampler.FindMinutes` says what Play would cost, which the panel shows beside it.

## The speech that is kept

- All speech is generated through `SpeechCache`, which keeps it in files that the command line app and the GUI share, so that nothing is paid for twice. Its key is everything that TaskAGI is sent, so if a request gains a field, add it to the key.
- Whatever asks `SpeechCache` what is kept for the whole script goes in `LookQuickly`, or it looks at the disk once for every dialog, after every letter that is typed. That goes by when the folder last changed, so it also sees what another program does there. `FileName` remembers its last names, so everything that it depends on has to be in what it looks them up by.
- `SpeechCache.PortableFolder`, `genspeech`, is what the folder next to a script with its speech is called unless the user chooses another name, so `SpeechCache.FindPortable` looks in every folder right next to the script, and goes by the names of the files. Whatever opens or imports a script to use its speech has to call `SpeechCache.Add` with those first, before the takes are looked for, as the GUI and the command line app do. `Add` never replaces what is kept, and only takes files with a name from `FileName`, as the folder can come from someone else.
- Synthesized sounds are kept in the same folders, by `SynthStore`, and `MeasureSounds`, `DeleteAll` and `FindPaths` are about those too. Unlike speech, they can always be made again, so they are never counted in minutes. See [sounds.md](sounds.md).

## Takes

- `Dialog.Take` is which performance of the same words to use. It is never sent, but is in the key of `SpeechCache` from the second take on. The first must stay out of it, so that speech from before there were takes, and that of the example, is still found. `SpeechCache.DeleteTake` moves the files of the later takes, so the same name can become another performance. So whatever remembers audio that was made from speech has to use `SpeechCache.KeyOf`, and not `FileName`. `DialogSampler.DeleteTake` also changes the numbers in the script, for every dialog that shares the takes. What it returns is the `HistoryEffect` of the step, with which `ScriptHistory` undoes and redoes the part that isn't in the document. The deleted speech is only in there, so it is gone when the script is closed. `MainWindow.DiscardEffects` puts the takes back when changes are lost, so that they agree with the numbers in the file. `TakeKeeper` sees to it, when a script is opened and after every change, that no dialog uses a take while an earlier one has no speech, and puts a dialog back to its first take when what it says has changed to something new. `ScriptHistory.Settling` and `Restored` make that part of the same step. `ScriptTakes` has the totals for File > Delete Takes, and deletes many as one effect: all of them or, if one can't be, none. File > Delete ALL Takes is about every script instead: `SpeechCache.DeleteAll` empties the folder for good, apart from `ScriptTakes.FileNames` if the user keeps the open script's. If not, `ScriptHistory.ForgetEffects` keeps undo from bringing single takes back. If there are gaps in the takes that are kept, `DialogSampler.CloseGaps` numbers them again. `MainWindow.OnNewTake` generates another take, which uses the user's minutes, so only its button may get there. The list in the panel has only the takes that are kept, and the one that the dialog uses even if it isn't. `MainWindow.ChooseTake` plays one that is chosen there, and never generates any.

## Dividing a dialog

- `DialogSampler.Split` divides a dialog along with its speech, so that neither part has to be generated again. `SpeechDivider` cuts the MP3 between two frames, in the pause that `SpeechTimer` finds there, without encoding it. TaskAGI's frames use data from the ones before them, so the second part starts with a few that `Mp3Volume.Silence` has silenced but that still have their data. The parts played one after another have to be exactly as long as the whole. The place where the user divided counts a little in favor of a pause there, as the times alone can put it a word away. If it still isn't sure of the pause, it says why, and the parts are left without speech. The parts are new takes, from `SpeechCache.AddTake`, which never replaces one. `ScriptDocument.CopySettings` gives the second part the settings, and `DropSharedSettings` takes them away when the two are joined, so if a dialog gains a setting, add it to both.

## The key

- `ApiKey` finds the TaskAGI key: in the `HYPERVOICE_KEY` environment variable, then where Audio > Set TaskAGI Key and the command line app's `--set-key` save it, which is `script2audio/env.dev` in the user's local application data folder, and then in `env.dev` in the folder that the app is run from, such as the top folder, where Git ignores it. Both check a new key with `ApiKey.CheckAsync` first, so that one that doesn't work is never saved. Don't print the key or put it in any other file. Tests must give `ApiKey` temporary folders, so that they never see or change the real one.
