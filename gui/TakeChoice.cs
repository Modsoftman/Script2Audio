// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// A take in the list of the panel for a dialog, which shows whether it has been generated.

using System.Globalization;

public class TakeChoice: Editable {
    bool isGenerated;

    public int Number { get; }

    // Whether the dialog, as it is now, has speech for this take, so that choosing it is free.
    public bool IsGenerated { get => isGenerated; set => Set(ref isGenerated, value); }

    public TakeChoice(int number) {
        Number = number;
    }

    // This is what choosing it puts in the box.
    public override string ToString() => Number.ToString(CultureInfo.InvariantCulture);
}
