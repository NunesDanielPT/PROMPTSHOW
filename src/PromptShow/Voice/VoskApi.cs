using System;
using System.IO;
using System.Runtime.InteropServices;

namespace PromptShow.Voice
{
    /// <summary>
    /// Minimal binding to libvosk (Vosk 0.3.45, Apache-2.0). The DLLs are NOT shipped with PROMPTSHOW:
    /// they are downloaded only when the user turns voice following on, and loaded from %LOCALAPPDATA%\PromptShow\voice\lib.
    /// </summary>
    internal static unsafe class VoskApi
    {
        private static readonly object Gate = new();
        private static IntPtr _lib;

        private static delegate* unmanaged[Cdecl]<int, void> _setLogLevel;
        private static delegate* unmanaged[Cdecl]<byte*, IntPtr> _modelNew;
        private static delegate* unmanaged[Cdecl]<IntPtr, void> _modelFree;
        private static delegate* unmanaged[Cdecl]<IntPtr, byte*, int> _modelFindWord;
        private static delegate* unmanaged[Cdecl]<IntPtr, float, IntPtr> _recNew;
        private static delegate* unmanaged[Cdecl]<IntPtr, float, byte*, IntPtr> _recNewGrm;
        private static delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int> _accept;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr> _result;
        private static delegate* unmanaged[Cdecl]<IntPtr, IntPtr> _partial;
        private static delegate* unmanaged[Cdecl]<IntPtr, void> _recFree;

        public static string? Error { get; private set; }
        public static bool Loaded => _lib != IntPtr.Zero;

        public static bool Load(string libFolder)
        {
            lock (Gate)
            {
                if (_lib != IntPtr.Zero) return true;
                try
                {
                    // dependencies first, in order, so Windows finds them without touching PATH
                    foreach (var dep in new[] { "libwinpthread-1.dll", "libgcc_s_seh-1.dll", "libstdc++-6.dll" })
                    {
                        var p = Path.Combine(libFolder, dep);
                        if (File.Exists(p)) NativeLibrary.TryLoad(p, out _);
                    }
                    var main = Path.Combine(libFolder, "libvosk.dll");
                    if (!NativeLibrary.TryLoad(main, out _lib))
                    {
                        Error = Loc.L("Não foi possível carregar o motor de voz (libvosk.dll).", "Could not load the voice engine (libvosk.dll).");
                        return false;
                    }
                    _setLogLevel = (delegate* unmanaged[Cdecl]<int, void>)NativeLibrary.GetExport(_lib, "vosk_set_log_level");
                    _modelNew = (delegate* unmanaged[Cdecl]<byte*, IntPtr>)NativeLibrary.GetExport(_lib, "vosk_model_new");
                    _modelFree = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(_lib, "vosk_model_free");
                    _modelFindWord = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int>)NativeLibrary.GetExport(_lib, "vosk_model_find_word");
                    _recNew = (delegate* unmanaged[Cdecl]<IntPtr, float, IntPtr>)NativeLibrary.GetExport(_lib, "vosk_recognizer_new");
                    _recNewGrm = (delegate* unmanaged[Cdecl]<IntPtr, float, byte*, IntPtr>)NativeLibrary.GetExport(_lib, "vosk_recognizer_new_grm");
                    _accept = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int>)NativeLibrary.GetExport(_lib, "vosk_recognizer_accept_waveform");
                    _result = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(_lib, "vosk_recognizer_result");
                    _partial = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)NativeLibrary.GetExport(_lib, "vosk_recognizer_partial_result");
                    _recFree = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(_lib, "vosk_recognizer_free");
                    _setLogLevel(-1);
                    return true;
                }
                catch (Exception ex)
                {
                    Error = Loc.L("Erro no motor de voz: ", "Voice engine error: ") + ex.Message;
                    _lib = IntPtr.Zero;
                    return false;
                }
            }
        }

        private static byte[] Utf8(string s)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(s);
            Array.Resize(ref b, b.Length + 1);
            return b;
        }

        public static IntPtr ModelNew(string path)
        {
            var b = Utf8(path);
            fixed (byte* p = b) return _modelNew(p);
        }

        public static void ModelFree(IntPtr m) { if (m != IntPtr.Zero) _modelFree(m); }

        public static bool ModelHasWord(IntPtr m, string word)
        {
            var b = Utf8(word);
            fixed (byte* p = b) return _modelFindWord(m, p) >= 0;
        }

        public static IntPtr RecognizerNew(IntPtr model, float rate, string? grammarJson)
        {
            if (grammarJson == null) return _recNew(model, rate);
            var b = Utf8(grammarJson);
            fixed (byte* p = b) return _recNewGrm(model, rate, p);
        }

        public static void RecognizerFree(IntPtr r) { if (r != IntPtr.Zero) _recFree(r); }

        /// <summary>Feeds 16-bit PCM. Returns true when a final result is ready.</summary>
        public static bool Accept(IntPtr r, byte[] data, int length)
        {
            fixed (byte* p = data) return _accept(r, p, length) != 0;
        }

        public static string Result(IntPtr r) => Marshal.PtrToStringUTF8(_result(r)) ?? "{}";
        public static string Partial(IntPtr r) => Marshal.PtrToStringUTF8(_partial(r)) ?? "{}";
    }
}
