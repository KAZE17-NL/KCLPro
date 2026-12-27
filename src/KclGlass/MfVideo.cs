using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KclGlass;

/// <summary>
/// Media Foundation video decoder used for video wallpapers on systems without
/// Windows Media Player (WPF MediaPlayer needs wmp.dll). Uses IMFSourceReader with
/// video processing enabled and RGB32 output, paced on a background thread.
/// </summary>
internal sealed class MfVideoSession
{
    private const uint MF_VERSION = 0x00020070;
    private const uint FirstVideoStream = 0xFFFFFFFC;
    private const uint AllStreams = 0xFFFFFFFE;
    private const uint EndOfStream = 0x00000002;

    private static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    private static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
    private static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00aa00389b71");

    private readonly string _path;
    private readonly ManualResetEventSlim _resume = new ManualResetEventSlim(true);
    private volatile bool _stop;
    private volatile bool _paused;
    private volatile bool _firstFrame = true;
    private Thread _thread;

    public static bool IsSupported
    {
        get
        {
            try
            {
                string sys = Environment.SystemDirectory;
                return File.Exists(Path.Combine(sys, "mfplat.dll")) && File.Exists(Path.Combine(sys, "mfreadwrite.dll"));
            }
            catch
            {
                return false;
            }
        }
    }

    public MfVideoSession(string path, bool paused)
    {
        _path = path;
        _paused = paused;
        if (paused)
        {
            _resume.Reset();
        }
    }

    public void Start(Action<BitmapSource> onFrame, Action<string> onError, Action onEnded)
    {
        _thread = new Thread(new ThreadStart(delegate
        {
            Run(onFrame, onError, onEnded);
        }))
        {
            IsBackground = true,
            Name = "KclMfVideo"
        };
        _thread.Start();
    }

    public void SetPaused(bool paused)
    {
        if (paused == _paused)
        {
            return;
        }
        _paused = paused;
        if (paused)
        {
            _resume.Reset();
        }
        else
        {
            _resume.Set();
        }
    }

    public void Stop()
    {
        _stop = true;
        _resume.Set();
        Thread t = _thread;
        if (t != null && t.IsAlive && t != Thread.CurrentThread)
        {
            try { t.Join(700); } catch { }
        }
    }

    private void Run(Action<BitmapSource> onFrame, Action<string> onError, Action onEnded)
    {
        int startupHr = MFStartup(MF_VERSION, 0);
        if (startupHr != 0)
        {
            onError("MFStartup 0x" + startupHr.ToString("X8"));
            return;
        }
        try
        {
            // Loop the wallpaper by reopening the source reader at every EOS.
            // Seeking a Media Foundation reader back to zero is unreliable for
            // some H.264 files (it can stay in EOS and freeze on the last frame),
            // whereas a fresh reader always restarts playback cleanly.
            while (!_stop)
            {
                bool reachedEos = false;
                try
                {
                    reachedEos = RunCycle(onFrame, onError);
                }
                catch (Exception ex)
                {
                    onError(ex.Message);
                    break;
                }
                if (_stop || !reachedEos)
                {
                    break;
                }
                Thread.Sleep(20);
            }
        }
        finally
        {
            try { MFShutdown(); } catch { }
            try { onEnded(); } catch { }
        }
    }

    private bool RunCycle(Action<BitmapSource> onFrame, Action<string> onError)
    {
        IMFSourceReader reader = null;
        IMFAttributes attrs = null;
        try
        {
            attrs = CreateReaderAttributes();
            int hr = MFCreateSourceReaderFromURL(_path, attrs, out reader);
            if (hr != 0 || reader == null)
            {
                onError("MFCreateSourceReaderFromURL 0x" + hr.ToString("X8"));
                return false;
            }
            try { reader.SetStreamSelection(AllStreams, 0); } catch { }
            try { reader.SetStreamSelection(FirstVideoStream, 1); } catch { }

            int outW = 0;
            int outH = 0;
            int outStride = 0;
            hr = SelectRgb32(reader, out outW, out outH, out outStride);
            if (hr != 0)
            {
                onError("SetCurrentMediaType(RGB32) 0x" + hr.ToString("X8"));
                return false;
            }
            if (outW < 2 || outH < 2)
            {
                onError("MF video has invalid frame size " + outW + "x" + outH);
                return false;
            }
            int srcW = outW;
            int srcH = outH;
            // Scale down to at most 800px wide so WPF bitmap uploads and backdrop
            // snapshots stay light while remaining sharp for the 819px window.
            int maxSide = 800;
            double scale = 1.0;
            if (outW > maxSide)
            {
                scale = (double)maxSide / outW;
            }
            if (outH * scale > 800.0)
            {
                scale = Math.Min(scale, 800.0 / outH);
            }
            int w = Math.Max(2, (int)Math.Round(outW * scale));
            int h = Math.Max(2, (int)Math.Round(outH * scale));
            outW = w;
            outH = h;
            int stride = outW * 4;
            byte[] pixels = new byte[stride * outH];
            byte[] source = null;
            Stopwatch clock = Stopwatch.StartNew();
            long baseTs = -1;
            bool reported = false;
            while (!_stop)
            {
                if (!_firstFrame && _paused)
                {
                    _resume.Wait(150);
                    if (_stop)
                    {
                        break;
                    }
                    if (_paused)
                    {
                        continue;
                    }
                    clock.Restart();
                    baseTs = -1;
                    continue;
                }
                hr = reader.ReadSample(FirstVideoStream, 0, out _, out uint flags, out long ts, out IMFSample sample);
                if (hr != 0)
                {
                    onError("ReadSample 0x" + hr.ToString("X8"));
                    return false;
                }
                if (sample == null)
                {
                    if ((flags & EndOfStream) != 0)
                    {
                        return true;
                    }
                    continue;
                }
                try
                {
                    IMFSample s = sample;
                    hr = s.ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
                    if (hr != 0 || buffer == null)
                    {
                        onError("ConvertToContiguousBuffer 0x" + hr.ToString("X8"));
                        return false;
                    }
                    try
                    {
                        IntPtr srcPtr;
                        int lockHr = buffer.Lock(out srcPtr, out uint maxLen, out uint curLen);
                        if (lockHr != 0)
                        {
                            onError("IMFMediaBuffer.Lock 0x" + lockHr.ToString("X8"));
                            return false;
                        }
                        try
                        {
                            int srcCopyStride = Math.Abs(outStride) >= srcW * 4 ? Math.Abs(outStride) : Math.Max(srcW * 4, (int)(curLen / (uint)Math.Max(1, srcH)));
                            bool bottomUp = outStride < 0;
                            int bytesPerRow = Math.Max(4, srcCopyStride);
                            int actualSrcW = Math.Max(1, bytesPerRow / 4);
                            int availRows = (int)(curLen / (uint)bytesPerRow);
                            int srcRows = Math.Max(2, Math.Min(srcH, Math.Max(2, availRows)));
                            if (source == null || source.Length < (int)curLen)
                            {
                                source = new byte[curLen];
                            }
                            Marshal.Copy(srcPtr, source, 0, (int)Math.Min(curLen, (uint)source.Length));
                            if (outW == actualSrcW && availRows >= outH && curLen >= (uint)(stride * outH))
                            {
                                Buffer.BlockCopy(source, 0, pixels, 0, stride * outH);
                            }
                            else
                            {
                                // Bilinear downsample from the source frame. MF pads 1080-line
                                // H.264 frames to 1088 rows, so row pitch must come from
                                // MF_MT_DEFAULT_STRIDE instead of curLen / srcH (which shears
                                // every scanline on non-16-aligned heights).
                                for (int y = 0; y < outH; y++)
                                {
                                    double fy = (y + 0.5) * srcH / outH - 0.5;
                                    int y0 = Math.Max(0, Math.Min(srcRows - 1, (int)Math.Floor(fy)));
                                    int y1 = Math.Max(0, Math.Min(srcRows - 1, y0 + 1));
                                    double ty = Math.Max(0.0, Math.Min(1.0, fy - y0));
                                    int dstRow = y * stride;
                                    int r0 = (bottomUp ? (availRows - 1 - y0) : y0) * bytesPerRow;
                                    int r1 = (bottomUp ? (availRows - 1 - y1) : y1) * bytesPerRow;
                                    for (int x = 0; x < outW; x++)
                                    {
                                        double fx = (x + 0.5) * srcW / outW - 0.5;
                                        int x0 = Math.Max(0, Math.Min(srcW - 1, (int)Math.Floor(fx)));
                                        int x1 = Math.Max(0, Math.Min(srcW - 1, x0 + 1));
                                        double tx = Math.Max(0.0, Math.Min(1.0, fx - x0));
                                        int i00 = r0 + x0 * 4;
                                        int i10 = r0 + x1 * 4;
                                        int i01 = r1 + x0 * 4;
                                        int i11 = r1 + x1 * 4;
                                        int di = dstRow + x * 4;
                                        for (int c = 0; c < 3; c++)
                                        {
                                            double top = source[i00 + c] * (1.0 - tx) + source[i10 + c] * tx;
                                            double bot = source[i01 + c] * (1.0 - tx) + source[i11 + c] * tx;
                                            pixels[di + c] = (byte)Math.Max(0.0, Math.Min(255.0, top * (1.0 - ty) + bot * ty + 0.5));
                                        }
                                        pixels[di + 3] = 255;
                                    }
                                }
                            }
                        }
                        finally
                        {
                            buffer.Unlock();
                        }
                    }
                    finally
                    {
                        ReleaseCom(buffer);
                    }
                    s.GetSampleTime(out long sampleTs);
                    if (baseTs < 0)
                    {
                        baseTs = sampleTs;
                    }
                    if (!_paused)
                    {
                        long target = sampleTs - baseTs;
                        long elapsed100 = (long)(clock.Elapsed.TotalMilliseconds * 10000.0);
                        long waitMs = (target - elapsed100) / 10000;
                        if (waitMs > 500)
                        {
                            // Large timestamp gap: re-base instead of stalling.
                            clock.Restart();
                            baseTs = sampleTs;
                        }
                        else
                        {
                            while (waitMs > 1 && !_stop && !_paused)
                            {
                                Thread.Sleep((int)Math.Min(waitMs, 30));
                                elapsed100 = (long)(clock.Elapsed.TotalMilliseconds * 10000.0);
                                waitMs = (target - elapsed100) / 10000;
                            }
                        }
                    }
                    BitmapSource bmp = BitmapSource.Create(outW, outH, 96.0, 96.0, PixelFormats.Bgr32, null, pixels, stride);
                    bmp.Freeze();
                    if (_stop)
                    {
                        break;
                    }
                    try
                    {
                        onFrame(bmp);
                    }
                    catch (Exception ex)
                    {
                        if (!reported)
                        {
                            reported = true;
                            onError("frame dispatch: " + ex.Message);
                        }
                    }
                    _firstFrame = false;
                }
                finally
                {
                    ReleaseCom(sample);
                }
            }
            return false;
        }
        finally
        {
            ReleaseCom(reader);
            ReleaseCom(attrs);
        }
    }

    private static int SelectRgb32(IMFSourceReader reader, out int width, out int height, out int stride)
    {
        width = 0;
        height = 0;
        stride = 0;
        IMFMediaType type;
        int hr = MFCreateMediaType(out type);
        if (hr != 0 || type == null)
        {
            return hr != 0 ? hr : unchecked((int)0x80004005);
        }
        try
        {
            Guid major = MF_MT_MAJOR_TYPE;
            Guid video = MFMediaType_Video;
            Guid sub = MF_MT_SUBTYPE;
            Guid rgb32 = MFVideoFormat_RGB32;
            hr = type.SetGUID(ref major, ref video);
            if (hr != 0) return hr;
            hr = type.SetGUID(ref sub, ref rgb32);
            if (hr != 0) return hr;
            hr = reader.SetCurrentMediaType(FirstVideoStream, IntPtr.Zero, type);
            if (hr != 0) return hr;
            hr = reader.GetCurrentMediaType(FirstVideoStream, out IMFMediaType current);
            if (hr != 0 || current == null)
            {
                return hr != 0 ? hr : unchecked((int)0x80004005);
            }
            try
            {
                Guid frameSize = MF_MT_FRAME_SIZE;
                hr = current.GetUINT64(ref frameSize, out ulong packed);
                if (hr != 0) return hr;
                width = (int)(packed >> 32);
                height = (int)(packed & 0xFFFFFFFFUL);
                Guid strideGuid = MF_MT_DEFAULT_STRIDE;
                uint strideValue;
                if (current.GetUINT32(ref strideGuid, out strideValue) == 0)
                {
                    stride = unchecked((int)strideValue);
                }
                if (Math.Abs(stride) < width * 4)
                {
                    stride = width * 4;
                }
                return 0;
            }
            finally
            {
                ReleaseCom(current);
            }
        }
        finally
        {
            ReleaseCom(type);
        }
    }

    private static IMFAttributes CreateReaderAttributes()
    {
        int hr = MFCreateAttributes(out IMFAttributes attrs, 1);
        if (hr != 0 || attrs == null)
        {
            throw new InvalidOperationException("MFCreateAttributes 0x" + hr.ToString("X8"));
        }
        try
        {
            Guid enableVideo = MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
            attrs.SetUINT32(ref enableVideo, 1);
            return attrs;
        }
        catch
        {
            ReleaseCom(attrs);
            throw;
        }
    }

    private static void SeekToStart(IMFSourceReader reader)
    {
        IntPtr pv = Marshal.AllocHGlobal(24);
        try
        {
            for (int i = 0; i < 24; i++)
            {
                Marshal.WriteByte(pv, i, 0);
            }
            Marshal.WriteInt16(pv, 0, 20); // VT_I8
            Marshal.WriteInt64(pv, 8, 0L);
            Guid empty = Guid.Empty;
            reader.SetCurrentPosition(ref empty, pv);
        }
        finally
        {
            Marshal.FreeHGlobal(pv);
        }
    }

    private static void ReleaseCom(object obj)
    {
        if (obj != null && Marshal.IsComObject(obj))
        {
            try { Marshal.ReleaseComObject(obj); } catch { }
        }
    }

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFShutdown();

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(
        [MarshalAs(UnmanagedType.LPWStr)] string url,
        IMFAttributes attributes,
        out IMFSourceReader reader);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateAttributes(out IMFAttributes attributes, uint initialSize);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateMediaType(out IMFMediaType mediaType);

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFAttributes
    {
        [PreserveSig] int GetItem(ref Guid key, IntPtr value);
        [PreserveSig] int GetItemType(ref Guid key, IntPtr type);
        [PreserveSig] int CompareItem(ref Guid key, IntPtr value, out int result);
        [PreserveSig] int Compare(IMFAttributes theirs, int matchType, out int result);
        [PreserveSig] int GetUINT32(ref Guid key, out uint value);
        [PreserveSig] int GetUINT64(ref Guid key, out ulong value);
        [PreserveSig] int GetDouble(ref Guid key, out double value);
        [PreserveSig] int GetGUID(ref Guid key, out Guid value);
        [PreserveSig] int GetStringLength(ref Guid key, out uint length);
        [PreserveSig] int GetString(ref Guid key, IntPtr value, uint size, out uint length);
        [PreserveSig] int GetAllocatedString(ref Guid key, out IntPtr value, out uint length);
        [PreserveSig] int GetBlobSize(ref Guid key, out uint size);
        [PreserveSig] int GetBlob(ref Guid key, IntPtr buf, uint size, out uint blobSize);
        [PreserveSig] int GetAllocatedBlob(ref Guid key, out IntPtr buf, out uint size);
        [PreserveSig] int GetUnknown(ref Guid key, ref Guid iid, out IntPtr value);
        [PreserveSig] int SetItem(ref Guid key, IntPtr value);
        [PreserveSig] int DeleteItem(ref Guid key);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(ref Guid key, uint value);
        [PreserveSig] int SetUINT64(ref Guid key, ulong value);
        [PreserveSig] int SetDouble(ref Guid key, double value);
        [PreserveSig] int SetGUID(ref Guid key, ref Guid value);
        [PreserveSig] int SetString(ref Guid key, IntPtr value);
        [PreserveSig] int SetBlob(ref Guid key, IntPtr buf, uint size);
        [PreserveSig] int SetUnknown(ref Guid key, IntPtr unknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemByIndex(uint index, out Guid key, IntPtr value);
        [PreserveSig] int CopyAllItems(IMFAttributes dest);
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaType : IMFAttributes
    {
    }

    [ComImport, Guid("045FA593-8799-42B8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr buffer, out uint maxLength, out uint currentLength);
        [PreserveSig] int Unlock();
        [PreserveSig] int GetCurrentLength(out uint currentLength);
        [PreserveSig] int SetCurrentLength(uint currentLength);
        [PreserveSig] int GetMaxLength(out uint maxLength);
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSample
    {
        [PreserveSig] int GetItem(ref Guid key, IntPtr value);
        [PreserveSig] int GetItemType(ref Guid key, IntPtr type);
        [PreserveSig] int CompareItem(ref Guid key, IntPtr value, out int result);
        [PreserveSig] int Compare(IMFAttributes theirs, int matchType, out int result);
        [PreserveSig] int GetUINT32(ref Guid key, out uint value);
        [PreserveSig] int GetUINT64(ref Guid key, out ulong value);
        [PreserveSig] int GetDouble(ref Guid key, out double value);
        [PreserveSig] int GetGUID(ref Guid key, out Guid value);
        [PreserveSig] int GetStringLength(ref Guid key, out uint length);
        [PreserveSig] int GetString(ref Guid key, IntPtr value, uint size, out uint length);
        [PreserveSig] int GetAllocatedString(ref Guid key, out IntPtr value, out uint length);
        [PreserveSig] int GetBlobSize(ref Guid key, out uint size);
        [PreserveSig] int GetBlob(ref Guid key, IntPtr buf, uint size, out uint blobSize);
        [PreserveSig] int GetAllocatedBlob(ref Guid key, out IntPtr buf, out uint size);
        [PreserveSig] int GetUnknown(ref Guid key, ref Guid iid, out IntPtr value);
        [PreserveSig] int SetItem(ref Guid key, IntPtr value);
        [PreserveSig] int DeleteItem(ref Guid key);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(ref Guid key, uint value);
        [PreserveSig] int SetUINT64(ref Guid key, ulong value);
        [PreserveSig] int SetDouble(ref Guid key, double value);
        [PreserveSig] int SetGUID(ref Guid key, ref Guid value);
        [PreserveSig] int SetString(ref Guid key, IntPtr value);
        [PreserveSig] int SetBlob(ref Guid key, IntPtr buf, uint size);
        [PreserveSig] int SetUnknown(ref Guid key, IntPtr unknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemByIndex(uint index, out Guid key, IntPtr value);
        [PreserveSig] int CopyAllItems(IMFAttributes dest);
        [PreserveSig] int GetSampleFlags(out uint flags);
        [PreserveSig] int SetSampleFlags(uint flags);
        [PreserveSig] int GetSampleTime(out long time);
        [PreserveSig] int SetSampleTime(long time);
        [PreserveSig] int GetSampleDuration(out long duration);
        [PreserveSig] int SetSampleDuration(long duration);
        [PreserveSig] int GetBufferCount(out uint count);
        [PreserveSig] int GetBufferByIndex(uint index, [MarshalAs(UnmanagedType.Interface)] out IMFMediaBuffer buffer);
        [PreserveSig] int ConvertToContiguousBuffer([MarshalAs(UnmanagedType.Interface)] out IMFMediaBuffer buffer);
        [PreserveSig] int AddBuffer(IMFMediaBuffer buffer);
        [PreserveSig] int RemoveBufferByIndex(uint index);
        [PreserveSig] int RemoveAllBuffers();
        [PreserveSig] int GetTotalLength(out uint length);
        [PreserveSig] int CopyToBuffer(IMFMediaBuffer buffer);
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFSourceReader
    {
        [PreserveSig] int GetStreamSelection(uint streamIndex, out int selected);
        [PreserveSig] int SetStreamSelection(uint streamIndex, int selected);
        [PreserveSig] int GetNativeMediaType(uint streamIndex, uint mediaTypeIndex, [MarshalAs(UnmanagedType.Interface)] out IMFMediaType mediaType);
        [PreserveSig] int GetCurrentMediaType(uint streamIndex, [MarshalAs(UnmanagedType.Interface)] out IMFMediaType mediaType);
        [PreserveSig] int SetCurrentMediaType(uint streamIndex, IntPtr reserved, [MarshalAs(UnmanagedType.Interface)] IMFMediaType mediaType);
        [PreserveSig] int SetCurrentPosition(ref Guid timeFormat, IntPtr position);
        [PreserveSig] int ReadSample(uint streamIndex, uint controlFlags, out uint actualStreamIndex, out uint streamFlags, out long timestamp, [MarshalAs(UnmanagedType.Interface)] out IMFSample sample);
        [PreserveSig] int Flush(uint streamIndex);
        [PreserveSig] int GetServiceForStream(uint streamIndex, ref Guid service, ref Guid iid, out IntPtr obj);
        [PreserveSig] int GetPresentationAttribute(uint streamIndex, ref Guid attribute, IntPtr value);
    }
}