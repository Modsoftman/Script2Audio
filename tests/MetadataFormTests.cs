// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// Tests that filling in the form for the metadata never loses anything that is in the script.

using System.Linq;
using System.Text;
using Xunit;

public class MetadataFormTests {
    const string Start = "Title\n\nMetadata\n\n// Who made it\nauthor : Zoé; and others\n\n" +
                         "// To do\n\n\nWriter: Me\nGenre: Fantasy\nGenre: Drama\nYear\n";
    const string End = "\nVoices\n\nMara: Nadia\n\nScript\n\nMara: Hi.\n";

    readonly ScriptDocument document = ScriptDocumentFile.Read(Encoding.UTF8.GetBytes(Start + End));
    readonly ScriptHistory history;
    readonly MetadataForm form;

    public MetadataFormTests() {
        history = new ScriptHistory(document, "Opened");
        form = new MetadataForm(document, history.DoTyping);
        history.Settling = form.Settle;
        form.Follow(null);
    }

    string Written => Encoding.UTF8.GetString(ScriptDocumentFile.Write(document));

    MetadataField Field(string name) => form.Fields.Single(field => field.Name == name);

    // Sets a field as the user does, with the cursor in it.
    void Fill(string name, string value) {
        form.Follow(Field(name).Entry);
        Field(name).Value = value;
        history.Record();
        form.Follow(Field(name).Entry);
    }

    [Fact]
    public void ClearingAndFillingInKeepsEverythingElse() {
        string before = Written;

        // The comment stays without its line, and the line comes back to it.
        Fill("Author", "");
        Assert.Equal(before.Replace("author: Zoé; and others\n", ""), Written);
        Fill("Author", "Jane");
        Assert.Equal(before.Replace("author: Zoé; and others", "author: Jane"), Written);
        history.GoTo(1);
        history.GoTo(0);
        form.Follow(null);
        Assert.Equal(before, Written);

        // Going on deleting doesn't reach the other line of the same field.
        Fill("Genre", "");
        Fill("Genre", "");
        Assert.Equal("", Field("Genre").Value);
        Assert.Contains("Genre: Drama\n", Written);
        Assert.DoesNotContain("Fantasy", Written);
        form.Follow(null);
        Assert.Equal("Drama", Field("Genre").Value);
        history.GoTo(0);
        form.Follow(null);
        Assert.Equal(before, Written);
    }

    [Fact]
    public void ANewLineGoesToItsUsualPlaceAndIsOnlyOne() {
        Fill("Narrator", "The Cast");
        Fill("Description", "A storm.\r\n\r\nA knock.");
        Assert.Equal(["author", "Narrator", "", "Writer", "Genre", "Genre", "Description", "Year"],
                     document.Metadata.Select(entry => entry.Field));
        Assert.Contains("\nDescription: A storm. A knock.\n", Written);
        Assert.Equal(2, history.Index);
    }
}
