using AnikiVisualPackCreator.Localization;
using FlowDirection = System.Windows.FlowDirection; using FontFamily = System.Windows.Media.FontFamily; using Pen = System.Windows.Media.Pen;
using AnikiVisualPackCreator.Models;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnikiVisualPackCreator.Services;

public static class ImageRenderService
{
    private const double SoftAnikiSaturation = 0.25;
    private const double SoftAnikiBrightness = 0.98;
    private const double SoftAnikiContrast = 1.04;

    public static BitmapSource LoadBitmap(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }

    public static BitmapSource Render(BitmapSource source, int outputWidth, int outputHeight, VisualPackAssetState state)
    {
        if (outputWidth <= 0 || outputHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outputWidth));
        }

        var sourceWidth = Math.Max(1, source.PixelWidth);
        var sourceHeight = Math.Max(1, source.PixelHeight);
        var fillScale = Math.Max(outputWidth / (double)sourceWidth, outputHeight / (double)sourceHeight);
        var scale = fillScale * Math.Clamp(state.Zoom, 0.75, 2.0);
        var renderedWidth = sourceWidth * scale;
        var renderedHeight = sourceHeight * scale;

        var centeredX = (outputWidth - renderedWidth) / 2.0;
        var centeredY = (outputHeight - renderedHeight) / 2.0;
        var panTravelX = Math.Abs(outputWidth - renderedWidth) / 2.0;
        var panTravelY = Math.Abs(outputHeight - renderedHeight) / 2.0;
        var imageX = centeredX + Math.Clamp(state.PanX, -1.0, 1.0) * panTravelX;
        var imageY = centeredY + Math.Clamp(state.PanY, -1.0, 1.0) * panTravelY;

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.Black, null, new Rect(0, 0, outputWidth, outputHeight));
            if (state.FlipHorizontal)
                context.PushTransform(new ScaleTransform(-1, 1, imageX + renderedWidth / 2.0, 0));
            context.DrawImage(source, new Rect(imageX, imageY, renderedWidth, renderedHeight));
            if (state.FlipHorizontal)
                context.Pop();
        }

        var rendered = new RenderTargetBitmap(
            outputWidth,
            outputHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        rendered.Render(visual);
        rendered.Freeze();

        if (state.IsFinalAsset || string.Equals(state.FileName, "MainBackground.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return rendered;
        }

        return ApplyColorAdjustments(
            rendered,
            SoftAnikiSaturation,
            SoftAnikiBrightness,
            SoftAnikiContrast);
    }

    // No source is assigned to the asset: render only the interface, without
    // creating a fake source image or changing the project's export readiness.
    internal static BitmapSource? RenderInterfacePreview(string fileName, int width, int height, BitmapSource? homeProfileCard = null)
    {
        if (new[] { "FrameSettingsBackground.jpg", "StatView.jpg", "StoreView.jpg", "FriendsView.jpg", "NotificationView.jpg", "DownloadView.jpg", "WebBrowserView.jpg", "GameOptionsView.jpg", "Welcome.jpg", "MainBackground.jpg", "MediaView.jpg", "AchievementsView.jpg" }
            .Contains(fileName, StringComparer.OrdinalIgnoreCase))
            return CurrentVisualPackPreview.Render(null, fileName, width, height, homeProfileCard);
        if (fileName.Equals("Login.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("HomeProfileCard.jpg", StringComparison.OrdinalIgnoreCase))
            return RenderBannerPreview(null, width, height, fileName);
        return null;
    }

    public static BitmapSource RenderThemePreview(
        BitmapSource source,
        int outputWidth,
        int outputHeight,
        VisualPackAssetState state,
        bool applyThemeEffect,
        BitmapSource? homeProfileCard = null)
    {
        var renderedImage = Render(source, outputWidth, outputHeight, state);
        var fileName = state.FileName;

        if (!applyThemeEffect)
        {
            return renderedImage;
        }

        if (new[] { "FrameSettingsBackground.jpg", "StatView.jpg", "StoreView.jpg", "FriendsView.jpg", "NotificationView.jpg", "DownloadView.jpg", "WebBrowserView.jpg", "GameOptionsView.jpg", "Welcome.jpg", "MainBackground.jpg", "MediaView.jpg", "AchievementsView.jpg" }
            .Contains(fileName, StringComparer.OrdinalIgnoreCase))
            return CurrentVisualPackPreview.Render(renderedImage, fileName, outputWidth, outputHeight, homeProfileCard);

        if (fileName.Equals("Login.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("HomeProfileCard.jpg", StringComparison.OrdinalIgnoreCase))
            return RenderBannerPreview(renderedImage, outputWidth, outputHeight, fileName);

        if (string.Equals(fileName, "MainBackground.jpg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileName, "Login.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return renderedImage;
        }

        var background = IsMenuPreview(fileName)
            ? CreateDefaultOverlayMenuBrush()
            : CreateDefaultSecondaryViewBackgroundBrush();

        var imageOpacity = GetThemeImageOpacity(fileName);
        var opacityMask = CreateThemeOpacityMask(fileName);
        var bounds = new Rect(0, 0, outputWidth, outputHeight);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

        using (var context = visual.RenderOpen())
        {
            var framed = IsMenuPreview(fileName);
            // Rounded frame of the theme's menus and dialogs, in the pixels of the exported image
            var unit = outputWidth / (double)state.Definition.Width;
            var frame = new RectangleGeometry(bounds, 15 * unit, 15 * unit);
            if (framed)
            {
                context.PushClip(frame);
            }

            context.DrawRectangle(background, null, bounds);

            if (opacityMask is not null)
            {
                context.PushOpacityMask(opacityMask);
            }

            context.PushOpacity(imageOpacity);
            context.DrawImage(renderedImage, bounds);
            context.Pop();

            if (opacityMask is not null)
            {
                context.Pop();
            }

            if (fileName.Equals("MainMenu.jpg", StringComparison.OrdinalIgnoreCase) || fileName.Equals("MessageBox.jpg", StringComparison.OrdinalIgnoreCase))
            {
                CurrentVisualPackPreview.DrawMenuContent(context, fileName, outputWidth, outputHeight);
            }

            if (framed)
            {
                context.Pop();
                var line = 1.5 * unit;
                var border = new LinearGradientBrush(Color.FromRgb(0x76, 0x68, 0x50), Color.FromRgb(0x76, 0x68, 0x50), 90);
                context.DrawRoundedRectangle(null, new Pen(border, line),
                    new Rect(line / 2, line / 2, outputWidth - line, outputHeight - line), 15 * unit - line / 2, 15 * unit - line / 2);
            }
        }

        var preview = new RenderTargetBitmap(
            outputWidth,
            outputHeight,
            96,
            96,
            PixelFormats.Pbgra32);
        preview.Render(visual);
        preview.Freeze();
        return preview;
    }

    private static BitmapSource RenderBannerPreview(BitmapSource? image, int width, int height, string fileName)
    {
        if (fileName.Equals("Login.jpg", StringComparison.OrdinalIgnoreCase))
            return RenderLoginBannerPreview(image, width, height);
        const double designWidth = 1100.0;
        const double designHeight = 300.0;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(width/designWidth, height/designHeight));
            var bounds = new Rect(0,0,designWidth,designHeight);
            dc.PushClip(new RectangleGeometry(bounds,19,19));
            if(image != null) dc.DrawImage(image,bounds);
            var shade = new LinearGradientBrush { StartPoint=new Point(0,0),EndPoint=new Point(1,0) };
            foreach(var pair in new[]{(0.0,0xD8),(.38,0xB0),(.72,0x50),(1.0,0)})
                shade.GradientStops.Add(new GradientStop(Color.FromArgb((byte)pair.Item2,0,0,0),pair.Item1));
            dc.DrawRectangle(shade,null,bounds);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(61,30,29,28)),null,bounds);
            void Text(string value,double size,double x,double y,Brush? color=null,bool bold=false,double maxWidth=double.PositiveInfinity,bool alignRight=false)
            {
                var text=new FormattedText(CreatorPreviewText.Get(value),System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                    new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal),
                    size,color??Brushes.White,1);
                if (text.WidthIncludingTrailingWhitespace > maxWidth) text.SetFontSize(size * maxWidth / text.WidthIncludingTrailingWhitespace);
                dc.DrawText(text,new Point(alignRight ? x-text.WidthIncludingTrailingWhitespace : x,y));
            }
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(33,43,56)),new Pen(Brushes.LightGray,2),new Point(95,105),51,51);
            Text("G",38,80,77,Brushes.White,true);
            Text("Player",34,175,48,null,true);
            Text("Fighting fan",20,177,95,Brushes.LightGray);
            Text("Gamerscore  ·  60",17,177,135,Brushes.LightGray);
            Text("Total play time  ·  1d 11h",17,177,168,Brushes.LightGray);
            Text("Top platform · Steam",15,177,219,Brushes.LightGray);
            var labels=new[]{"Total Games","Installed","Favorite","Monthly play time","Played this month","Completed"};
            var values=new[]{"225","201","2","15 mn","2","0"};
            for(int i=0;i<6;i++)
            {
                var x=625+i%3*149;var y=38+i/3*112;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(100,44,42,40)),new Pen(new SolidColorBrush(Color.FromArgb(35,255,255,255)),1),new Rect(x,y,137,100),14,14);
                Text(labels[i],12,x+13,y+12,Brushes.LightGray,maxWidth:111);Text(values[i],27,x+13,y+40,null,true);
            }
            dc.Pop();
            dc.DrawRoundedRectangle(null,new Pen(new SolidColorBrush(Color.FromArgb(145,220,225,232)),2),bounds,18,18);
            dc.Pop();
        }
        var output=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        output.Render(visual);output.Freeze();return output;
    }

    // Same layout and crop as the Aniki Helper login card (590 x 185): what is visible here is visible in the theme.
    private static BitmapSource RenderLoginBannerPreview(BitmapSource? image, int width, int height)
    {
        const double designWidth = 590.0;
        const double designHeight = 185.0;
        var menuColor = Color.FromRgb(0x22, 0x20, 0x1E);
        var highlight = new SolidColorBrush(Color.FromRgb(0xD9, 0xBE, 0x8A));
        var bounds = new Rect(0, 0, designWidth, designHeight);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(width / designWidth, height / designHeight));
            dc.PushClip(new RectangleGeometry(bounds, 15, 15));
            dc.DrawRectangle(new SolidColorBrush(menuColor), null, bounds);
            if (image != null) dc.DrawImage(image, bounds);

            // Menu color on the left, clear on the right (opacity 0.85 in the theme)
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            foreach (var (offset, alpha) in new[] { (0.0, 1.0), (0.28, 1.0), (0.45, 0.69), (0.78, 0.0), (1.0, 0.0) })
                shade.GradientStops.Add(new GradientStop(
                    Color.FromArgb((byte)Math.Round(alpha * 0.85 * 255), menuColor.R, menuColor.G, menuColor.B), offset));
            dc.DrawRectangle(shade, null, bounds);

            FormattedText Label(string value, double size, Brush color, bool bold, double maxWidth)
            {
                var text = new FormattedText(CreatorPreviewText.Get(value), System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family, FontStyles.Normal,
                        bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, color, 1);
                if (text.WidthIncludingTrailingWhitespace > maxWidth)
                    text.SetFontSize(size * maxWidth / text.WidthIncludingTrailingWhitespace);
                return text;
            }

            var avatar = new Point(86, 92.5);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(24, 42, 62)), null, avatar, 56, 56);
            dc.PushClip(new EllipseGeometry(avatar, 56, 56));
            var silhouette = new SolidColorBrush(Color.FromRgb(166, 190, 214));
            dc.DrawEllipse(silhouette, null, new Point(86, 77), 19, 22);
            dc.DrawEllipse(silhouette, null, new Point(86, 134), 40, 34);
            dc.Pop();

            var name = Label("Player", 30, Brushes.White, false, 270);
            var state = Label("Active profile", 14, highlight, false, 270);
            var top = (designHeight - name.Height - 8 - state.Height) / 2.0;
            dc.DrawText(name, new Point(168, top));
            dc.DrawText(state, new Point(168, top + name.Height + 8));

            // Sign in pill, focused as when the login screen opens
            var caption = Label("Sign in", 16, new SolidColorBrush(menuColor), true, 140);
            var pillWidth = caption.WidthIncludingTrailingWhitespace + 55;
            var pill = new Rect(560 - pillWidth, 125, pillWidth, 36);
            var accent = Color.FromRgb(0xC9, 0xA9, 0x6A);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(204, accent.R, accent.G, accent.B)), null, pill, 18, 18);
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(accent), 2),
                new Rect(pill.X + 1, pill.Y + 1, pill.Width - 2, pill.Height - 2), 17, 17);
            var prompt = new Point(pill.X + 21, pill.Y + 18);
            dc.DrawEllipse(Brushes.White, null, prompt, 9, 9);
            var button = new FormattedText("A", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(AnikiVisualPackCreator.Infrastructure.UiFont.Family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                11, new SolidColorBrush(menuColor), 1);
            dc.DrawText(button, new Point(prompt.X - button.Width / 2, prompt.Y - button.Height / 2));
            dc.DrawText(caption, new Point(pill.X + 39, pill.Y + (36 - caption.Height) / 2));
            dc.Pop();

            var outline = new LinearGradientBrush(Color.FromRgb(0xF1, 0xE1, 0xC4), Color.FromRgb(0x9A, 0x7B, 0x4C), 0);
            dc.DrawRoundedRectangle(null, new Pen(outline, 3), new Rect(1.5, 1.5, designWidth - 3, designHeight - 3), 14, 14);
            dc.Pop();
        }

        var output = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        output.Render(visual);
        output.Freeze();
        return output;
    }

    private static bool IsMenuPreview(string fileName)
    {
        return fileName.Equals("MainMenu.jpg", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("SettingsBackground.jpg", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("FrameSettingsBackground.jpg", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("MessageBox.jpg", StringComparison.OrdinalIgnoreCase);
    }

    private static double GetThemeImageOpacity(string fileName)
    {
        if (fileName.Equals("FriendsView.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("AchievementsView.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return 0.20;
        }

        if (fileName.Equals("MediaView.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return 0.25;
        }

        // Menus and dialogs: same strength as the theme
        return IsMenuPreview(fileName) ? 0.10 : 0.15;
    }

    private static Brush CreateDefaultOverlayMenuBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x25, 0x24, 0x22), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x1D, 0x1B), 1.0));
        brush.Freeze();
        return brush;
    }

    private static Brush CreateDefaultSecondaryViewBackgroundBrush()
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.4),
            GradientOrigin = new Point(0.5, 0.4),
            RadiusX = 0.8,
            RadiusY = 0.9
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x25, 0x24, 0x24), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x1D, 0x1C), 0.7));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x17, 0x15, 0x14), 1.0));
        brush.Freeze();
        return brush;
    }

    private static Brush? CreateThemeOpacityMask(string fileName)
    {
        if (fileName.Equals("Welcome.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return CreateVerticalMask((0.0, 1.0), (0.90, 1.0), (1.0, 0.0));
        }

        if (fileName.Equals("StatView.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("MediaView.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return CreateVerticalMask((0.0, 1.0), (0.30, 0.5), (0.60, 0.5), (1.0, 1.0));
        }

        if (fileName.Equals("FriendsView.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("StoreView.jpg", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("MainMenu.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return CreateVerticalMask((0.0, 0.0), (0.10, 1.0), (0.90, 1.0), (1.0, 0.0));
        }

        if (fileName.Equals("AchievementsView.jpg", StringComparison.OrdinalIgnoreCase))
        {
            return CreateVerticalMask((0.0, 0.0), (0.15, 0.0), (0.35, 1.0), (0.85, 1.0), (1.0, 0.0));
        }

        return null;
    }

    private static Brush CreateVerticalMask(params (double Offset, double Opacity)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };

        foreach (var (offset, opacity) in stops)
        {
            var alpha = (byte)Math.Clamp(Math.Round(opacity * 255.0), 0.0, 255.0);
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, 255, 255, 255), offset));
        }

        brush.Freeze();
        return brush;
    }

    public static void EncodeJpeg(BitmapSource bitmap, Stream destination, int quality = 92)
    {
        var encoder = new JpegBitmapEncoder
        {
            QualityLevel = Math.Clamp(quality, 1, 100)
        };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        if (destination.CanSeek)
        {
            encoder.Save(destination);
            return;
        }

        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        buffer.Position = 0;
        buffer.CopyTo(destination);
    }

    private static BitmapSource ApplyColorAdjustments(
        BitmapSource source,
        double saturation,
        double brightness,
        double contrast)
    {
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        source.CopyPixels(pixels, stride, 0);

        saturation = Math.Clamp(saturation, 0.0, 1.5);
        brightness = Math.Clamp(brightness, 0.5, 1.5);
        contrast = Math.Clamp(contrast, 0.5, 1.5);

        for (var index = 0; index < pixels.Length; index += 4)
        {
            double blue = pixels[index];
            double green = pixels[index + 1];
            double red = pixels[index + 2];
            var gray = red * 0.2126 + green * 0.7152 + blue * 0.0722;

            var adjustedRed = AdjustChannel(red, gray, saturation, brightness, contrast);
            var adjustedGreen = AdjustChannel(green, gray, saturation, brightness, contrast);
            var adjustedBlue = AdjustChannel(blue, gray, saturation, brightness, contrast);

            pixels[index] = (byte)adjustedBlue;
            pixels[index + 1] = (byte)adjustedGreen;
            pixels[index + 2] = (byte)adjustedRed;
            pixels[index + 3] = 255;
        }

        var result = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        result.Freeze();
        return result;
    }

    private static int AdjustChannel(
        double channel,
        double gray,
        double saturation,
        double brightness,
        double contrast)
    {
        var adjusted = gray + (channel - gray) * saturation;
        adjusted = (adjusted - 127.5) * contrast + 127.5;
        adjusted *= brightness;
        return (int)Math.Clamp(Math.Round(adjusted), 0.0, 255.0);
    }
}

