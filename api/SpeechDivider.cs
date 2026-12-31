// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Divides the speech of a dialog when the dialog is divided, so that its parts don't have to be
// generated and paid for again. SpeechTimer finds which pause in the speech is at the division. The
// MP3 is cut there between two of its frames, without encoding it again, so the parts sound just
// like the whole when they are played one after another.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.Wave;


// SPEECH DIVIDER
// Only cuts where it is sure of a pause. Anywhere else, words run into each other, and the end of
// one would be heard at the start of the next part.
//
public static class SpeechDivider {
    // How many frames, of 24 ms, to leave in front of the words of a part. That is about as much
    // silence as TaskAGI's own clips start with.
    const int LeadFrames = 4;


    // DIVIDE
    // Returns the speech for each of "parts", which together say what "whole" does, from an MP3 of
    // that. Returns null if it can't be divided there, and sets "problem" to why, to go after
    // "because". Throws if the MP3 can't be used.
    //
    public static IReadOnlyList<byte[]> Divide(byte[]                mp3,
                                               Dialog                whole,
                                               IReadOnlyList<Dialog> parts,
                                               out string            problem) {
        List<TimedWord>[] words = parts.Select(part => SplitWords(part.Text)).ToArray();
        List<TimedWord> all = words.SelectMany(part => part).ToList();
        problem = null;
        // A pronunciation can be for several words, which it isn't for once they are apart.
        if(!all.Select(word => word.Text).SequenceEqual(
               SplitWords(whole.Text).Select(word => word.Text))) {
            problem = "a pronunciation is for words on both sides of the division";
        } else if(parts.Skip(1).Any(part => HasSoundAtEdge(part, atStart: true)) ||
                  parts.SkipLast(1).Any(part => HasSoundAtEdge(part, atStart: false))) {
            problem = "a vocal sound is right beside the division";
        }
        if(problem is not null) return null;

        // The times have to be those of the frames, so whatever comes before them goes first.
        var joiner = new Mp3Joiner();
        joiner.Add(mp3);
        byte[] plain = joiner.ToArray();
        ClipAudio audio = ClipAudio.LoadSpeech(plain);
        foreach(List<TimedWord> part in words.SkipLast(1).Where(part => part.Count > 0)) {
            part[^1].IsBeforeDivision = true;
        }
        SpeechTimer.SetTimes(all, MemoryMarshal.Cast<byte, short>(audio.Pieces[0].Samples.Span),
                             audio.Channels, MixLayout.Rate);
        List<Mp3Frame> frames = ReadFrames(plain);

        var starts = new List<int> { 0 };
        int next = 0;
        foreach(List<TimedWord> part in words.SkipLast(1)) {
            next += part.Count;
            int? start = part.Count > 0 && next < all.Count && all[next - 1].IsBeforePause
                ? Cut(frames, all[next - 1].End, all[next].Start) : null;
            if(start is null) {
                problem = "there is no clear pause where it was divided";
                return null;
            }
            starts.Add(start.Value);
        }
        starts.Add(frames.Count);
        return starts.Zip(starts.Skip(1), (from, to) => Write(frames[from..to])).ToList();
    }


    // SPLIT WORDS
    // Returns the words of a dialog's text, without the directions among them.
    //
    static List<TimedWord> SplitWords(string text) =>
        SpeechTimer.Split(ScriptParser.Direction.Replace(text, " "));


    // HAS SOUND AT EDGE
    // Returns whether the part starts with a vocal sound, or ends with one if "atStart" is false.
    // There can be a pause on both sides of that, and nothing says which is which. TaskAGI also
    // takes other forms of their names, such as "laughs".
    //
    static bool HasSoundAtEdge(Dialog part, bool atStart) {
        const char sound = '\uFFFC';
        string text = ScriptParser.Direction.Replace(part.RequestText, match =>
            ScriptParser.SoundTags.Any(tag => match.Groups["text"].Value.Trim().StartsWith(
                tag, StringComparison.OrdinalIgnoreCase)) ? $"{sound}" : " ");
        IEnumerable<char> found = text.Where(c => c == sound || char.IsLetterOrDigit(c));
        return (atStart ? found.FirstOrDefault() : found.LastOrDefault()) == sound;
    }


    // READ FRAMES
    // The MP3 has to have nothing else in it.
    //
    static List<Mp3Frame> ReadFrames(byte[] mp3) {
        var frames = new List<Mp3Frame>();
        using var input = new MemoryStream(mp3);
        while(Mp3Joiner.ReadFrame(input) is Mp3Frame frame) frames.Add(frame);
        return frames;
    }


    // CUT
    // Finds where to cut in the pause from "start" to "end", in seconds. The audio of a frame can
    // start in the ones before it, which the second part then has to have. So those are silenced,
    // but kept. Returns the frame that the second part starts with, or null if the pause is too
    // short for that.
    //
    static int? Cut(List<Mp3Frame> frames, double start, double end) {
        double seconds = (double)frames[0].SampleCount / frames[0].SampleRate;
        // A decoder fades each frame into the next, so the last before the words has to be whole.
        int whole = Math.Min((int)(end / seconds), frames.Count) - 1;
        int cut = Math.Max((int)Math.Ceiling(start / seconds), whole + 1 - LeadFrames);
        int kept = 0;
        for(int i = cut; i <= whole; i++) {
            (int bytes, int before) = Mp3Volume.MeasureData(frames[i]);
            if(i > cut && before <= kept) {
                foreach(Mp3Frame frame in frames[cut..i]) Mp3Volume.Silence(frame);
                return cut;
            }
            kept += bytes;
        }
        return null;
    }

    static byte[] Write(List<Mp3Frame> frames) {
        using var output = new MemoryStream();
        foreach(Mp3Frame frame in frames) output.Write(frame.RawData, 0, frame.FrameLength);
        return output.ToArray();
    }
}
