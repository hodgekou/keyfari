// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;

namespace Keyfari.Vision;

public sealed partial class IcuTransliterator
{
    /// <summary>Longer text gets no romanization: search compares short names, and ICU's work grows with the length.</summary>
    internal const int MaxLength = 4096;

    public partial string? ToLatin(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0) return "";
        if (text.Length > MaxLength) return null;
        return Icu.Transliterate(text);
    }
}

/// <summary>
/// The transliterator of the ICU that Windows ships, loaded on first use. Every call is guarded:
/// when the library, an export or the transform data is missing, romanization is simply unavailable.
/// </summary>
internal static unsafe class Icu
{
    /// <summary>
    /// Romanizes any script, then drops diacritics and folds the rest to ASCII: the counterpart of
    /// <c>toLatin</c> followed by <c>stripDiacritics</c> on macOS. Chinese comes out as one pinyin syllable
    /// per character, separated by spaces. The second ID is the literal macOS pair, in case the
    /// Latin-ASCII rules are not in the system's ICU data.
    /// </summary>
    private static readonly string[] TransformIds =
    [
        "Any-Latin; Latin-ASCII",
        "Any-Latin; NFD; [:Nonspacing Mark:] Remove; NFC",
    ];

    private const int UTransForward = 0;
    private const int UBufferOverflowError = 15;

    private static readonly Lock gate = new();
    private static bool loaded;
    private static nint transliterator;
    private static delegate* unmanaged[Cdecl]<nint, char*, int*, int, int, int*, int*, void> transUChars;

    /// <summary>Mirrors ICU's <c>UParseError</c>; only filled in, never read.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct UParseError
    {
        public int Line;
        public int Offset;
        public fixed char PreContext[16];
        public fixed char PostContext[16];
    }

    public static string? Transliterate(string text)
    {
        // A transliterator keeps internal state while it works, so one call runs at a time.
        lock (gate)
        {
            if (!EnsureLoaded()) return null;

            // Romanization grows text: a Chinese character becomes a syllable of up to six letters and a space.
            var capacity = Math.Max(64, text.Length * 8);
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var buffer = new char[capacity];
                text.CopyTo(buffer);
                var length = text.Length;
                var limit = text.Length;
                var status = 0;
                fixed (char* pointer = buffer)
                {
                    transUChars(transliterator, pointer, &length, capacity, 0, &limit, &status);
                }
                if (status == UBufferOverflowError)
                {
                    // ICU reports the length it needed; the buffer's contents are undefined, so it starts over.
                    capacity = Math.Max(capacity * 2, length + 16);
                    continue;
                }
                // Positive codes are errors; negative ones are warnings, such as a result without a terminator.
                if (status > 0 || length < 0 || length > capacity) return null;
                return new string(buffer, 0, length);
            }
            return null;
        }
    }

    private static bool EnsureLoaded()
    {
        if (loaded) return transliterator != 0;
        loaded = true;
        try
        {
            // Only the copy in System32 counts; a DLL of the same name next to the app must not be loaded.
            // icu.dll exists from Windows 10 1903 on and exports the C API without version suffixes.
            if (!NativeLibrary.TryLoad("icu.dll", typeof(Icu).Assembly, DllImportSearchPath.System32, out var library))
            {
                return false;
            }
            if (!NativeLibrary.TryGetExport(library, "utrans_openU", out var openExport)
                || !NativeLibrary.TryGetExport(library, "utrans_transUChars", out var transExport))
            {
                NativeLibrary.Free(library);
                return false;
            }
            var openU = (delegate* unmanaged[Cdecl]<char*, int, int, char*, int, UParseError*, int*, nint>)openExport;
            foreach (var id in TransformIds)
            {
                var status = 0;
                var parseError = default(UParseError);
                nint handle;
                fixed (char* idPointer = id)
                {
                    handle = openU(idPointer, id.Length, UTransForward, null, -1, &parseError, &status);
                }
                if (status <= 0 && handle != 0)
                {
                    transliterator = handle;
                    transUChars = (delegate* unmanaged[Cdecl]<nint, char*, int*, int, int, int*, int*, void>)transExport;
                    // The library stays loaded, and the transliterator open, for the life of the process.
                    return true;
                }
            }
            NativeLibrary.Free(library);
            return false;
        }
        catch (Exception)
        {
            // A missing or incompatible library must never take search down with it.
            transliterator = 0;
            return false;
        }
    }
}
