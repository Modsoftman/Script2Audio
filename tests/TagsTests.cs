// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests for the tags of exported files, from the script's title and metadata, and for the folder
// of chapters as an audiobook.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NVorbis;
using Xunit;

public sealed class TagsTests: IDisposable {
    readonly string folder = Directory.CreateTempSubdirectory("script2audio-tests-").FullName;

    static readonly BookMetadata Metadata = new() {
        Author      = "Zoé Doe",
        Narrator    = "The Cast",
        Cover       = "art/cover.png",
        Year        = "2026-12-21",
        Genre       = "Audiobook",
        Description = "A storm; a knock.",
        Copyright   = "© 2026 Zoé Doe",
        Publisher   = "Modsoftman",
    };

    public void Dispose() {
        Directory.Delete(folder, recursive: true);
    }

    // Returns the start of a PNG that is "width" by "height", in colour with how opaque it is, and
    // then "padding" bytes, so that it can be as big as a test needs. Only the start is read.
    static byte[] Png(int width, int height, int padding = 0) {
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits in each channel
        header[9] = 6; // red, green, blue and how opaque it is
        return [0x89, .. "PNG\r\n"u8, 0x1A, (byte)'\n', 0, 0, 0, 13, .. "IHDR"u8, .. header,
                .. new byte[4 + padding]];
    }

    // Returns the start of a JPEG that is "width" by "height", with three channels, after another
    // part, as most have.
    static byte[] Jpeg(int width, int height) {
        return [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC0, 0, 17, 8,
                (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3,
                .. new byte[9]];
    }

    // Writes the cover that Metadata names, and returns its bytes.
    byte[] WriteCover(int padding = 0) {
        byte[] cover = Png(600, 400, padding);
        Directory.CreateDirectory(Path.Combine(folder, "art"));
        File.WriteAllBytes(Path.Combine(folder, "art", "cover.png"), cover);
        return cover;
    }

    MixLayout LayOut() {
        File.WriteAllBytes(Path.Combine(folder, "bell.wav"), Tones.Wav(1000, 0.5, rate: 48000));
        string text = "Zoé’s Storm\nVoices\nMara: Nadia\nSounds\nbell: bell.wav\nScript\n" +
                      "{bell}\n\n## The Storm\n\n{bell}\n\n## Dawn\n\n{pause 0.5}\n\nMara: Hi.";
        CheckResult check = ScriptParser.Parse(Encoding.UTF8.GetBytes(text), folder);
        Assert.True(check.Script is not null, string.Join("\n", check.Problems));
        return new MixLayout(check.Script, block => block is Cue cue
            ? ClipAudio.LoadSound(Mixer.ReadSample(cue, folder)) : null);
    }

    static byte[] Encode(MixLayout layout, ExportOptions options, FileTags tags = null) {
        using var output = new MemoryStream();
        Mixer.Encode(layout, options, output, tags: tags);
        return output.ToArray();
    }

    static float[] Decode(byte[] file, AudioFormat format) {
        (float[] samples, _) = format switch {
            AudioFormat.Mp3  => Tones.Decode(file),
            AudioFormat.M4b  => Tones.DecodeM4b(file),
            AudioFormat.Ogg  => Tones.DecodeOgg(file),
            AudioFormat.Flac => Tones.DecodeFlac(file),
            _                => Tones.DecodeWav(file),
        };
        return samples;
    }

    // Returns the comments of an Ogg Vorbis file or a FLAC, by name.
    static Dictionary<string, string> ReadComments(byte[] file, AudioFormat format) {
        IEnumerable<string> comments;
        if(format == AudioFormat.Flac) {
            comments = FlacReader.ReadComments(file);
        } else {
            using var reader = new VorbisReader(new MemoryStream(file));
            comments = reader.Tags.All.SelectMany(
                tag => tag.Value.Select(value => $"{tag.Key}={value}")).ToList();
        }
        return comments.Select(comment => comment.Split('=', 2))
                       .ToDictionary(pair => pair[0].ToUpperInvariant(), pair => pair[1]);
    }

    // Checks that "block" is that of a FLAC's picture, as the format says, of "cover", which is a
    // PNG that is 600 by 400.
    static void AssertPicture(byte[] cover, byte[] block) {
        int place = 0;
        int Number() {
            place += 4;
            return BinaryPrimitives.ReadInt32BigEndian(block.AsSpan(place - 4));
        }
        Assert.Equal(3, Number()); // the front cover
        int length = Number();
        Assert.Equal("image/png", Encoding.ASCII.GetString(block, place, length));
        place += length;
        Assert.Equal(0, Number()); // no description
        Assert.Equal((600, 400, 32, 0), (Number(), Number(), Number(), Number()));
        Assert.Equal(cover.Length, Number());
        Assert.Equal(cover, block[place..]);
    }

    public static IEnumerable<object[]> AllFormats =>
        ExportOptions.Formats.Select(format => new object[] { format });

    // The cover is more than fits on many pages of an Ogg file.
    [Theory]
    [MemberData(nameof(AllFormats))]
    public void FilesAreTaggedWithoutChangingTheAudio(AudioFormat format) {
        byte[] cover = WriteCover(padding: 200_000);
        MixLayout layout = LayOut();
        FileTags tags = FileTags.Create("Zoé’s Storm", Metadata, folder);
        var options = new ExportOptions(format);
        byte[] plain = Encode(layout, options), tagged = Encode(layout, options, tags);
        Assert.Equal(Decode(plain, format), Decode(tagged, format));
        if(format == AudioFormat.Wav) {
            Assert.Equal(plain, tagged);
            return;
        }

        if(format == AudioFormat.Mp3) {
            (List<(string Name, byte[] Content)> frames, int length) = Id3Reader.Read(tagged);
            Assert.Equal("Zoé’s Storm", Id3Reader.Text(frames, "TIT2"));
            Assert.Equal("Zoé’s Storm", Id3Reader.Text(frames, "TALB"));
            Assert.Equal("Zoé Doe", Id3Reader.Text(frames, "TPE1"));
            Assert.Equal("Zoé Doe", Id3Reader.Text(frames, "TPE2"));
            Assert.Equal("The Cast", Id3Reader.Text(frames, "TCOM"));
            Assert.Equal("2026", Id3Reader.Text(frames, "TYER"));
            Assert.Equal("2112", Id3Reader.Text(frames, "TDAT"));
            Assert.Equal("Audiobook", Id3Reader.Text(frames, "TCON"));
            Assert.Equal("© 2026 Zoé Doe", Id3Reader.Text(frames, "TCOP"));
            Assert.Equal("Modsoftman", Id3Reader.Text(frames, "TPUB"));
            Assert.DoesNotContain(frames, frame => frame.Name == "TRCK");

            byte[] narrator = Id3Reader.Content(frames, "TXXX");
            Assert.Equal("NARRATOR", Id3Reader.ReadString(narrator[0], narrator[1..], out int at));
            Assert.Equal("The Cast",
                         Id3Reader.ReadString(narrator[0], narrator[(1 + at)..], out _));
            byte[] comment = Id3Reader.Content(frames, "COMM");
            Assert.Equal("eng", Encoding.ASCII.GetString(comment, 1, 3));
            Assert.Equal("", Id3Reader.ReadString(comment[0], comment[4..], out at));
            Assert.Equal("A storm; a knock.",
                         Id3Reader.ReadString(comment[0], comment[(4 + at)..], out _));
            byte[] picture = Id3Reader.Content(frames, "APIC");
            Assert.Equal("image/png", Id3Reader.ReadString(0, picture[1..], out at));
            Assert.Equal(3, picture[1 + at]); // the front cover
            Assert.Equal("", Id3Reader.ReadString(picture[0], picture[(2 + at)..], out int rest));
            Assert.Equal(cover, picture[(2 + at + rest)..]);

            // The chapters are in the same tag, and the audio is straight after it.
            Assert.Equal(3, frames.Count(frame => frame.Name == "CHAP"));
            Assert.Equal(plain[^(plain.Length - Id3Reader.Read(plain).Length)..],
                         tagged[length..]);
            return;
        }

        if(format == AudioFormat.M4b) {
            Dictionary<string, (uint Type, byte[] Value)> found = Mp4Reader.ReadTags(tagged);
            string Text(string name) {
                Assert.Equal(1u, found[name].Type); // UTF-8
                return Encoding.UTF8.GetString(found[name].Value);
            }
            Assert.Equal("Zoé’s Storm", Text("©nam"));
            Assert.Equal("Zoé’s Storm", Text("©alb"));
            Assert.Equal("Zoé Doe", Text("©ART"));
            Assert.Equal("Zoé Doe", Text("aART"));
            Assert.Equal("The Cast", Text("©wrt"));
            Assert.Equal("The Cast", Text("©nrt"));
            Assert.Equal("2026-12-21", Text("©day"));
            Assert.Equal("Audiobook", Text("©gen"));
            Assert.Equal("A storm; a knock.", Text("desc"));
            Assert.Equal("© 2026 Zoé Doe", Text("cprt"));
            Assert.Equal("Modsoftman", Text("©pub"));
            Assert.Equal(14u, found["covr"].Type); // a PNG
            Assert.Equal(cover, found["covr"].Value);
            Assert.Equal([2], found["stik"].Value); // an audiobook
            Assert.Equal(3, Mp4Reader.ReadChapters(tagged).Count);
            return;
        }

        Dictionary<string, string> comments = ReadComments(tagged, format);
        Assert.Equal("Zoé’s Storm", comments["TITLE"]);
        Assert.Equal("Zoé’s Storm", comments["ALBUM"]);
        Assert.Equal("Zoé Doe", comments["ARTIST"]);
        Assert.Equal("Zoé Doe", comments["ALBUMARTIST"]);
        Assert.Equal("The Cast", comments["PERFORMER"]);
        Assert.Equal("2026-12-21", comments["DATE"]);
        Assert.Equal("Audiobook", comments["GENRE"]);
        Assert.Equal("A storm; a knock.", comments["DESCRIPTION"]);
        Assert.Equal("© 2026 Zoé Doe", comments["COPYRIGHT"]);
        Assert.Equal("Modsoftman", comments["ORGANIZATION"]);
        Assert.Equal("Opening", comments["CHAPTER001NAME"]);
        Assert.False(comments.ContainsKey("TRACKNUMBER"));
        if(format == AudioFormat.Flac) {
            // A FLAC has a block of its own for the picture.
            Assert.False(comments.ContainsKey("METADATA_BLOCK_PICTURE"));
            AssertPicture(cover, FlacReader.ReadPicture(tagged));
        } else {
            // NVorbis leaves out the equals signs at the end of a value, which base64 can have.
            string value = comments["METADATA_BLOCK_PICTURE"];
            value = value.PadRight((value.Length + 3) / 4 * 4, '=');
            AssertPicture(cover, Convert.FromBase64String(value));
        }
    }

    [Theory]
    [MemberData(nameof(AllFormats))]
    public void OnlyWhatIsGivenIsTagged(AudioFormat format) {
        byte[] file = Encode(LayOut(), new ExportOptions(format, ChapterMarks: false),
                             FileTags.Create("Title", null, folder));
        if(format == AudioFormat.Mp3) {
            Assert.Equal(["TIT2", "TALB"], Id3Reader.Read(file).Frames.Select(frame => frame.Name));
        } else if(format == AudioFormat.M4b) {
            Assert.Equal(["©nam", "©alb", "stik"], Mp4Reader.ReadTags(file).Keys);
        } else if(format == AudioFormat.Flac) {
            Assert.Equal(["TITLE=Title", "ALBUM=Title"], FlacReader.ReadComments(file));
            Assert.Null(FlacReader.ReadPicture(file));
        } else if(format == AudioFormat.Ogg) {
            Assert.Equal(["TITLE", "ALBUM"], ReadComments(file, format).Keys);
        }
    }

    [Fact]
    public void AFolderOfChaptersIsAnAudiobook() {
        byte[] cover = WriteCover();
        MixLayout layout = LayOut();
        var options = new ExportOptions(AudioFormat.Flac);
        FileTags tags = FileTags.Create("Zoé’s Storm", Metadata, folder);
        string[] names = ["00-Opening.flac", "01-The_Storm.flac", "02-Dawn.flac", "cover.png",
                          "Zoé’s_Storm.m3u8"];
        Assert.Equal(names, ChapterMixer.FindFileNames(layout, options, tags));
        string target = Path.Combine(folder, "a-Chapters");
        ChapterMixer.WriteFiles(layout, options, target, tags: tags);
        Assert.Equal(names.Order(), Directory.GetFiles(target).Select(Path.GetFileName).Order());

        string[] titles = ["Opening", "The Storm", "Dawn"];
        for(int i = 0; i < 3; i++) {
            byte[] file = File.ReadAllBytes(Path.Combine(target, names[i]));
            Dictionary<string, string> comments = ReadComments(file, AudioFormat.Flac);
            Assert.Equal((titles[i], "Zoé’s Storm", $"{i + 1}", "3"),
                         (comments["TITLE"], comments["ALBUM"], comments["TRACKNUMBER"],
                          comments["TRACKTOTAL"]));
            Assert.Equal("Zoé Doe", comments["ARTIST"]);
            Assert.DoesNotContain("CHAPTER001", comments.Keys);
            AssertPicture(cover, FlacReader.ReadPicture(file));
        }
        Assert.Equal(cover, File.ReadAllBytes(Path.Combine(target, "cover.png")));
        Assert.Equal("#EXTM3U\n#EXTINF:1,Opening\n00-Opening.flac\n" +
                     "#EXTINF:1,The Storm\n01-The_Storm.flac\n#EXTINF:1,Dawn\n02-Dawn.flac\n",
                     File.ReadAllText(Path.Combine(target, names[^1])));
    }

    [Fact]
    public void AnMp3OfAChapterIsATrack() {
        MixLayout layout = LayOut();
        string target = Path.Combine(folder, "a-Chapters");
        if(!ExportOptions.Formats.Contains(AudioFormat.Mp3)) return;
        ChapterMixer.WriteFiles(layout, new ExportOptions(AudioFormat.Mp3), target,
                                tags: FileTags.Create("Title", null, folder));
        byte[] file = File.ReadAllBytes(Path.Combine(target, "01-The_Storm.mp3"));
        List<(string Name, byte[] Content)> frames = Id3Reader.Read(file).Frames;
        Assert.Equal(("The Storm", "2/3"),
                     (Id3Reader.Text(frames, "TIT2"), Id3Reader.Text(frames, "TRCK")));
        Assert.DoesNotContain(frames, frame => frame.Name == "CHAP");
        // Without a cover, there is only the playlist beside them.
        Assert.Equal(["00-Opening.mp3", "01-The_Storm.mp3", "02-Dawn.mp3", "Title.m3u8"],
                     Directory.GetFiles(target).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void MeasuresPictures() {
        Assert.Equal((600, 400, 32), FileTags.MeasurePicture(Png(600, 400)));
        Assert.Equal((1400, 1000, 24), FileTags.MeasurePicture(Jpeg(1400, 1000)));
        // A JPEG whose size can't be found.
        Assert.Equal((0, 0, 0), FileTags.MeasurePicture([0xFF, 0xD8, 0xFF, 0xE0, 0, 2]));
    }

    [Fact]
    public void FindsWhatIsWrongWithACover() {
        string Mistake(string path) => BookMetadata.DescribeMistake("cover", path, folder);
        WriteCover();
        Assert.Null(Mistake("art/cover.png"));
        File.WriteAllBytes(Path.Combine(folder, "photo.jpg"), Jpeg(10, 10));
        Assert.Null(Mistake("photo.jpg"));
        Assert.Contains("isn't there", Mistake("missing.jpg"));
        File.WriteAllText(Path.Combine(folder, "text.jpg"), "not a picture");
        Assert.Contains("JPEG or a PNG", Mistake("text.jpg"));
        File.WriteAllBytes(Path.Combine(folder, "big.png"),
                           Png(1, 1, (int)BookMetadata.MostCoverBytes));
        Assert.Contains("bigger than", Mistake("big.png"));
        // Without the script's folder, only a full path is looked at.
        Assert.Null(BookMetadata.DescribeMistake("Cover", "missing.jpg", null));
        Assert.NotNull(BookMetadata.DescribeMistake("Cover", Path.Combine(folder, "missing.jpg"),
                                                   null));
    }
}
