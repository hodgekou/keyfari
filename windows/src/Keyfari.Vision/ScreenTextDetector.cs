// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Keyfari.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Keyfari.Vision;

public static partial class ScreenTextDetector
{
    /// <summary>How long to wait before asking again for a recognizer after none could be created.</summary>
    private const long RetryMilliseconds = 30_000;

    private static readonly Lock engineGate = new();
    private static OcrEngine? engine;
    private static long lastFailure = long.MinValue;

    /// <summary>One recognition at a time: the engine is shared, and requests that queue up would only arrive late.</summary>
    private static readonly SemaphoreSlim recognition = new(1, 1);

    public static partial bool IsAvailable => Engine() is not null;

    public static partial Task WarmUpAsync() =>
        Task.Run(async () =>
        {
            if (Engine() is not { } ocr) return;
            // The first recognition loads the language model, which takes far longer than a hint mode
            // stays open, so a tiny image is recognized once ahead of the first real request.
            using var sample = new SoftwareBitmap(BitmapPixelFormat.Bgra8, 160, 48, BitmapAlphaMode.Premultiplied);
            await recognition.WaitAsync().ConfigureAwait(false);
            try
            {
                _ = await ocr.RecognizeAsync(sample);
            }
            catch (Exception)
            {
                // Warming up is only an optimisation; the real request reports nothing either way.
            }
            finally
            {
                recognition.Release();
            }
        });

    public static async partial Task<IReadOnlyList<TextRegion>> TextRegionsAsync(Rect region, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Engine() is not { } ocr) return [];

        var maxDimension = (int)Math.Min(OcrEngine.MaxImageDimension, int.MaxValue);
        var image = await Task.Run(() => ScreenCapture.Capture(region, maxDimension), cancellationToken).ConfigureAwait(false);
        if (image is null) return [];
        cancellationToken.ThrowIfCancellationRequested();

        OcrResult result;
        using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                   image.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Premultiplied))
        {
            await recognition.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Leaving the mode cancels the request, so abandoned recognitions do not pile up and slow the next one.
                result = await ocr.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                recognition.Release();
            }
        }
        cancellationToken.ThrowIfCancellationRequested();

        // Word boxes are in pixels of the image, which may be smaller than the region it shows.
        var scaleX = image.Source.Width / image.Width;
        var scaleY = image.Source.Height / image.Height;
        var regions = new List<TextRegion>(result.Lines.Count);
        foreach (var line in result.Lines)
        {
            if (line.Words.Count == 0) continue;
            Rect? box = null;
            foreach (var word in line.Words)
            {
                var bounds = word.BoundingRect;
                var frame = new Rect(
                    image.Source.X + bounds.X * scaleX,
                    image.Source.Y + bounds.Y * scaleY,
                    bounds.Width * scaleX,
                    bounds.Height * scaleY);
                box = box is { } union ? union.Union(frame) : frame;
            }
            var text = JoinWords(line.Words.Select(word => word.Text));
            if (text.Length == 0 || box is not { } lineFrame) continue;
            // One region per line, as Vision reports one observation per line on macOS.
            regions.Add(new TextRegion(text, lineFrame));
        }
        return regions;
    }

    private static OcrEngine? Engine()
    {
        lock (engineGate)
        {
            if (engine is not null) return engine;
            // Without a supported language nothing can be recognized. A language may be added while
            // the app runs, so the check is repeated now and then instead of only once.
            var now = Environment.TickCount64;
            if (lastFailure != long.MinValue && now - lastFailure < RetryMilliseconds) return null;
            try
            {
                engine = OcrEngine.TryCreateFromUserProfileLanguages();
            }
            catch (Exception)
            {
                // Editions without the media components may lack the OCR runtime entirely.
                engine = null;
            }
            if (engine is null) lastFailure = now;
            return engine;
        }
    }

    /// <summary>
    /// Joins the words of a line. Windows reports each Chinese or Japanese character as a word of its own
    /// and would put spaces between them; Vision on macOS does not, so no space goes between such characters.
    /// </summary>
    internal static string JoinWords(IEnumerable<string> words)
    {
        var builder = new StringBuilder();
        foreach (var word in words)
        {
            if (word.Length == 0) continue;
            if (builder.Length > 0 && !(IsUnspaced(builder[^1]) || IsUnspaced(word[0])))
            {
                builder.Append(' ');
            }
            builder.Append(word);
        }
        return builder.ToString();
    }

    /// <summary>Characters of scripts written without spaces between words, and their punctuation.</summary>
    private static bool IsUnspaced(char character) =>
        character is (>= '\u3000' and <= '\u30FF') // CJK punctuation, Hiragana, Katakana
            or (>= '\u3400' and <= '\u4DBF') // CJK Extension A
            or (>= '\u4E00' and <= '\u9FFF') // CJK Unified Ideographs
            or (>= '\uF900' and <= '\uFAFF') // CJK Compatibility Ideographs
            or (>= '\uFF00' and <= '\uFFEF'); // Full-width forms
}
