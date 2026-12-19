// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Makes the audio of a mix, a moment at a time, by adding together whatever is playing then. It can
// start anywhere, so that a script can be played from any place in it without the rest. Where all
// of it would be too loud, the sounds are turned down first, so that they don't make the speech
// drop.

using System;
using System.Collections.Generic;


// MIX RENDERER
// Goes through "layout" once, from some place to the end. Places are counted in samples of each
// channel.
//
public class MixRenderer {
    // A limiter takes 50 steps to bring all of the volume back after something too loud, and what
    // the second one does depends on the first. If they have had at least as many as both take
    // before the first step that is wanted, that sounds just as it does when the mix is made from
    // its start.
    internal const int StepsBefore = 120;

    readonly MixLayout layout;
    readonly int channels;

    // The first turns down the sounds, to make room for the speech. If that isn't enough, the
    // second turns down everything.
    readonly Limiter soundLimiter = new(), limiter = new();

    // The clips that are playing, and the index of the first that hasn't started.
    readonly List<MixClip> current = new();
    int next;

    // The last step that was returned, and the one after it, which the second limiter has to know.
    // That one starts at "place".
    float[] step, following;
    long place;

    // The step after those, which the first limiter has to know, with the speech and the sounds
    // apart.
    readonly float[] speech, sounds;

    // The sounds of the step that MixFollowing mixes.
    readonly float[] unlimited;

    // How many samples of each channel to leave out of the next step.
    int skip;

    // The least that the first limiter multiplies the step after "step" by.
    float followingSoundGain = 1;

    // The least that the sounds and then everything were multiplied by in what Read last returned.
    public float SoundGain { get; private set; } = 1;
    public float Gain { get; private set; } = 1;

    // Where what Read returns next starts.
    public long Position { get; private set; }


    // CONSTRUCTOR
    // Starts at "position" in "layout", and makes audio with "channels" channels, which must be at
    // least as many as it has.
    //
    public MixRenderer(MixLayout layout, long position, int channels) {
        this.layout = layout;
        this.channels = channels;
        step = new float[MixLayout.Step * channels];
        following = new float[step.Length];
        speech = new float[step.Length];
        sounds = new float[step.Length];
        unlimited = new float[step.Length];

        // The steps have to be the same ones wherever it starts.
        Position = Math.Clamp(position, 0, layout.Length);
        long first = Position / MixLayout.Step, start = Math.Max(0, first - StepsBefore);
        skip = (int)(Position % MixLayout.Step);
        place = start * MixLayout.Step;
        Render(place);
        soundLimiter.FollowGain(Limiter.FindSoundGain(speech, sounds));
        MixFollowing();
        for(long i = start; i < first; i++) Advance();
    }


    // READ
    // Returns the next samples, up to a hundredth of a second of them, or none at the end. They
    // are only good until the next call.
    //
    public ReadOnlySpan<float> Read() {
        if(Position >= layout.Length) return [];
        Advance();
        ReadOnlySpan<float> samples = step.AsSpan(skip * channels);
        Position = place;
        skip = 0;
        return samples;
    }


    // ADVANCE
    // Goes on by a step.
    //
    void Advance() {
        (step, following) = (following, step);
        place += MixLayout.Step;
        MixFollowing();
    }


    // MIX FOLLOWING
    // Puts the step at "place", which has been rendered, into "following", with the sounds turned
    // down as far as they need, and renders the one after it. Then "step" can be limited.
    //
    void MixFollowing() {
        speech.CopyTo(following, 0);
        // What is in "sounds" is replaced before it is known how far to turn it down.
        sounds.CopyTo(unlimited, 0);
        Render(place + MixLayout.Step);
        (float from, float to) =
            soundLimiter.FollowGain(Limiter.FindSoundGain(speech, sounds));
        for(int i = 0; i < following.Length; i++) {
            float gain = from + (to - from) * (i / channels) / MixLayout.Step;
            following[i] += unlimited[i] * gain;
        }
        SoundGain = followingSoundGain;
        followingSoundGain = Math.Min(from, to);
        Gain = limiter.Limit(step, following, channels);
    }


    // RENDER
    // Adds together what plays during the step at "position", into "speech" and "sounds".
    //
    void Render(long position) {
        Array.Clear(speech);
        Array.Clear(sounds);
        IReadOnlyList<MixClip> clips = layout.Clips;
        while(next < clips.Count && clips[next].Start < position + MixLayout.Step) {
            current.Add(clips[next++]);
        }
        current.RemoveAll(clip => clip.End <= position);
        foreach(MixClip clip in current) {
            clip.AddTo(clip.IsSpeech ? speech : sounds, channels, position);
        }
    }
}
