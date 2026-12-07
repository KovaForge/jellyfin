using System;
using MediaBrowser.Model.Drawing;
using SkiaSharp;

namespace Jellyfin.Drawing.Skia;

/// <summary>
/// Static helper class for drawing concise top-right badge pills on posters.
/// </summary>
public static class BadgeIndicator
{
    /// <summary>
    /// Draws a high-contrast pill badge in the top-right corner of the canvas.
    /// </summary>
    /// <param name="canvas">The target canvas.</param>
    /// <param name="imageSize">The target image dimensions.</param>
    /// <param name="badgeText">The text to render inside the badge.</param>
    public static void DrawBadge(SKCanvas canvas, ImageDimensions imageSize, string badgeText)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        if (string.IsNullOrWhiteSpace(badgeText) || imageSize.Width <= 0 || imageSize.Height <= 0)
        {
            return;
        }

        var text = badgeText.Trim();
        var typeface = SkiaEncoder.DefaultTypeFace
            ?? SkiaEncoder.GetFontForCharacter("A")
            ?? SKTypeface.Default;

        var margin = MathF.Max(6f, imageSize.Width * 0.04f);
        var fontSize = Math.Clamp(imageSize.Width * 0.09f, 11f, 76f);
        var maxPillWidth = imageSize.Width * 0.72f;

        using var font = new SKFont(typeface, fontSize);
        var textWidth = font.MeasureText(text);
        var padX = fontSize * 0.45f;
        var pillWidth = textWidth + (padX * 2f);

        if (pillWidth > maxPillWidth && pillWidth > 0)
        {
            var scale = maxPillWidth / pillWidth;
            fontSize = MathF.Max(9f, fontSize * scale);
            font.Size = fontSize;
            textWidth = font.MeasureText(text);
            padX = fontSize * 0.45f;
            pillWidth = MathF.Min(maxPillWidth, textWidth + (padX * 2f));
        }

        var padY = fontSize * 0.28f;
        var pillHeight = fontSize + (padY * 2f);
        var cornerRadius = pillHeight * 0.30f;

        var right = imageSize.Width - margin;
        var left = MathF.Max(margin, right - pillWidth);
        var top = margin;
        var bottom = MathF.Min(imageSize.Height - margin, top + pillHeight);
        var pillRect = new SKRect(left, top, right, bottom);

        using var fillPaint = new SKPaint
        {
            Color = new SKColor(16, 20, 28, 224),
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        using var borderPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 95),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = MathF.Max(1f, imageSize.Width * 0.004f),
            IsAntialias = true
        };

        using var textPaint = new SKPaint
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        canvas.DrawRoundRect(pillRect, cornerRadius, cornerRadius, fillPaint);
        canvas.DrawRoundRect(pillRect, cornerRadius, cornerRadius, borderPaint);

        var metrics = font.Metrics;
        var textX = pillRect.Left + ((pillRect.Width - textWidth) / 2f);
        var baselineY = pillRect.MidY - ((metrics.Ascent + metrics.Descent) / 2f);
        canvas.DrawText(text, textX, baselineY, SKTextAlign.Left, font, textPaint);
    }
}
