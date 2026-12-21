// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// All the takes that are kept for the dialogs of a script, to see how much room they take up and to
// delete those that aren't wanted.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;


// TAKE TOTALS
// How many takes there are, the size of their files, and about how many minutes of the plan it
// would take to generate them again.
//
public record TakeTotals(int Count, long Bytes, double Minutes) {
    public static TakeTotals operator +(TakeTotals a, TakeTotals b) =>
        new(a.Count + b.Count, a.Bytes + b.Bytes, a.Minutes + b.Minutes);
}


// SCRIPT TAKES
// The takes for the dialogs of a document, as they are when this is made. One is used if a dialog
// has its number. Dialogs that are exactly the same share theirs. It mustn't be used after the
// document has changed.
//
public class ScriptTakes {
    readonly SpeechCache speeches;

    // Dialogs that share their takes, with the number of the one that each uses, and all the takes
    // that are kept of them.
    record Group(List<(ScriptEntry Entry, Dialog Dialog)> Users, IReadOnlyList<int> Kept) {
        public bool IsUsed(int take) => Users.Exists(user => user.Dialog.Take == take);
    }

    readonly List<Group> groups;

    public TakeTotals Used { get; }
    public TakeTotals Unused { get; }

    // The names of the files for all of these, and for the dialogs that have no speech.
    public IReadOnlySet<string> FileNames { get; }

    // How many dialogs have a mistake in them, so that nobody knows which takes are theirs.
    public int MistakenCount { get; }


    // CONSTRUCTOR
    // Finds the takes in "speeches" for "entries", each with what it is read as, which is null if
    // there is a mistake in it. Throws if the folder of the speech can't be read.
    //
    internal ScriptTakes(IEnumerable<(ScriptEntry Entry, Dialog Dialog)> entries,
                         SpeechCache                                     speeches) {
        this.speeches = speeches;
        var read = entries.ToList();
        MistakenCount = read.Count(user => user.Dialog is null);
        groups = speeches.LookOnce(() => read.Where(user => user.Dialog is not null)
            .GroupBy(user => SpeechCache.FileName(user.Dialog with { Take = 1 }))
            .Select(users => new Group(users.ToList(), speeches.FindTakes(users.First().Dialog)))
            .ToList());
        FileNames = groups.SelectMany(
            group => group.Kept.Select(take => group.Users[0].Dialog with { Take = take })
                          .Concat(group.Users.Select(user => user.Dialog)))
            .Select(SpeechCache.FileName).ToHashSet();
        Used = Measure(isUsed: true);
        Unused = Measure(isUsed: false);
    }


    // MEASURE
    // Returns the totals of the takes that are used, or of the others, as "isUsed" says.
    //
    TakeTotals Measure(bool isUsed) {
        var totals = new TakeTotals(0, 0, 0);
        foreach(Group group in groups) {
            Dialog dialog = group.Users[0].Dialog;
            double minutes = UsageMeter.EstimateMinutes(dialog.RequestLength);
            foreach(int take in group.Kept.Where(take => group.IsUsed(take) == isUsed)) {
                totals += new TakeTotals(1, speeches.SizeOf(dialog with { Take = take }), minutes);
            }
        }
        return totals;
    }


    // DELETE
    // Deletes the takes that no dialog uses, or all of them if "isAll" is true, and gives those
    // that are left the numbers from 1 on, in the dialogs too. Returns what undoes that for the
    // speech, but not for the script. Throws if a take can't be deleted, and then nothing has
    // changed.
    //
    public HistoryEffect Delete(bool isAll) {
        // The last goes first, so that deleting one doesn't change the numbers of the rest.
        List<Dialog> unwanted = groups.SelectMany(
            group => group.Kept.Reverse().Where(take => isAll || !group.IsUsed(take))
                          .Select(take => group.Users[0].Dialog with { Take = take })).ToList();
        var deleted = new Stack<byte[]>();
        DeleteAll();

        foreach(Group group in groups) {
            List<int> left = group.Kept.Where(take => !isAll && group.IsUsed(take)).ToList();
            foreach((ScriptEntry entry, Dialog dialog) in group.Users) {
                int number = Math.Max(1, left.IndexOf(dialog.Take) + 1);
                entry.Take = number == 1 ? "" : $"{number}";
                // It isn't out of date, as nothing in it has changed.
                if(left.Count == 0) entry.WasGenerated = false;
            }
        }
        return new HistoryEffect(groups.FirstOrDefault()?.Users[0].Entry, DeleteAll, RestoreAll);

        void DeleteAll() {
            try {
                DeleteRest();
            } catch(Exception ex) when(IsFileError(ex)) {
                RestoreAll();
                throw;
            }
        }

        void RestoreAll() {
            try {
                speeches.LookOnce(() => {
                    while(deleted.Count > 0) {
                        speeches.RestoreTake(unwanted[deleted.Count - 1], deleted.Peek());
                        deleted.Pop();
                    }
                    return true;
                });
            } catch(Exception ex) when(IsFileError(ex)) {
                DeleteRest();
                throw;
            }
        }

        void DeleteRest() {
            speeches.LookOnce(() => {
                while(deleted.Count < unwanted.Count) {
                    deleted.Push(speeches.DeleteTake(unwanted[deleted.Count]));
                }
                return true;
            });
        }

        static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException;
    }
}
