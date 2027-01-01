// SPDX-License-Identifier: LicenseRef-MIT-modified
//
// The top of the metadata in the panel, and of the dialog for exporting: a small picture of the
// cover, and beside it the text that is given in the XAML. The picture is read in the background.
// If it isn't there or can't be read, there is only the text, as the problems say what is wrong
// with it. The height is the same either way, so that a change of the cover never moves the fields
// under it.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

public class CoverHeader: Panel {
    // For text of the default size, like Side.
    const double Gap = 12;

    // How many pixels wide it is kept, which is enough for large text on a screen that is scaled.
    const int KeptWidth = 160;

    // The cover as the script has it. It is null while the panel shows something else.
    public static readonly StyledProperty<string> PathProperty =
        AvaloniaProperty.Register<CoverHeader, string>(nameof(Path));

    // How large the picture is.
    public static readonly StyledProperty<double> SideProperty =
        AvaloniaProperty.Register<CoverHeader, double>(nameof(Side), 54);

    readonly Border picture = new() { CornerRadius = new CornerRadius(4), IsVisible = false };

    // The file that the picture is of, or null.
    string shown;

    // Whether a file is being read, and whether another has to be after that. There is never more
    // than one at a time, however fast a path is typed.
    bool isReading, isStale;

    // Whether the text already leaves room for a picture that is still being read.
    bool isExpected;

    public CoverHeader() {
        AutomationProperties.SetName(picture, "Cover");
        Children.Add(picture);
    }

    public string Path {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    public double Side {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    // What the path is relative to, for a window other than the main one. Set it before the path.
    public string Folder { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if(change.Property != PathProperty || Path is null) return;
        if(change.OldValue is null) {
            string file = FindFile();
            if(shown != file) Show(null, null);
            isExpected = file is not null && !picture.IsVisible;
        }
        Read();
    }

    // Returns the whole path, or null if there is none.
    string FindFile() {
        if(string.IsNullOrWhiteSpace(Path)) return null;
        string folder = Folder ?? (TopLevel.GetTopLevel(this) as MainWindow)?.Folder;
        if(folder is null && !System.IO.Path.IsPathRooted(Path)) return null;
        return System.IO.Path.Combine(folder ?? "", Path.Trim());
    }

    async void Read() {
        isStale = true;
        if(isReading) return;
        isReading = true;
        while(isStale) {
            isStale = false;
            string file = FindFile();
            Bitmap cover = file is null ? null : await Task.Run(() => Load(file));
            if(!isStale) Show(cover, file);
        }
        isReading = false;
    }

    static Bitmap Load(string file) {
        try {
            using var bytes = new MemoryStream(BookMetadata.ReadCover(file).Bytes);
            return Bitmap.DecodeToWidth(bytes, KeptWidth);
        } catch(Exception) {
            // Whatever is wrong with a picture, it is only left out here.
            return null;
        }
    }

    void Show(Bitmap cover, string file) {
        shown = cover is null ? null : file;
        isExpected = false;
        picture.Background = cover is null ? null
            : new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        picture.IsVisible = cover is not null;
        InvalidateMeasure();
        InvalidateArrange();
    }

    bool HasPicture => picture.IsVisible || isExpected;

    protected override Size MeasureOverride(Size available) {
        double side = Side * TextSizes.Growth, left = side + Gap * TextSizes.Growth;
        Control text = Children.Last();
        picture.Measure(new Size(side, side));
        text.Measure(available.WithWidth(Math.Max(0, available.Width - left)));
        double height = Math.Max(side, text.DesiredSize.Height);
        if(!HasPicture) text.Measure(available);
        return new Size(text.DesiredSize.Width + (HasPicture ? left : 0), height);
    }

    protected override Size ArrangeOverride(Size final) {
        double side = Side * TextSizes.Growth, left = side + Gap * TextSizes.Growth;
        if(!HasPicture) left = 0;
        Control text = Children.Last();
        picture.Arrange(new Rect(0, Math.Round((final.Height - side) / 2), side, side));
        double height = text.DesiredSize.Height;
        text.Arrange(new Rect(left, Math.Round((final.Height - height) / 2),
                              Math.Max(0, final.Width - left), height));
        return final;
    }
}
