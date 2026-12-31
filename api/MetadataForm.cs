// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The Metadata section as a form, with a box for every field, whether the script has it or not. The
// lines themselves stay in the ScriptDocument, and everything that the form doesn't know, such as
// comments and lines with mistakes, is left as it is.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;


// METADATA FIELD
// One field of the form.
//
public class MetadataField: Editable {
    readonly MetadataForm form;
    string value = "";
    bool isCurrent;

    public MetadataField(MetadataForm form, string name) {
        this.form = form;
        Name = name;
        Entry = NewLine();
    }

    // As BookMetadata.Fields has it.
    public string Name { get; }

    public bool IsCover => Name == "Cover";
    public bool IsDescription => Name == "Description";

    // Setting it changes the script: it adds the line, changes it, or takes it out.
    public string Value { get => value; set => form.SetValue(this, value); }

    // Whether its line is the one that the user is at.
    public bool IsCurrent { get => isCurrent; internal set => Set(ref isCurrent, value); }

    // Its line. If the script doesn't have the field, this isn't in the document yet.
    public MetadataEntry Entry { get; internal set; }

    // Whether the user has emptied it, so that its line has to go.
    internal bool IsEmptied { get; set; }

    // Where the line was that the user has just taken out, or null, and the comments that were
    // attached to it, which stay in the script as an entry of their own, or null.
    internal int? OldIndex { get; set; }
    internal MetadataEntry Comments { get; set; }

    // Forgets the line that was taken out, so that the field gets a new one.
    internal void Release() {
        if(OldIndex is null) return;
        OldIndex = null;
        Comments = null;
        Entry = NewLine();
    }

    // Whether Entry has never been anything but an empty line for the field.
    internal bool IsNew => Entry is { Value: "", Place: null, AttachedComments.Count: 0 } &&
                           Entry.Field == Name;

    internal MetadataEntry NewLine() => new() { Field = Name };

    // Shows the value, without changing the script.
    internal void Show(string text) {
        value = text;
        Raise(nameof(Value));
    }
}


// METADATA FORM
// All the fields, for one document. Follow has to be called after every change to that, and Settle
// before one is recorded.
//
public class MetadataForm {
    readonly ScriptDocument document;
    readonly Action<Action> add;


    // CONSTRUCTOR
    // "add" makes a change that adds a line, so that the caller can have the letters that are typed
    // next be part of the same step to undo.
    //
    public MetadataForm(ScriptDocument document, Action<Action> add) {
        this.document = document;
        this.add = add;
        Fields = [.. BookMetadata.Fields.Select(name => new MetadataField(this, name))];
    }

    public IReadOnlyList<MetadataField> Fields { get; }
    public MetadataField Cover => Fields.First(one => one.IsCover);


    // FIND
    // Returns the field that has the line, or null if none has, as for a line that isn't a field.
    //
    public MetadataField Find(TextEntry line) {
        return Fields.FirstOrDefault(field => field.Entry == line);
    }


    // FOLLOW
    // Shows what the document has now. "current" is the line that the user is at, or null. If a
    // field is there twice, that one is shown, or else the first.
    //
    public void Follow(TextEntry current) {
        foreach(MetadataField field in Fields) {
            if(field.Entry != current) field.Release();
            MetadataEntry line = IsLineOf(current as MetadataEntry, field) ? (MetadataEntry)current
                : field.IsEmptied && IsLineOf(field.Entry, field) ? field.Entry
                // The other line of a field that is there twice doesn't take the place of the one
                // that was just emptied, or going on deleting would empty that too.
                : field.OldIndex is not null ? null
                : document.Metadata.FirstOrDefault(entry => IsLineOf(entry, field));
            if(line is not null) {
                field.Entry = line;
                field.OldIndex = null;
                field.Comments = null;
                if(field.Value != line.Value && !field.IsEmptied) field.Show(line.Value);
            } else if(field.OldIndex is null && !field.IsNew || field.Entry.Value != "") {
                // Undo, or typing in the script, has taken it away.
                field.Entry = field.NewLine();
                field.Show("");
            }
            field.IsCurrent = field.Entry == current;
        }
    }

    bool IsLineOf(MetadataEntry entry, MetadataField field) {
        return entry is { IsComment: false } && document.Metadata.Contains(entry) &&
               BookMetadata.FindField(entry.Field) == field.Name;
    }


    // SET VALUE
    // It is one line in the file, so new lines become blanks. The line of an emptied field only
    // goes in Settle, as typing over a value can empty the box first.
    //
    internal void SetValue(MetadataField field, string value) {
        value = Regex.Replace(value ?? "", @"\s*[\r\n]+\s*", " ");
        bool isBlank = value.Trim() == "";
        if(value == field.Value) return;
        field.Show(value);
        if(document.Metadata.Contains(field.Entry)) {
            field.IsEmptied = isBlank;
            field.Entry.Value = isBlank ? "" : value;
        } else if(!isBlank) {
            field.Entry.Value = value;
            add(() => AddLine(field));
        }
    }


    // SETTLE
    // Takes out the lines of the fields that have been emptied. Whatever else is in the section
    // stays, comments that were attached to them too.
    //
    public void Settle() {
        foreach(MetadataField field in Fields.Where(field => field.IsEmptied)) {
            field.IsEmptied = false;
            int index = document.Metadata.IndexOf(field.Entry);
            if(index < 0 || field.Entry.Value != "") continue;
            document.Metadata.RemoveAt(index);
            field.OldIndex = index;
            if(field.Entry.AttachedComments.Count == 0) continue;
            field.Comments = new MetadataEntry {
                Text = string.Join('\n', field.Entry.AttachedComments.Select(line => line.Text)),
            };
            field.Comments.Blanks = field.Entry.Blanks;
            document.Metadata.Insert(index, field.Comments);
        }
    }


    // ADD LINE
    // Puts the line of the field in the script: back where it was, if it was only just taken out,
    // or else at its usual place.
    //
    void AddLine(MetadataField field) {
        int index = field.OldIndex is int old ? Math.Min(old, document.Metadata.Count)
                                              : FindPlace(field);
        if(document.Metadata.Contains(field.Comments)) {
            index = document.Metadata.IndexOf(field.Comments);
            document.Metadata.RemoveAt(index);
        }
        document.Metadata.Insert(index, field.Entry);
        field.OldIndex = null;
        field.Comments = null;
    }


    // FIND PLACE
    // Returns where a new line of the field goes: after the nearest one that usually comes before
    // it, or else before the first that comes after it, or else at the end.
    //
    int FindPlace(MetadataField field) {
        int order = Array.IndexOf(BookMetadata.Fields, field.Name);
        List<int> orders = document.Metadata.Select(
            entry => Array.IndexOf(BookMetadata.Fields, BookMetadata.FindField(entry.Field)))
            .ToList();
        int nearest = orders.Where(other => other < order).DefaultIfEmpty(-1).Max();
        if(nearest >= 0) return orders.LastIndexOf(nearest) + 1;
        int next = orders.FindIndex(other => other > order);
        return next < 0 ? orders.Count : next;
    }
}
