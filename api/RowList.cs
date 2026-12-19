// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Lets a window show the start of a long list at once and add the rest a little at a time, because
// making the controls for hundreds of things would keep it from doing anything else.

using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;


// ROW LIST
// The first things in another list, as many as Grow has added so far. A change to that list is made
// here too, if it is among them, and once everything has been added the two stay the same.
//
public class RowList<T>: ObservableCollection<T> {
    readonly ObservableCollection<T> source;

    // Whether everything in the other list is in this one.
    public bool IsComplete { get; private set; }

    // How much of the other list is in this one, from 0 to 1.
    public double Progress => IsComplete ? 1 : (double)Count / source.Count;


    // CONSTRUCTOR
    // Makes an empty list, to be filled from "source".
    //
    public RowList(ObservableCollection<T> source) {
        this.source = source;
        IsComplete = source.Count == 0;
        source.CollectionChanged += OnSourceChanged;
    }


    // GROW
    // Adds the next "count" things, or as many as there are.
    //
    public void Grow(int count) => GrowTo(Math.Min(source.Count, Count + count));


    // GROW TO
    // Adds as many things as it takes to have the first "count" of them. Does nothing if they are
    // there already.
    //
    public void GrowTo(int count) {
        while(Count < count) Add(source[Count]);
        IsComplete = Count == source.Count;
    }


    // ON SOURCE CHANGED
    // Makes the change that "e" describes here too. What is after the things that have been added
    // is left for Grow.
    //
    void OnSourceChanged(object sender, NotifyCollectionChangedEventArgs e) {
        if(e.Action == NotifyCollectionChangedAction.Reset) {
            Clear();
        } else {
            for(int i = 0; i < (e.OldItems?.Count ?? 0); i++) {
                if(e.OldStartingIndex < Count) RemoveAt(e.OldStartingIndex);
            }
            for(int i = 0; i < (e.NewItems?.Count ?? 0); i++) {
                int index = e.NewStartingIndex + i;
                if(index < Count || IsComplete && index == Count) Insert(index, (T)e.NewItems[i]);
            }
        }
        IsComplete = Count == source.Count;
    }
}
