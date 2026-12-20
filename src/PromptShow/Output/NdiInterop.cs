using System;
using System.IO;
using System.Runtime.InteropServices;

namespace PromptShow.Output
{
    /// <summary>
    /// Minimal NDI sender binding. The NDI runtime (free, from ndi.video) is loaded dynamically,
    /// so PROMPTSHOW runs fine on machines without NDI. NDI® is a registered trademark of Vizrt NDI AB.
    /// </summary>
    internal static unsafe class NdiInterop
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SendCreate
        {
            public IntPtr p_ndi_name;
            public IntPtr p_groups;
            public byte clock_video;
            public byte clock_audio;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct VideoFrameV2
        {
            public int xres;
            public int yres;
            public int FourCC;
            public int frame_rate_N;
            public int frame_rate_D;
            public float picture_aspect_ratio;
            public int frame_format_type;
            public long timecode;
            public IntPtr p_data;
            public int line_stride_in_bytes;
            public IntPtr p_metadata;
            public long timestamp;
        }

        public const int FourCC_BGRA = 'B' | ('G' << 8) | ('R' << 16) | ('A' << 24);
        public const int FrameFormatProgressive = 1;
        public const long TimecodeSynthesize = long.MaxValue;

        private static readonly object Gate = new();
        private static bool _tried;
        private static IntPtr _lib;
        private static delegate* unmanaged[Cdecl]<byte> _initialize;
        private static delegate* unmanaged[Cdecl]<SendCreate*, IntPtr> _sendCreate;
        private static delegate* unmanaged[Cdecl]<IntPtr, VideoFrameV2*, void> _sendVideo;
        private static delegate* unmanaged[Cdecl]<IntPtr, void> _sendDestroy;

        public static string? LoadError { get; private set; }
        public static bool IsAvailable => _lib != IntPtr.Zero && _sendCreate != null;

        public static bool EnsureLoaded()
        {
            lock (Gate)
            {
                if (_tried) return IsAvailable;
                _tried = true;
                try
                {
                    const string dll = "Processing.NDI.Lib.x64.dll";
                    string[] envs = { "NDI_RUNTIME_DIR_V6", "NDI_RUNTIME_DIR_V5", "NDI_RUNTIME_DIR_V4" };
                    foreach (var env in envs)
                    {
                        var dir = Environment.GetEnvironmentVariable(env);
                        if (string.IsNullOrEmpty(dir)) continue;
                        var path = Path.Combine(dir, dll);
                        if (File.Exists(path) && NativeLibrary.TryLoad(path, out _lib)) break;
                    }
                    if (_lib == IntPtr.Zero)
                    {
                        var local = Path.Combine(AppContext.BaseDirectory, dll);
                        if (!NativeLibrary.TryLoad(local, out _lib)) NativeLibrary.TryLoad(dll, out _lib);
                    }
                    if (_lib == IntPtr.Zero)
                    {
                        LoadError = Loc.L("NDI Runtime não encontrado. Instale o NDI Runtime/Tools (ndi.video).", "NDI Runtime not found. Install the NDI Runtime/Tools (ndi.video).");
                        return false;
                    }
                    _initialize = (delegate* unmanaged[Cdecl]<byte>)NativeLibrary.GetExport(_lib, "NDIlib_initialize");
                    _sendCreate = (delegate* unmanaged[Cdecl]<SendCreate*, IntPtr>)NativeLibrary.GetExport(_lib, "NDIlib_send_create");
                    _sendVideo = (delegate* unmanaged[Cdecl]<IntPtr, VideoFrameV2*, void>)NativeLibrary.GetExport(_lib, "NDIlib_send_send_video_v2");
                    _sendDestroy = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(_lib, "NDIlib_send_destroy");
                    if (_initialize() == 0)
                    {
                        LoadError = Loc.L("O NDI não suporta este processador.", "NDI does not support this processor.");
                        _lib = IntPtr.Zero;
                        return false;
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    LoadError = Loc.L("Erro ao carregar NDI: ", "Error loading NDI: ") + ex.Message;
                    _lib = IntPtr.Zero;
                    return false;
                }
            }
        }

        public static IntPtr CreateSender(string name, out IntPtr namePtr)
        {
            namePtr = Marshal.StringToCoTaskMemUTF8(name);
            var c = new SendCreate { p_ndi_name = namePtr, p_groups = IntPtr.Zero, clock_video = 1, clock_audio = 0 };
            return _sendCreate(&c);
        }

        public static void SendVideo(IntPtr sender, VideoFrameV2* frame) => _sendVideo(sender, frame);

        public static void Destroy(IntPtr sender)
        {
            if (sender != IntPtr.Zero) _sendDestroy(sender);
        }
    }
}
