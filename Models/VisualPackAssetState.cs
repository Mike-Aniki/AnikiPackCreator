using System.ComponentModel;
using AnikiVisualPackCreator.Services;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;

namespace AnikiVisualPackCreator.Models;

public sealed class VisualPackAssetState : INotifyPropertyChanged
{
    private string? sourcePath;
    private BitmapSource? listThumbnail;
    private bool thumbnailLoaded;
    private BitmapSource? reviewThumbnail;
    private bool reviewWillUpscale;
    private bool reviewDirty = true;
    private bool isFinalAsset;
    private bool flipHorizontal;
    private double zoom = 1.0;
    private double panX;
    private double panY;

    public VisualPackAssetState(VisualPackAssetDefinition definition)
    {
        Definition = definition;
    }

    public VisualPackAssetDefinition Definition { get; }
    public string FileName => Definition.FileName;
    public string DisplayName => Definition.DisplayName;
    public string DimensionText => Definition.DimensionText;
    public string Description => Definition.Description;

    public string? SourcePath
    {
        get => sourcePath;
        set
        {
            if (!string.Equals(sourcePath, value, StringComparison.Ordinal))
            {
                sourcePath = value;
                reviewDirty = true;
                listThumbnail = null;
                thumbnailLoaded = false;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ListThumbnail));
                OnPropertyChanged(nameof(IsReady));
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(SourceFileName));
            }
        }
    }

    public BitmapSource? ListThumbnail
    {
        get
        {
            if (!thumbnailLoaded)
            {
                thumbnailLoaded = true;
                if (IsReady)
                {
                    try
                    {
                        using var stream = new FileStream(SourcePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.DecodePixelWidth = 80;
                        bitmap.StreamSource = stream;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        listThumbnail = bitmap;
                    }
                    catch
                    {
                        listThumbnail = null;
                    }
                }
            }
            return listThumbnail;
        }
    }

    public void RefreshListThumbnail()
    {
        reviewDirty = true;
        listThumbnail = null;
        thumbnailLoaded = false;
        OnPropertyChanged(nameof(ListThumbnail));
    }

    public BitmapSource? ReviewThumbnail => reviewThumbnail;
    public bool ReviewWillUpscale => reviewWillUpscale;

    public void RefreshReviewThumbnail()
    {
        if (!reviewDirty) return;
        reviewDirty = false;
        reviewThumbnail = null;
        reviewWillUpscale = false;
        if (IsReady)
        {
            try
            {
                using var stream = new FileStream(SourcePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
                var frame = decoder.Frames[0];
                var sourceWidth = frame.PixelWidth;
                var sourceHeight = frame.PixelHeight;
                bool directExport = IsFinalAsset && Math.Abs(Zoom - 1.0) < 0.0001
                    && Math.Abs(PanX) < 0.0001 && Math.Abs(PanY) < 0.0001 && !FlipHorizontal;
                reviewWillUpscale = !directExport && Math.Max(Definition.Width / (double)sourceWidth,
                    Definition.Height / (double)sourceHeight) * Zoom > 1.0001;
                using var previewStream = new FileStream(SourcePath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                if (sourceWidth >= sourceHeight) bitmap.DecodePixelWidth = Math.Min(960, sourceWidth);
                else bitmap.DecodePixelHeight = Math.Min(960, sourceHeight);
                bitmap.StreamSource = previewStream;
                bitmap.EndInit();
                bitmap.Freeze();
                var ratio = 420.0 / Math.Max(Definition.Width, Definition.Height);
                reviewThumbnail = directExport ? bitmap : ImageRenderService.Render(bitmap,
                    Math.Max(1, (int)Math.Round(Definition.Width * ratio)),
                    Math.Max(1, (int)Math.Round(Definition.Height * ratio)), this);
            }
            catch
            {
                reviewThumbnail = null;
                reviewDirty = true;
            }
        }
        OnPropertyChanged(nameof(ReviewThumbnail));
        OnPropertyChanged(nameof(ReviewWillUpscale));
    }

    public bool IsFinalAsset { get => isFinalAsset; set => SetField(ref isFinalAsset, value); }
    public bool FlipHorizontal { get => flipHorizontal; set => SetField(ref flipHorizontal, value); }

    public bool IsReady => !string.IsNullOrWhiteSpace(SourcePath) && File.Exists(SourcePath);
    public string StatusText => IsReady ? Loc.Get("AssetReady") : Loc.Get("RedesignTodo");
    public string SourceFileName => IsReady
        ? VisualPackClipboardImages.IsClipboardImage(SourcePath)
            ? Loc.Get("VisualClipboardImage")
            : Path.GetFileName(SourcePath) ?? Loc.Get("NoSourceImageSelected")
        : Loc.Get("NoSourceImageSelected");

    public double Zoom
    {
        get => zoom;
        set => SetField(ref zoom, Math.Clamp(value, 0.75, 2.0));
    }

    public double PanX
    {
        get => panX;
        set => SetField(ref panX, Math.Clamp(value, -1.0, 1.0));
    }

    public double PanY
    {
        get => panY;
        set => SetField(ref panY, Math.Clamp(value, -1.0, 1.0));
    }

    public void ResetCrop()
    {
        Zoom = 1.0;
        PanX = 0.0;
        PanY = 0.0;
    }

    internal void ApplyImageFrom(VisualPackAssetState source, bool copyCrop)
    {
        SourcePath = source.SourcePath;
        IsFinalAsset = source.IsFinalAsset &&
            Definition.Width == source.Definition.Width && Definition.Height == source.Definition.Height;
        if (copyCrop)
        {
            Zoom = source.Zoom;
            PanX = source.PanX;
            PanY = source.PanY;
            FlipHorizontal = source.FlipHorizontal;
        }
        else
        {
            ResetCrop();
            FlipHorizontal = false;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        reviewDirty = true;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
