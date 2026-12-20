using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace PromptShow.Output
{
    /// <summary>
    /// Hand-declared COM interfaces from the Blackmagic DeckLink SDK 12 (DeckLinkAPI.idl), only the parts PROMPTSHOW uses.
    /// Vtable order matters: every method up to the last one we call is declared, in IDL order.
    /// Works with Blackmagic Desktop Video 12 or later. Blackmagic Design and DeckLink are trademarks of Blackmagic Design Pty. Ltd.
    /// </summary>
    public static class DeckLinkInterop
    {
        public static readonly Guid CLSID_CDeckLinkIterator = new("BA6C6F44-6DA5-4DCE-94AA-EE2D1372A676");

        public const uint bmdFormat8BitBGRA = 0x42475241;
        public const uint bmdVideoOutputFlagDefault = 0;
        public const uint bmdFrameFlagDefault = 0;

        public sealed record Mode(string Code, string Label, int Width, int Height, long Duration, long TimeScale);

        public static readonly Mode[] Modes =
        {
            new("Hp25", "1080p25", 1920, 1080, 1000, 25000),
            new("Hp29", "1080p29.97", 1920, 1080, 1001, 30000),
            new("Hp30", "1080p30", 1920, 1080, 1000, 30000),
            new("Hp50", "1080p50", 1920, 1080, 1000, 50000),
            new("Hp59", "1080p59.94", 1920, 1080, 1001, 60000),
            new("Hp60", "1080p60", 1920, 1080, 1000, 60000),
            new("Hi50", "1080i50", 1920, 1080, 1000, 25000),
            new("Hi59", "1080i59.94", 1920, 1080, 1001, 30000),
            new("hp50", "720p50", 1280, 720, 1000, 50000),
            new("hp59", "720p59.94", 1280, 720, 1001, 60000),
            new("4k25", "2160p25", 3840, 2160, 1000, 25000),
            new("4k30", "2160p30", 3840, 2160, 1000, 30000),
            new("4k50", "2160p50", 3840, 2160, 1000, 50000),
        };

        public static Mode FindMode(string? code)
        {
            foreach (var m in Modes) if (m.Code == code) return m;
            return Modes[3];
        }

        public static uint ModeValue(string code) =>
            code.Length == 4 ? (uint)(code[0] << 24 | code[1] << 16 | code[2] << 8 | code[3]) : 0;

        [ComImport, Guid("50FB36CD-3063-4B73-BDBB-958087F2D8BA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLinkIterator
        {
            [PreserveSig] int Next([MarshalAs(UnmanagedType.Interface)] out IDeckLink deckLink);
        }

        [ComImport, Guid("C418FBDD-0587-48ED-8FE5-640F0A14AF91"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLink
        {
            [PreserveSig] int GetModelName([MarshalAs(UnmanagedType.BStr)] out string name);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.BStr)] out string name);
        }

        [ComImport, Guid("3F716FE0-F023-4111-BE5D-EF4414C05B17"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLinkVideoFrame
        {
            [PreserveSig] int GetWidth();
            [PreserveSig] int GetHeight();
            [PreserveSig] int GetRowBytes();
            [PreserveSig] uint GetPixelFormat();
            [PreserveSig] uint GetFlags();
            [PreserveSig] int GetBytes(out IntPtr buffer);
        }

        [ComImport, Guid("69E2639F-40DA-4E19-B6F2-20ACE815C390"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLinkMutableVideoFrame
        {
            [PreserveSig] int GetWidth();
            [PreserveSig] int GetHeight();
            [PreserveSig] int GetRowBytes();
            [PreserveSig] uint GetPixelFormat();
            [PreserveSig] uint GetFlags();
            [PreserveSig] int GetBytes(out IntPtr buffer);
        }

        [ComImport, ComVisible(true), Guid("20AA5225-1958-47CB-820B-80A8D521A6EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLinkVideoOutputCallback
        {
            [PreserveSig] int ScheduledFrameCompleted(IntPtr completedFrame, uint result);
            [PreserveSig] int ScheduledPlaybackHasStopped();
        }

        [ComImport, Guid("BE2D9020-461E-442F-84B7-E949CB953B9D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IDeckLinkOutput
        {
            [PreserveSig] int DoesSupportVideoMode(uint connection, uint requestedMode, uint requestedPixelFormat, uint conversionMode, uint flags, out uint actualMode, out int supported);
            [PreserveSig] int GetDisplayMode(uint displayMode, out IntPtr resultDisplayMode);
            [PreserveSig] int GetDisplayModeIterator(out IntPtr iterator);
            [PreserveSig] int SetScreenPreviewCallback(IntPtr previewCallback);
            [PreserveSig] int EnableVideoOutput(uint displayMode, uint flags);
            [PreserveSig] int DisableVideoOutput();
            [PreserveSig] int SetVideoOutputFrameMemoryAllocator(IntPtr allocator);
            [PreserveSig] int CreateVideoFrame(int width, int height, int rowBytes, uint pixelFormat, uint flags, [MarshalAs(UnmanagedType.Interface)] out IDeckLinkMutableVideoFrame outFrame);
            [PreserveSig] int CreateAncillaryData(uint pixelFormat, out IntPtr outBuffer);
            [PreserveSig] int DisplayVideoFrameSync([MarshalAs(UnmanagedType.Interface)] IDeckLinkMutableVideoFrame frame);
            [PreserveSig] int ScheduleVideoFrame([MarshalAs(UnmanagedType.Interface)] IDeckLinkMutableVideoFrame frame, long displayTime, long displayDuration, long timeScale);
            [PreserveSig] int SetScheduledFrameCompletionCallback([MarshalAs(UnmanagedType.Interface)] IDeckLinkVideoOutputCallback? callback);
            [PreserveSig] int GetBufferedVideoFrameCount(out uint count);
            [PreserveSig] int EnableAudioOutput(uint sampleRate, uint sampleType, uint channelCount, uint streamType);
            [PreserveSig] int DisableAudioOutput();
            [PreserveSig] int WriteAudioSamplesSync(IntPtr buffer, uint sampleFrameCount, out uint written);
            [PreserveSig] int BeginAudioPreroll();
            [PreserveSig] int EndAudioPreroll();
            [PreserveSig] int ScheduleAudioSamples(IntPtr buffer, uint sampleFrameCount, long streamTime, long timeScale, out uint written);
            [PreserveSig] int GetBufferedAudioSampleFrameCount(out uint count);
            [PreserveSig] int FlushBufferedAudioSamples();
            [PreserveSig] int SetAudioCallback(IntPtr callback);
            [PreserveSig] int StartScheduledPlayback(long playbackStartTime, long timeScale, double playbackSpeed);
            [PreserveSig] int StopScheduledPlayback(long stopPlaybackAtTime, out long actualStopTime, long timeScale);
        }

        public static IDeckLinkIterator? CreateIterator()
        {
            try
            {
                var t = Type.GetTypeFromCLSID(CLSID_CDeckLinkIterator, false);
                if (t == null) return null;
                return Activator.CreateInstance(t) as IDeckLinkIterator;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Lists the display names of DeckLink devices that have outputs. Runs on its own MTA thread.</summary>
        public static List<string> ListDevices()
        {
            var list = new List<string>();
            var th = new Thread(() =>
            {
                try
                {
                    var it = CreateIterator();
                    if (it == null) return;
                    while (it.Next(out var dl) == 0 && dl != null)
                    {
                        try
                        {
                            if (dl is IDeckLinkOutput)
                            {
                                dl.GetDisplayName(out var name);
                                list.Add(string.IsNullOrEmpty(name) ? "DeckLink" : name);
                            }
                        }
                        finally { Marshal.ReleaseComObject(dl); }
                    }
                    Marshal.ReleaseComObject(it);
                }
                catch { }
            });
            th.SetApartmentState(ApartmentState.MTA);
            th.IsBackground = true;
            th.Start();
            th.Join(5000);
            return list;
        }
    }
}
