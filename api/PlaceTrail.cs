// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Remembers where the user has been in a script, to go back there. It is to places what
// ScriptHistory is to changes, and never changes anything itself.

using System;
using System.Collections.Generic;
using System.Linq;


// PLACE TRAIL
// The places in a document that the user has been at, and which of them they are at now. Those that
// are near each other count as one, which is wherever the user was last. It keeps the entries
// themselves, so a place is still found after its entry has moved. One whose entry has been deleted
// is left out for as long as it is gone, as undo can bring it back.
//
public class PlaceTrail {
    // Places are near each other if they are fewer entries apart than this.
    const int Distance = 10;

    const int LongestTrail = 100, LongestRecent = 30, ShownRecent = 10;

    readonly ScriptDocument document;

    // The trail, and which place in it is the last that the user was at, or -1 if it is empty.
    // Those after it are where Forward goes.
    readonly List<HistoryPlace> places = [];
    int index = -1;

    // The places in the order that the user was last there, newest first. Unlike the trail, this
    // keeps those that Forward could go to before the user went somewhere else.
    readonly List<HistoryPlace> recent = [];

    // Whether the user has only passed through where they are now.
    bool isPassedThrough;


    // CONSTRUCTOR
    // Starts an empty trail through "document".
    //
    public PlaceTrail(ScriptDocument document) {
        this.document = document;
    }


    // MOVE
    // Notes that the user has gone from "from" to "to". Either can be null, for somewhere that
    // isn't a place. "isPassing" is whether they are only on the way to somewhere else, as when the
    // script plays. Of all the places on the way, only the first and the last are kept, and the
    // last only once the user leaves it for good.
    //
    public void Move(HistoryPlace from, HistoryPlace to, bool isPassing) {
        if(!isPassing || !isPassedThrough) Visit(from);
        if(!isPassing) Visit(to);
        isPassedThrough = isPassing;
    }


    // STAY
    // Notes that the user has done something where they are, so they aren't only passing through.
    //
    public void Stay() {
        isPassedThrough = false;
    }


    // NOTE
    // Notes that the user is at "here", which is null if that isn't a place. This has to be called
    // before finding where they can go.
    //
    public void Note(HistoryPlace here) {
        Visit(here);
        Stay();
    }


    // FIND BACK
    // Returns where Back goes, or null if there is nowhere. "isAway" is whether the user can't see
    // the place that they were last at, which is then where it goes.
    //
    public HistoryPlace FindBack(bool isAway) => PlaceAt(FindIndex(-1, isAway));


    // FIND FORWARD
    // Returns where Forward goes, or null if there is nowhere.
    //
    public HistoryPlace FindForward() => PlaceAt(FindIndex(1, false));


    // GO BACK
    // Makes the place that FindBack finds for "isAway" the one that the user is at, and returns it.
    // Does nothing and returns null if there is none.
    //
    public HistoryPlace GoBack(bool isAway) => GoToIndex(FindIndex(-1, isAway));


    // GO FORWARD
    // Does the same for the place that FindForward finds.
    //
    public HistoryPlace GoForward() => GoToIndex(FindIndex(1, false));


    // RECENT
    // The places that the user was at last, newest first, without the one that they are at.
    //
    public IReadOnlyList<HistoryPlace> Recent {
        get {
            List<TextEntry> page = document.Page;
            HistoryPlace here = index < 0 ? null : places[index];
            return recent.Where(place => IsThere(page, place) && !IsNear(page, place, here))
                         .Take(ShownRecent).Select(Fit).ToList();
        }
    }


    // FIND PERCENT
    // Returns how far along the document "place" is, from 0 to 100. This goes by the text, so that
    // a long dialog counts for more than a short cue.
    //
    public int FindPercent(HistoryPlace place) {
        if(place.Entry is null) return 0;
        long before = document.Title.Length, all = before;
        bool isPast = false;
        foreach(TextEntry entry in document.Page) {
            if(entry == place.Entry) {
                before = all + Fit(place).Position;
                isPast = true;
            }
            all += entry.Text.Length;
        }
        return isPast && all > 0 ? (int)(before * 100 / all) : 0;
    }


    // VISIT
    // Makes "place" the one that the user is at. If they were near it, that place becomes this one.
    // If not, it is added, and those after are dropped. Does nothing if it is null or its entry
    // isn't in the document.
    //
    void Visit(HistoryPlace place) {
        List<TextEntry> page = document.Page;
        if(place is null || !IsThere(page, place)) return;
        if(index >= 0 && IsNear(page, places[index], place)) {
            places[index] = place;
        } else {
            places.RemoveRange(index + 1, places.Count - index - 1);
            places.Add(place);
            if(places.Count > LongestTrail) places.RemoveAt(0);
            index = places.Count - 1;
        }
        AddRecent(page, place);
    }


    // ADD RECENT
    // Puts "place" first in the recent ones, instead of any near it. "page" is all the entries.
    //
    void AddRecent(List<TextEntry> page, HistoryPlace place) {
        recent.RemoveAll(old => IsNear(page, old, place));
        recent.Insert(0, place);
        if(recent.Count > LongestRecent) recent.RemoveAt(LongestRecent);
    }


    // FIND INDEX
    // Returns the index in the trail of the next place in the direction "step", which is 1 or -1,
    // or -1 if there is none. Those that have come to be near where the user is are left out, as
    // going there would seem to do nothing. If "isAway" is true, it starts with where they were.
    //
    int FindIndex(int step, bool isAway) {
        if(index < 0) return -1;
        List<TextEntry> page = document.Page;
        if(isAway && IsThere(page, places[index])) return index;
        for(int i = index + step; i >= 0 && i < places.Count; i += step) {
            if(IsThere(page, places[i]) && !IsNear(page, places[i], places[index])) return i;
        }
        return -1;
    }


    // GO TO INDEX
    // Makes place number "found" of the trail the one that the user is at, and returns it. Does
    // nothing and returns null if that is -1.
    //
    HistoryPlace GoToIndex(int found) {
        if(found < 0) return null;
        index = found;
        AddRecent(document.Page, places[index]);
        return PlaceAt(index);
    }

    HistoryPlace PlaceAt(int found) => found < 0 ? null : Fit(places[found]);

    static bool IsThere(List<TextEntry> page, HistoryPlace place) {
        return place.Entry is null || page.Contains(place.Entry);
    }


    // IS NEAR
    // Returns whether "a" and "b" are near enough to count as one place. "page" is all the entries.
    // Two in the same entry always are. Nothing else is near one that is null or has been deleted.
    //
    static bool IsNear(List<TextEntry> page, HistoryPlace a, HistoryPlace b) {
        if(a is null || b is null) return false;
        if(a.Entry == b.Entry) return true;
        // The title is just before the first entry.
        int first = page.IndexOf(a.Entry), second = page.IndexOf(b.Entry);
        if(first < 0 && a.Entry is not null || second < 0 && b.Entry is not null) return false;
        return Math.Abs(first - second) < Distance;
    }


    // FIT
    // Returns "place" with its position inside the text, which may be shorter than it was.
    //
    static HistoryPlace Fit(HistoryPlace place) {
        int length = place.Entry?.Text.Length ?? 0;
        return place with { Position = Math.Clamp(place.Position, 0, length) };
    }
}
