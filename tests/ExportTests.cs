// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the kinds of file that the audio can be exported as: that each has the whole mix, at
// the right time and as loud as it should be.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NVorbis;
using Xunit;

public sealed class ExportTests: IDisposable {
    const int Tone = 1000;

    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Lays out a script that plays "wav", and then pauses for "pause" seconds. It needs a dialog
    // too, which has no speech, so that it takes no time.
    MixLayout LayOut(byte[] wav, double pause = 0.1) {
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), wav);
        string text = "Title\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\nScript\n{bell}\n\n" +
                      FormattableString.Invariant($"{{pause {pause}}}\n\nMara: Hi.");
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
    }

    static byte[] Encode(MixLayout layout, ExportOptions options) {
        using var output = new MemoryStream();
        Mixer.Encode(layout, options, output);
        return output.ToArray();
    }

    static (float[] Samples, int Channels) Decode(byte[] file, AudioFormat format) {
        return format switch {
            AudioFormat.Mp3  => Tones.Decode(file),
            AudioFormat.M4b  => Tones.DecodeM4b(file),
            AudioFormat.Ogg  => Tones.DecodeOgg(file),
            AudioFormat.Flac => Tones.DecodeFlac(file),
            _                => Tones.DecodeWav(file),
        };
    }

    // Those that lose nothing have no qualities.
    public static IEnumerable<object[]> AllOptions =>
        from format in ExportOptions.Formats
        from channels in new[] { 1, 2 }
        from mono in new[] { false, true }
        from quality in Enum.GetValues<AudioQuality>()
        where format is AudioFormat.Mp3 or AudioFormat.M4b or AudioFormat.Ogg ||
              quality == AudioQuality.Standard
        select new object[] { format, channels, mono, quality };

    [Theory]
    [MemberData(nameof(AllOptions))]
    public void EveryKindOfFileHasTheWholeMix(AudioFormat format, int channels, bool mono,
                                              AudioQuality quality) {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, rate: 48000, channels: channels));
        var options = new ExportOptions(format, mono, quality);
        (float[] samples, int made) = Decode(Encode(layout, options), format);
        // An Ogg Vorbis file always has two: see OggEncoder.
        Assert.Equal(format == AudioFormat.Ogg ? 2 : mono ? 1 : channels, made);
        Assert.Equal(1.1, Tones.Length(samples), 0.06);
        if(format != AudioFormat.Mp3) Assert.Equal(52800, samples.Length);
        foreach(double time in new[] { 0.05, 0.5, 0.95 }) {
            Assert.Equal(0.25, Tones.Level(samples, Tone, time), 0.02);
        }
        Assert.Equal(0, Tones.Level(samples, Tone, 1.06), 0.02);
    }

    // At some qualities, the encoder gets some tones wrong.
    [Theory]
    [InlineData(200)]
    [InlineData(1500)]
    [InlineData(3000)]
    [InlineData(5000)]
    [InlineData(8000)]
    public void AnOggFileHasEveryPitch(int pitch) {
        foreach(double level in new[] { 0.05, 0.25, 0.8 }) {
            MixLayout layout = LayOut(Tones.Wav(pitch, 1, level, 48000));
            float[] wav = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav))).Samples;
            foreach(AudioQuality quality in Enum.GetValues<AudioQuality>()) {
                var options = new ExportOptions(AudioFormat.Ogg, false, quality);
                float[] ogg = Tones.DecodeOgg(Encode(layout, options)).Samples;
                double wrong = Enumerable.Range(4800, 38400).Average(
                    i => Math.Pow(ogg[i] - wav[i], 2));
                // The error is at least 20 decibels below the tone.
                Assert.InRange(wrong, 0, level * level / 2 / 100);
            }
        }
    }

    // Players leave out the start of an Ogg Vorbis file, so the encoder has to make up for it.
    [Fact]
    public void AnOggFileStartsAtTheStart() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, time => time is > 0.2 and < 0.3 ? 0.5 : 0,
                                            48000));
        float[] ogg = Tones.DecodeOgg(Encode(layout, new(AudioFormat.Ogg))).Samples;
        float[] wav = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav))).Samples;
        double Difference(int shift) {
            return Enumerable.Range(9000, 6000).Sum(i => Math.Abs(wav[i] - ogg[i + shift]));
        }
        Assert.Equal(0, Enumerable.Range(-20, 41).MinBy(Difference));
    }

    // Encodes "samples" in pieces of "size" samples, which have to come back as they were.
    static byte[] CheckFlac(short[] samples, int channels, int size = 480) {
        using var output = new MemoryStream();
        output.WriteByte(7); // what is there already stays
        using(var encoder = AudioEncoder.Create(output, new(AudioFormat.Flac), channels,
                                                samples.Length / channels, default)) {
            // Half more keeps the rounding from going down to the next sample.
            float[] added = samples.Select(
                s => (s + (s > 0 ? 0.5f : s < 0 ? -0.5f : 0)) / short.MaxValue).ToArray();
            for(int i = 0; i < added.Length; i += size) {
                encoder.Write(added.AsSpan(i, Math.Min(size, added.Length - i)));
            }
            encoder.Finish();
        }
        byte[] file = output.ToArray();
        Assert.Equal(7, file[0]);
        (short[] decoded, int made) = FlacReader.Read(file[1..]);
        Assert.Equal(channels, made);
        Assert.Equal(samples, decoded);
        return file;
    }

    // Each kind of audio makes the encoder store it in another way. The lengths go from nothing to
    // frames that can't be divided up, and past the 128 frames whose numbers fit in one byte.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFlacFileLosesNothing(int channels) {
        var random = new Random(1);
        Func<int, int, double>[] kinds = [
            (i, c) => 0,                                                        // silence
            (i, c) => c == 0 ? short.MaxValue : -short.MaxValue,                // constant
            (i, c) => random.Next(-32767, 32768),                               // noise
            (i, c) => i % 2 == 0 ? short.MaxValue : -short.MaxValue,            // the steepest
            (i, c) => 20000 * Math.Sin(i * 0.01) + c * 30,                      // almost the same
            (i, c) => c == 0 ? 20000 * Math.Sin(i * 0.1) : 0,                   // one side
            (i, c) => c == 1 ? 20000 * Math.Sin(i * 0.1) : 3,                   // the other
            (i, c) => i % 5000 < 4000 ? 0 : random.Next(-900, 900),             // bursts
            (i, c) => i % 4096 == 4095 ? short.MaxValue : 0,                    // a click
        ];
        foreach(Func<int, int, double> kind in kinds) {
            foreach(int length in new[] { 0, 1, 2, 3, 4, 5, 17, 4095, 4096, 4097, 12288 }) {
                CheckFlac(Enumerable.Range(0, length * channels)
                    .Select(i => (short)kind(i / channels, i % channels)).ToArray(), channels);
            }
        }
        CheckFlac(Enumerable.Range(0, 4096 * 130 * channels)
            .Select(i => (short)(9000 * Math.Sin(i * 0.02))).ToArray(), channels, 4801);
    }

    [Fact]
    public void SilenceInAFlacTakesAlmostNoRoom() {
        byte[] file = CheckFlac(new short[48000 * 60], 1);
        Assert.InRange(file.Length, 1, 10000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AFlacIsTheSameAsAWav(int channels) {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1.234, rate: 48000, channels: channels));
        byte[] wav = Encode(layout, new(AudioFormat.Wav));
        byte[] flac = Encode(layout, new(AudioFormat.Flac));
        (float[] samples, int made) = Tones.DecodeFlac(flac);
        Assert.Equal(channels, made);
        Assert.Equal(Tones.DecodeWav(wav).Samples, samples);
        Assert.InRange(flac.Length, 1, wav.Length * 0.8);
    }

    // What is only on one side is half as loud in mono.
    [Fact]
    public void MonoIsTheAverageOfBothSides() {
        using var stereo = new MemoryStream();
        using(var writer = new WaveFileWriter(stereo, new WaveFormat(48000, 16, 2))) {
            for(int i = 0; i < 48000; i++) {
                writer.WriteSample((float)(0.25 * Math.Sin(2 * Math.PI * Tone * i / 48000)));
                writer.WriteSample(0);
            }
        }
        MixLayout layout = LayOut(stereo.ToArray());
        float[] mono = Tones.DecodeWav(Encode(layout, new(AudioFormat.Wav, true))).Samples;
        Assert.Equal(0.125, Tones.Level(mono, Tone, 0.5), 0.005);
    }

    // The encoder shares its tables, so files that are made at once or stopped could spoil others.
    [Fact]
    public async Task OggFilesDontAffectEachOther() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1));
        ExportOptions[] all = Enum.GetValues<AudioQuality>()
            .Select(quality => new ExportOptions(AudioFormat.Ogg, false, quality)).ToArray();
        byte[][] expected = all.Select(options => Encode(layout, options)).ToArray();
        using var cancellation = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => Mixer.Encode(
            layout, all[0], Stream.Null,
            part => {
                if(part > 0.5) cancellation.Cancel();
            }, cancellation.Token));
        byte[][] again = await Task.WhenAll(Enumerable.Range(0, 9).Select(
            i => Task.Run(() => Encode(layout, all[i % all.Length]))));
        for(int i = 0; i < again.Length; i++) Assert.Equal(expected[i % all.Length], again[i]);
    }

    [Fact]
    public void EstimatesTheSize() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1), pause: 60);
        // Those of the others depend on what there is to hear.
        foreach(AudioFormat format in new[] { AudioFormat.Mp3, AudioFormat.M4b,
                                              AudioFormat.Wav }) {
            foreach(AudioQuality quality in Enum.GetValues<AudioQuality>()) {
                var options = new ExportOptions(format, false, quality);
                double size = Encode(layout, options).Length;
                Assert.InRange(options.EstimateSize(layout) / size, 0.98, 1.02);
            }
        }
    }

    // The first and the last moments are as they were, however full the last frame is.
    [Theory]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(100_000)]
    [InlineData(48 * 1024 * 3 - 1024)]
    [InlineData(48 * 1024 * 3)]
    public void AnM4bStartsAndEndsWithTheMix(int length) {
        if(!ExportOptions.Formats.Contains(AudioFormat.M4b)) return;
        foreach(int channels in new[] { 1, 2 }) {
            float[] samples = Enumerable.Range(0, length * channels).Select(
                i => 0.5f * (float)Math.Cos(2 * Math.PI * 300 * (i / channels) / 48000)).ToArray();
            using var output = new MemoryStream();
            using(var encoder = AudioEncoder.Create(output, new(AudioFormat.M4b), channels, length,
                                                    default)) {
                foreach(float[] part in samples.Chunk(960)) encoder.Write(part);
                encoder.Finish();
            }
            float[] made = Mp4Reader.Read(output.ToArray()).Samples;
            Assert.Equal(samples.Length, made.Length);
            double error = samples.Zip(made).Max(pair => Math.Abs(pair.First - pair.Second));
            Assert.InRange(error, 0, 0.1);
        }
    }

    [Fact]
    public void RefusesAnM4bThatIsTooLong() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1), pause: 25 * 3600);
        var ex = Assert.Throws<InvalidDataException>(() => Mixer.Encode(
            layout, new(AudioFormat.M4b), new MemoryStream()));
        Assert.Contains("too long", ex.Message);
    }

    // It is for all of them in one file.
    [Fact]
    public void AChapterCantBeAnM4b() {
        string target = Path.Combine(folder, "a-Chapters");
        Assert.Throws<InvalidDataException>(() => ChapterMixer.WriteFiles(
            LayOutChapters(Story), new(AudioFormat.M4b), target));
        Assert.False(Directory.Exists(target));
    }

    // Seven hours in stereo are more than 4 GB.
    [Fact]
    public void RefusesAWavThatIsTooLong() {
        MixLayout layout = LayOut(Tones.Wav(Tone, 1, channels: 2), pause: 7 * 3600);
        var ex = Assert.Throws<InvalidDataException>(() => Mixer.Encode(
            layout, new(AudioFormat.Wav), Stream.Null));
        Assert.Contains("too long", ex.Message);
    }

    [Fact]
    public void OnlyMp3AndM4bNeedWindows() {
        Assert.Equal([AudioFormat.Mp3, AudioFormat.M4b, AudioFormat.Ogg, AudioFormat.Flac,
                      AudioFormat.Wav],
                     ExportOptions.FormatsFor(isWindows: true));
        Assert.Equal([AudioFormat.Ogg, AudioFormat.Flac, AudioFormat.Wav],
                     ExportOptions.FormatsFor(isWindows: false));
    }

    [Fact]
    public void RemembersTheLastChoice() {
        var settings = new ExportSettings(Path.Combine(folder, "settings"));
        Assert.Equal(ExportOptions.Default, settings.Read());
        var options = new ExportOptions(AudioFormat.Ogg, true, AudioQuality.High,
                                        ChapterMarks: false) {
            Subtitles = true, SpeakerNames = true, Unnamed = "Old Tom",
        };
        settings.Write(options);
        Assert.Equal(options, settings.Read());

        // Whatever makes no sense is left as the default.
        File.WriteAllText(Path.Combine(folder, "settings", "export.txt"),
                          "Format=7\nMono=perhaps\nQuality=Smaller\nChapterMarks=2\nnonsense\n");
        Assert.Equal(ExportOptions.Default with { Quality = AudioQuality.Smaller },
                     settings.Read());
    }

    [Fact]
    public void AFailureLeavesTheOldFile() {
        string path = Path.Combine(folder, "a.wav");
        File.WriteAllText(path, "before");
        Assert.Throws<IOException>(() => Mixer.WriteFile(path, output => {
            output.WriteByte(1);
            throw new IOException("The disk is full.");
        }));
        Assert.Equal("before", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(folder));
    }

    // Lays out "blocks", in which each {bell} is a second of a tone.
    MixLayout LayOutChapters(params string[] blocks) {
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), Tones.Wav(Tone, 1, rate: 48000));
        string text = "Title\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\nScript\n" +
                      string.Join("\n\n", blocks) + "\n\nMara: Hi.";
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
    }

    static readonly string[] Story = [
        "{bell}", "## The Storm: 1", "{pause 0.25}", "### A section", "{bell; under}", "{pause 0.5}",
        "## Nobody is here", "## Zoé’s 雨", "{bell}", "{pause 0.1234}",
    ];

    [Fact]
    public void FindsWhereChaptersAre() {
        Assert.Equal([
            new MixChapter(0, "Opening", 0, 48000),
            new MixChapter(1, "The Storm: 1", 48000, 84000),
            new MixChapter(2, "Zoé’s 雨", 84000, 84000 + 48000 + 5923),
        ], LayOutChapters(Story).Chapters);
        Assert.Empty(LayOutChapters("{bell}", "### Only a section", "{bell}").Chapters);
        // Nothing can be heard in these.
        Assert.Empty(LayOutChapters("## One", "## Two").Chapters);
        Assert.Empty(LayOutChapters("{bell}", "## One").Chapters);
        Assert.Equal(new MixChapter(1, "One", 0, 48000),
                     Assert.Single(LayOutChapters("## One", "{bell}").Chapters));
    }

    // Returns the times and the titles of the marks in "file".
    static List<(string Time, string Title)> ReadMarks(byte[] file, AudioFormat format) {
        if(format == AudioFormat.Mp3) return ReadId3(file);
        if(format == AudioFormat.M4b) {
            return Mp4Reader.ReadChapters(file).Select(mark => (
                TimeSpan.FromSeconds(mark.Start / 48000.0).ToString(@"hh\:mm\:ss\.fff"),
                mark.Title)).ToList();
        }
        IReadOnlyList<string> comments;
        if(format == AudioFormat.Flac) {
            comments = FlacReader.ReadComments(file);
        } else {
            using var reader = new VorbisReader(new MemoryStream(file));
            comments = reader.Tags.All.SelectMany(
                tag => tag.Value.Select(value => $"{tag.Key}={value}")).ToList();
        }
        Dictionary<string, string> values = comments.Select(comment => comment.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.Equal(0, values.Count % 2);
        return Enumerable.Range(1, values.Count / 2)
            .Select(i => (values[$"CHAPTER{i:000}"], values[$"CHAPTER{i:000}NAME"])).ToList();
    }

    // Reads the chapters in the ID3 tag of "file", and checks that they follow on from each other
    // and are in its table of contents.
    static List<(string Time, string Title)> ReadId3(byte[] file) {
        var marks = new List<(string, string)>();
        if(!file.AsSpan().StartsWith("ID3"u8)) return marks;
        static uint Number(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32BigEndian(bytes);
        Assert.Equal([3, 0, 0], file[3..6]);
        Assert.All(file[6..10], part => Assert.InRange(part, 0, 127));
        int size = file[6] << 21 | file[7] << 14 | file[8] << 7 | file[9];
        // The audio is straight after it.
        Assert.Equal((0xFF, 0xE0), (file[10 + size], file[11 + size] & 0xE0));
        List<string> listed = null;
        uint last = 0;
        for(int place = 10; place < 10 + size;) {
            string name = Encoding.ASCII.GetString(file, place, 4);
            int length = (int)Number(file.AsSpan(place + 4));
            Assert.Equal([0, 0], file[(place + 8)..(place + 10)]);
            byte[] frame = file[(place + 10)..(place + 10 + length)];
            place += 10 + length;
            int end = Array.IndexOf<byte>(frame, 0);
            string id = Encoding.ASCII.GetString(frame, 0, end);
            byte[] rest = frame[(end + 1)..];
            if(name == "CTOC") {
                Assert.Equal(3, rest[0]);
                listed = Encoding.ASCII.GetString(rest, 2, rest.Length - 2).Split('\0')[..^1]
                                 .ToList();
                Assert.Equal(listed.Count, rest[1]);
                continue;
            }
            Assert.Equal("CHAP", name);
            Assert.Equal(listed[marks.Count], id);
            uint start = Number(rest);
            if(marks.Count > 0) Assert.Equal(last, start);
            last = Number(rest.AsSpan(4));
            Assert.Equal((uint.MaxValue, uint.MaxValue),
                         (Number(rest.AsSpan(8)), Number(rest.AsSpan(12))));
            Assert.Equal("TIT2", Encoding.ASCII.GetString(rest, 16, 4));
            Assert.Equal(rest.Length - 26, (int)Number(rest.AsSpan(20)));
            Assert.Equal([1, 0xFF, 0xFE], rest[26..29]);
            marks.Add((TimeSpan.FromMilliseconds(start).ToString(@"hh\:mm\:ss\.fff"),
                       Encoding.Unicode.GetString(rest[29..])));
        }
        Assert.Equal(listed.Count, marks.Count);
        return marks;
    }

    public static IEnumerable<object[]> AllFormats =>
        ExportOptions.Formats.Select(format => new object[] { format });

    [Theory]
    [MemberData(nameof(AllFormats))]
    public void ChapterMarksDontChangeTheAudio(AudioFormat format) {
        MixLayout layout = LayOutChapters(Story);
        byte[] plain = Encode(layout, new(format, ChapterMarks: false));
        byte[] marked = Encode(layout, new(format));
        Assert.Equal(format == AudioFormat.Wav, plain.SequenceEqual(marked));
        Assert.Equal(Decode(plain, format).Samples, Decode(marked, format).Samples);
        if(format == AudioFormat.Wav) return;
        Assert.Empty(ReadMarks(plain, format));
        Assert.Equal([("00:00:00.000", "Opening"), ("00:00:01.000", "The Storm: 1"),
                      ("00:00:01.750", "Zoé’s 雨")], ReadMarks(marked, format));

        // LAME changes the start of the audio at the end, which must not spoil the marks.
        if(format == AudioFormat.Mp3) Assert.Equal(plain, marked[^plain.Length..]);
    }

    // That is more than fits on a page of an Ogg file.
    [Theory]
    [MemberData(nameof(AllFormats))]
    public void AFileCanHaveManyMarks(AudioFormat format) {
        string title = new string('é', 300);
        MixLayout Make(int count) => LayOutChapters(Enumerable.Range(1, count).SelectMany(
            i => new[] { $"## {title} {i}", "{pause 0.01}" }).ToArray());
        MixLayout layout = Make(255);
        byte[] file = Encode(layout, new(format));
        if(format == AudioFormat.Wav) return;
        List<(string Time, string Title)> marks = ReadMarks(file, format);
        Assert.Equal(255, marks.Count);
        Assert.Equal(("00:00:02.540", $"{title} 255"), marks[^1]);
        Assert.Equal(2.55, Tones.Length(Decode(file, format).Samples), 0.06);

        if(format == AudioFormat.Mp3) {
            byte[] plain = Encode(layout, new(format, ChapterMarks: false));
            Assert.Equal(plain, file[^plain.Length..]);
        }

        if(format == AudioFormat.M4b) {
            // Nero's list has as much of a title as fits, and can't have any more chapters.
            List<(long Start, string Title)> list = Mp4Reader.ReadNeroChapters(file);
            Assert.Equal(255, list.Count);
            Assert.Equal((25_400_000, new string('é', 127)), list[^1]);
            file = Encode(Make(1000), new(format));
            Assert.Null(Mp4Reader.ReadNeroChapters(file));
            Assert.Equal(("00:00:09.990", $"{title} 1000"), ReadMarks(file, format)[^1]);
            return;
        }

        int most = format == AudioFormat.Mp3 ? 255 : 999;
        var ex = Assert.Throws<InvalidDataException>(() => Encode(Make(most + 1), new(format)));
        Assert.Contains($"only have marks for {most}", ex.Message);
        // The encoder for the next file isn't kept waiting.
        Encode(Make(1), new(format));
    }

    [Theory]
    [InlineData(AudioFormat.Wav, false)]
    [InlineData(AudioFormat.Flac, false)]
    [InlineData(AudioFormat.Wav, true)]
    public void TheFilesOfTheChaptersAreTheWholeMix(AudioFormat format, bool mono) {
        // The limiter is busy from before the second chapter until after its start.
        File.WriteAllBytes(Path.Combine(folder, "loud.wav"),
                           Tones.Wav(300, 1, 0.9, 48000, channels: 2));
        string text = "Title\nVoices\nMara: Nadia\nSounds\nloud: loud.wav\nbell: loud.wav\n" +
                      "Script\n" +
                      "{loud; loop; under}\n\n{pause 0.1}\n\n## One\n\n{pause 0.31234}\n\n" +
                      "{bell; under}\n\n{pause 0.4}\n\n## Two\n\n{pause 1}\n\nMara: Hi.";
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        var layout = new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
        var options = new ExportOptions(format, mono);
        string target = Path.Combine(folder, "a-Chapters");
        double done = 0;
        ChapterMixer.WriteFiles(layout, options, target, part => {
            Assert.InRange(part, done, 1);
            done = part;
        });
        Assert.Equal(1, done);
        string[] files = Directory.GetFiles(target).Order().ToArray();
        Assert.Equal(new[] { "00-Opening", "01-One", "02-Two" }.Select(n => n + options.Extension),
                     files.Select(Path.GetFileName));
        short[] Read(byte[] file) {
            if(format == AudioFormat.Flac) return FlacReader.Read(file).Samples;
            using var reader = new WaveFileReader(new MemoryStream(file));
            var bytes = new byte[reader.Length];
            reader.ReadExactly(bytes);
            return MemoryMarshal.Cast<byte, short>(bytes).ToArray();
        }
        Assert.Equal(Read(Encode(layout, options)),
                     files.SelectMany(file => Read(File.ReadAllBytes(file))));
    }

    [Fact]
    public void NamesTheFilesOfTheChapters() {
        MixLayout layout = LayOutChapters("## What? A/B", "{bell}", "## Zoé 雨", "{bell}",
                                          "## " + new string('x', 150), "{bell}");
        Assert.Equal(["01-What__A_B.ogg", "02-Zoé_雨.ogg", $"03-{new string('x', 100)}.ogg"],
                     ChapterMixer.FindFileNames(layout, new(AudioFormat.Ogg)));
        Assert.Equal("My_Play-Chapters", ChapterMixer.FindFolderName("My Play"));
        MixLayout many = LayOutChapters(Enumerable.Range(0, 100).SelectMany(
            i => new[] { "## A", "{pause 1}" }).ToArray());
        Assert.Equal("001-A.wav", ChapterMixer.FindFileNames(many, new(AudioFormat.Wav))[0]);
    }

    [Fact]
    public void AFailedChapterLeavesTheOldFiles() {
        string target = Path.Combine(folder, "a-Chapters");
        var options = new ExportOptions(AudioFormat.Wav);
        var ex = Assert.Throws<InvalidDataException>(
            () => ChapterMixer.WriteFiles(LayOutChapters("## One"), options, target));
        Assert.Contains("None of the chapters", ex.Message);
        Assert.False(Directory.Exists(target));

        Directory.CreateDirectory(target);
        string first = Path.Combine(target, "00-Opening.wav");
        File.WriteAllText(first, "before");
        using var cancellation = new CancellationTokenSource();
        Assert.ThrowsAny<OperationCanceledException>(() => ChapterMixer.WriteFiles(
            LayOutChapters(Story), options, target, part => {
                if(part > 0.8) cancellation.Cancel();
            }, cancellation.Token));
        Assert.Equal([first], Directory.GetFiles(target));
        Assert.Equal("before", File.ReadAllText(first));
    }
}
