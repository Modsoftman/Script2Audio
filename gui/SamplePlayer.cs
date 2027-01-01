// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Plays the samples of voices, sample dialogs and sounds.

using System;
using System.IO;
using Avalonia.Threading;
using NAudio.Wave;

// The tests replace this, so that they make no sound. Everything in it must be called from the
// GUI's thread.
public class SamplePlayer {
    // The sample, laid out when it is first needed, with how many channels and samples a second to
    // play it with, and what plays it. There is no player after it goes somewhere else during a
    // pause, and "start" is where Resume then starts it, in seconds.
    Lazy<SoundQueue> queue;
    int channels, rate;
    QueuePlayer queuePlayer;
    double start;

    // Looks for the end of the sample.
    DispatcherTimer timer;

    // Plays notes while their keys or the pedal are held, in place of a sample.
    NotePlayer notePlayer;

    // Whether a sample starts again when it comes to its end, until this is changed.
    public bool IsLooping { get; set; }

    // Raised when a sample comes to its end by itself, after it has been cleared away.
    public event Action Finished;

    // How many seconds after its start the sample has got to, with every repeat of a loop, or null
    // if there is none.
    public virtual double? Position => queue is null ? null : queuePlayer?.Position ?? start;

    // Starts playing "audio", the contents of an MP3 file or a WAV with 16-bit samples, in place of
    // anything that is playing. If "loop" is true it has to be a WAV, and repeats, for "seconds" in
    // total, or until Stop if that is null. A WAV can also rise from silence for its first
    // "rampStart" seconds, and fall to it for its last "rampEnd". Throws an IOException if it can't
    // be played. "from" is the starting position in seconds, including any loops.
    public virtual void Play(byte[] audio, bool loop = false, double? seconds = null,
                             double rampStart = 0, double rampEnd = 0, double from = 0) {
        Stop();
        if(SoundSampler.IsWav(audio)) {
            using(var wav = new WaveFileReader(new MemoryStream(audio))) {
                (channels, rate) = (wav.WaveFormat.Channels, wav.WaveFormat.SampleRate);
            }
            // This can take a while for a long one, so the player does it in the background.
            queue = new Lazy<SoundQueue>(() => {
                var sound = new SoundQueue(audio, loop, seconds);
                sound.AddRamps(rampStart, rampEnd);
                return sound;
            });
        } else {
            // So can decoding this. Looking through it doesn't, and finds whether it is an MP3 at
            // all.
            try {
                new Mp3Joiner().Add(audio);
            } catch(InvalidDataException ex) {
                throw new IOException(ex.Message, ex);
            }
            (channels, rate) = (2, MixLayout.Rate);
            queue = new Lazy<SoundQueue>(() => new SoundQueue(
                SoundSampler.LoadMp3(audio, new SoundSample(null, 100, Loop: false, Seconds: null),
                                     MixLayout.Rate),
                loop: false, seconds: null));
        }
        queuePlayer = new QueuePlayer(queue, channels, rate, from);
        timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30),
                                      DispatcherPriority.Normal, (_, _) => CheckForEnd());
        timer.Start();
    }

    // Opens a device for the ticks and the taps of a rhythm, for whoever calls this to dispose of.
    // Throws an IOException if there is none.
    public virtual TapClock OpenTaps() => new TapPlayer();

    // Plays notes until all of them have ended, in place of anything that is playing. Others can be
    // added to them until then. Finished isn't raised for them. Throws an IOException if they can't
    // be played.
    public virtual void PlayHeld(HeldNotes notes) {
        Stop();
        notePlayer = new NotePlayer(notes);
    }

    // Holds the sample where it is, until Resume. Throws an IOException if it can't.
    public virtual void Pause() {
        queuePlayer.Pause();
        timer.Stop();
    }

    // Goes on from where Pause held the sample. Throws an IOException if it can't.
    public virtual void Resume() {
        if(queuePlayer is null) {
            queuePlayer = new QueuePlayer(queue, channels, rate, start);
        } else {
            queuePlayer.Resume();
        }
        timer.Start();
    }

    // Goes back to the start of the sample, which has been started. If it is paused, it stays so.
    // Throws an IOException if it can't.
    public virtual void Rewind() => GoTo(0);

    // Goes that many seconds on in the sample, which has been started, or back if it is negative,
    // but not past its start. If it is paused, it stays so. Past its end, it is as if it had been
    // played to there. Throws an IOException if it can't.
    public virtual void Skip(double seconds) {
        double place = Math.Max(0, Position.Value + seconds);
        long? length;
        try {
            // This only waits if it was started a moment ago.
            length = queue.Value.Length;
        } catch(Exception ex) {
            // Whatever is wrong with the file, the GUI has to say so.
            throw new IOException(ex.Message, ex);
        }
        if(place * rate >= length) {
            End();
        } else {
            GoTo(place);
        }
    }

    // Goes to a place in the sample, in seconds after its start.
    void GoTo(double place) {
        bool isPlaying = timer.IsEnabled;
        queuePlayer?.Dispose();
        queuePlayer = null;
        start = place;
        if(isPlaying) queuePlayer = new QueuePlayer(queue, channels, rate, start);
    }

    // Stops the sample, if one is playing or paused.
    public virtual void Stop() {
        timer?.Stop();
        queuePlayer?.Dispose();
        notePlayer?.Dispose();
        (queue, queuePlayer, notePlayer) = (null, null, null);
    }

    void CheckForEnd() {
        try {
            if(queuePlayer.HasEnded) End();
        } catch(IOException) {
            // It can't be played any more, so this is the end of it.
            Stop();
            Finished?.Invoke();
        }
    }

    // Does what has to happen at the end of the sample.
    protected void End() {
        if(IsLooping) {
            Rewind();
            return;
        }
        Stop();
        Finished?.Invoke();
    }
}
