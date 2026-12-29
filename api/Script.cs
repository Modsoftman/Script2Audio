// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// What a script file becomes once it is read: the script itself, and the mistakes found in it.
// Line numbers count from 1, as editors show them.

using System;
using System.Collections.Generic;
using System.Linq;


// SCRIPT
// A whole script, ready to turn into audio. Blocks are the dialogs, cues, pauses and headings of
// the Script section, in order. Tempo is what the Tempo of each character has been multiplied by.
//
public record Script(string                   Title,
                     IReadOnlyList<Character> Characters,
                     IReadOnlyList<Sound>     Sounds,
                     IReadOnlyList<Block>     Blocks) {
    // How many times faster to make it. The speech has this in its own tempos. MixLayout applies it
    // to the delays, the pauses and the lengths of loops, which are here as they are in the file.
    public double Tempo { get; init; } = 1;

    // The volume of all of it, as a percentage. Those of the characters and sounds have been
    // multiplied by this already, so it must not be applied again.
    public double Volume { get; init; } = 100;

    // Who wrote it, its cover and the like, for the tags of its files. They never change the audio.
    public BookMetadata Metadata { get; init; } = BookMetadata.None;

    public IReadOnlyList<Dialog> Dialogs { get; } = Blocks.OfType<Dialog>().ToList();
}


// CHARACTER
// One line of the Voices section. Voice is written as in the file, and has not been checked
// against TaskAGI's list. A setting the line leaves out is null, so that it isn't sent and
// TaskAGI uses its own default.
//
public record Character(string Name, string Voice, int Line) {
    public double? Speed { get; init; }

    // How many times faster to make the speech once it has been generated. Like the volume, this
    // isn't sent. It is the one on the line multiplied by the script's.
    public double Tempo { get; init; } = 1;

    // How many semitones higher to make the speech after that, or lower if it is negative. This
    // isn't sent either. It is the one on the line added to that of all the voices.
    public double Pitch { get; init; }

    // Where the voice is, from -100, the left, to 100, the right. This isn't sent either.
    public double Pan { get; init; }

    // What it is heard through, one of VoiceEffect.Names, or null. This isn't sent either.
    public string Effect { get; init; }

    // A percentage, as Loudness describes. TaskAGI has no setting for it, so it is applied to the
    // audio. It is the one on the line multiplied by those of the script and of all the voices.
    public double Volume { get; init; } = 100;

    public string Language { get; init; }

    // The default mood, without its brackets.
    public string Mood { get; init; }
}


// SOUND
// One line of the Sounds section, or a sound that is in a cue. Path is as in the file, so
// it can be relative to the script's folder. Volume is a percentage. Tempo is how many times faster
// to play it. Both are the one on the line multiplied by those of the script and of all the sounds.
// Pitch is how many semitones higher to play it, which is the one on the line and that of all the
// sounds added together. Pan is from -100, the left, to 100, the right, and Effect is one of
// VoiceEffect.Names, or null. The trims are in seconds of the file, whatever the tempo.
//
public record Sound(string Name, string Path, int Line) {
    public double Volume { get; init; } = 100;
    public double Tempo { get; init; } = 1;
    public double Pitch { get; init; }
    public double Pan { get; init; }
    public string Effect { get; init; }
    public double TrimStart { get; init; }
    public double TrimEnd { get; init; }

    // Whether it is in a cue, and not in Sounds. Its name can then be empty.
    public bool IsInline { get; init; }

    // What to call it: its name, or without one, what it is that it synthesizes, such as harp.
    public string Label => Name != "" ? Name
        : SynthRecipe.TryParse(Path, out _)?.Name ?? SoundSampler.Tbd;
}


// BLOCK
// One part of the Script section: a Dialog, a Cue, a PauseCue or a Division.
//
public abstract record Block(int Line);


// DIALOG
// One block of speech, which becomes one request to TaskAGI. Text is the words, with any moods that
// come after its start still among them in square brackets. Mood is the one it starts with, or null
// if it has none or Text starts with one. That, the speed, the language, the pan and the effect are
// the character's, unless the dialog's directions replace them. The volume is the character's
// multiplied by the one in the directions, so it can be more than 200. The tempo is multiplied too,
// and the pitch is added to the character's. Take is which performance of the words to use, and is
// never sent.
//
public record Dialog(Character Character, string Text, int Line): Block(Line) {
    public string Mood { get; init; } = Character.Mood;
    public double? Speed { get; init; } = Character.Speed;
    public string Language { get; init; } = Character.Language;
    public double Tempo { get; init; } = Character.Tempo;
    public double Pitch { get; init; } = Character.Pitch;
    public double Pan { get; init; } = Character.Pan;
    public string Effect { get; init; } = Character.Effect;
    public double Volume { get; init; } = Character.Volume;

    // The seconds of silence to add before it, or if it is negative, how much sooner to start.
    public double Delay { get; init; }

    // The seconds of silence after the words, or null to leave the pause that TaskAGI made.
    public double? Pause { get; init; }

    public int Take { get; init; } = 1;

    // Text as it was before the pronunciations replaced any words, for the subtitles, or null if
    // they didn't.
    public string Written { get; init; }

    // The text to send: the mood goes in front of the words, in square brackets.
    public string RequestText => Mood is null ? Text : $"[{Mood}] {Text}";

    // How many characters that is. An emoji is one, though it takes two chars.
    public int RequestLength => RequestText.EnumerateRunes().Count();
}


// CUE
// One sound cue. It either stops its sound, waits for it to end, or plays it with the rest of
// these. If it loops, that is for LoopSeconds, or until it is stopped if that is null. The volume
// is the sound's multiplied by the one in the cue, so it can be up to 400. The tempo is multiplied
// too, the pitch is added to the sound's, and the pan and the effect replace it. RampStart is how
// many seconds the sound takes to get to its volume after the cue, or to silence if the cue stops
// it, and RampEnd how long before its end its volume starts to change. They are null if they aren't
// given. Delay is as for a Dialog, and Pause how many seconds of silence come after the sound before
// the script goes on, which one under the script never has.
//
public record Cue(Sound Sound, int Line): Block(Line) {
    public bool Stop { get; init; }
    public bool Wait { get; init; }
    public bool Under { get; init; }
    public bool Loop { get; init; }
    public double? LoopSeconds { get; init; }
    public double Volume { get; init; } = Sound.Volume;
    public double Tempo { get; init; } = Sound.Tempo;
    public double Pitch { get; init; } = Sound.Pitch;
    public double Pan { get; init; } = Sound.Pan;
    public string Effect { get; init; } = Sound.Effect;
    public double? RampStart { get; init; }
    public double? RampEnd { get; init; }
    public double Delay { get; init; }
    public double Pause { get; init; }
}


// PAUSE CUE
// Silence before the script continues, for this many seconds. Sounds under the script play on.
//
public record PauseCue(double Seconds, int Line): Block(Line);


// DIVISION LEVEL
// What a heading in the script starts, or None for anything that isn't one.
//
public enum DivisionLevel { None, Chapter, Section }


// DIVISION
// The heading of a chapter or a section of the script, which is called "Title". It is only for
// finding the way around, and for the chapters of an export. It makes no sound and takes no time.
//
public record Division(DivisionLevel Level, string Title, int Line): Block(Line);


// SEVERITY
// Whether a problem stops the run (Error) or is only worth knowing (Warning).
//
public enum Severity { Warning, Error }


// PROBLEM
// A mistake found in a script file.
//
public record Problem(Severity Severity, int Line, string Message) {
    // The chapter's file that it is in, relative to the script's folder, or null if it is in the
    // script's own file.
    public string File { get; init; }

    public override string ToString() {
        return $"line {Line}: {Severity.ToString().ToLowerInvariant()}: {Message}";
    }
}


// CHECK RESULT
// The outcome of checking a file: its problems, in line order, and the script, which is null
// if any of them is an error.
//
public record CheckResult(Script Script, IReadOnlyList<Problem> Problems);


// SCRIPT EXCEPTION
// What went wrong while a script without mistakes was being turned into audio. Line is where it
// was, which the message starts with, and Reason is the message without that.
//
public class ScriptException: Exception {
    public int Line { get; }
    public string Reason => InnerException.Message;


    // CONSTRUCTOR
    // "reason" is the exception that stopped the script.
    //
    public ScriptException(int line, Exception reason): base($"line {line}: {reason.Message}",
                                                             reason) {
        Line = line;
    }
}
