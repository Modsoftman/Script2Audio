# Exporting audio

Read this before you change what an exported file has in it, or how it is made.

| File | What it does |
|---|---|
| `api/ExportOptions.cs` | The formats, their qualities and limits. `ExportSettings` remembers the last ones |
| `api/Mixer.cs` | One file of the whole script: `Mix` from a `Script`, or `Export` from a layout |
| `api/FinishedMix.cs` | The samples as the encoder gets them: mono or stereo, at the right loudness |
| `api/LoudnessTarget.cs`, `api/LoudnessPlan.cs` | A loudness to reach, and how |
| `api/AudioEncoder.cs` | Chooses the encoder. MP3, Ogg Vorbis and WAV are here |
| `api/FlacEncoder.cs` | FLAC |
| `api/AacEncoder.cs`, `api/MediaTransform.cs`, `api/Mp4Writer.cs` | M4B |
| `api/ChapterMixer.cs`, `api/TrackMixer.cs`, `api/ExportFolder.cs` | A file for each chapter, or for each character and sound |
| `api/BookMetadata.cs`, `api/FileTags.cs`, `api/ChapterMarks.cs` | The metadata, the tags and the chapter marks |
| `api/Subtitles.cs` | The SRT file. `SpeechTimer`, in [speech.md](speech.md), finds the times |
| `gui/ExportOptionsWindow`, `gui/TrackOptionsWindow`, `gui/ExportWindow.cs` | The dialogs |

| Format | Encoder | Systems | Chapter marks | Tags and cover |
|---|---|---|---|---|
| MP3 | LAME, through NAudio.Lame | Windows | ID3 tag | the same ID3 tag |
| M4B | Windows' own AAC | Windows | text track, and Nero's list | boxes from `Mp4Writer.MakeTags` |
| Ogg Vorbis | OggVorbisEncoder | all | comments | comments |
| FLAC | our own | all | comments | comments, and a block for the cover |
| WAV | our own | all | none | none |

Everything is written with `Mixer.WriteFile` or `ExportFolder`, so that a file that is there already is only replaced once the new one is finished.

## Encoders

- `AudioEncoder` writes an MP3, an M4B, an Ogg Vorbis file, a FLAC or a WAV, as `ExportOptions` says. Only `Mp3Encoder` and `AacEncoder` need Windows, as the NAudio.Lame package only comes with LAME for Windows, and the AAC encoder is part of Windows, so `ExportOptions.Formats` leaves MP3 and M4B out on other systems. Keep everything else about exporting working on any system. `OggEncoder` works around faults in the OggVorbisEncoder package, which it describes, and some of them make bad audio without any error. So before changing its version, its channels or its qualities, check what it makes by decoding it, as `ExportTests` does. `FlacEncoder` is our own, so that FLAC needs no package. `tests/FlacReader.cs` decodes what it makes, and is written from the standard and not from the encoder, so don't make them share code. After a change to the encoder, check a file with `ffmpeg` too, if it is there.
- An M4B is made in three parts. `MediaTransform` runs a codec of Windows, through COM and without a package, and is the only thing in `api` with unsafe code. `AacEncoder` gives it the samples, after a frame of silence, because the first frame can't be decoded well. `Mp4Writer` puts the frames in the file and knows nothing about the encoder, so another system could have its own. It writes the index before the audio, at the size that it will have, and fills it in at the end, so nothing in it may change size once the frames are there. The chapters are in it twice, as a text track for Apple's players and as Nero's list, which can only have 255. `ExportOptions.ChapterFormats` leaves M4B out for a file for each chapter. `tests/Mp4Reader.cs` reads the files, and is written from the standard and not from `Mp4Writer`, so don't make them share code. The GitHub build installs Media Foundation, as Windows Server doesn't have it.

## Loudness

- A `LoudnessTarget` is a level to bring an export to, and is an option of the export, never of the script. `LoudnessAnalysis.FindPlan` goes through the mix a few times and returns a `LoudnessPlan`: one gain, a ceiling for the limiter, and how loud the script and each chapter will be. `FinishedMix` applies it, both for measuring and for `Mixer.Encode`, so what is measured is what is encoded. It gives the same samples wherever it starts, which the files of the chapters and measuring in parts side by side both need. None of this knows about the kinds of file: `ExportOptions.PeakMargin` says how much higher the peaks of each can be once it is decoded. So a new format only needs its own margin there, found by decoding it, as `LoudnessTargetTests` does. All the chapters get the same gain, or their files wouldn't join. With no target, the output must stay exactly as it is.
- `LoudnessMeter` counts one channel twice, so a mono file that it finds to be at -16 LUFS is at about -19 for ffmpeg's `ebur128`. RMS has no such difference.

## Chapters, tags and tracks

- `MixLayout.Chapters` is where each chapter is in the mix, for both kinds of export. `ChapterMarks` makes the marks, as an ID3 tag for an MP3 and as comments for an Ogg Vorbis file and a FLAC, `Mp4Writer` makes those of an M4B, and `AudioEncoder.Create` puts them in. `ChapterMixer` makes a file for each chapter, which together have to be exactly the whole mix. `ExportFolder` is what it and `TrackMixer` share: the names of files, and replacing them only when all are finished. After a change to the marks, check a file of each format with `ffprobe -show_chapters` too, if it is there.
- The `Metadata` section says who wrote the script, its cover and the like. It is a `MetadataEntry` for each line in a `ScriptDocument`, and `Script.Metadata`, a `BookMetadata`, once it is read. It is only for the tags of exported files, so it must never change the audio or what TaskAGI is sent, and `ScriptDocumentFile.WriteSome` leaves it out. `BookMetadata.DescribeMistake` is the only thing that decides what is wrong with a field, so that `ScriptParser` and `ScriptDocumentChecker` agree. `FileTags` is what one file is tagged with: an MP3 has it in the same ID3 tag as its chapter marks, as a file has only one, an Ogg Vorbis file in its comments, with the cover as `METADATA_BLOCK_PICTURE`, a FLAC in its comments and a block for the picture, and an M4B in the boxes that `Mp4Writer.MakeTags` makes. A WAV has none. NVorbis leaves out the `=` at the end of a comment, so `TagsTests` pads the cover's. With tags, `ChapterMixer` makes the folder an audiobook: each file is a numbered track of the script's title, and the cover and an `.m3u8` playlist go beside them. After a change to the tags, check a file of each format with `ffprobe -show_format -show_streams` too, if it is there.
- `TrackMixer` makes a file for each character and sound, for File > Multi-Track Export. A loudness target doesn't apply to them. It mixes `MixLayout.Tracks`, each by itself, and then either does to them what `MixRenderer` says that its limiters did, so that they add up to the mix, or gives them the highest volume of the script that needs no limiting. So a new kind of processing of the mix has to be something that can be done to each track, or they won't add up any more. `TrackMixerTests` checks that they do.

## Subtitles

- `Subtitles` makes the SRT file beside an export, and `SpeechTimer` finds when each word is spoken, for it. They use only the audio in `MixLayout.Speech` and the words, so they work on any system, never ask TaskAGI for anything and never change the audio. The words are `Dialog.Written` if there is one, as `Dialog.Text` then has pronunciations in it. `SpeechTimer` matches the pauses to the text, and its costs were tried out on real speech, against the times that a speech recognizer found. The tests can't show that a change to one makes real subtitles better or worse, so compare them on a long script whose speech is kept. The subtitles never overlap, as many players can't show that.
