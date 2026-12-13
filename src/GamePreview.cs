using System;
using System.Runtime.InteropServices;
#if !NET
using System.Runtime.InteropServices.WindowsRuntime;
#endif
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Foundation;
#if NET
using WinRT;
#endif

namespace BloxDock
{
    // A single window-only capture feeds both the strip and the large fitted view.
    internal sealed class GamePreview : IDisposable
    {
        public readonly ImageBrush Brush = new ImageBrush { Stretch = Stretch.Uniform };
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        private Direct3D11CaptureFramePool pool;
        private GraphicsCaptureSession session;
        private IDirect3DDevice device;
        private WriteableBitmap bitmap;
        private bool reading, disposed;
        private bool enabled;
        private TimeSpan interval;
        private readonly IntPtr window;

        internal GamePreview(IntPtr window)
        {
            this.window = window;
            timer.Tick += ReadFrame;
        }

        internal void Configure(bool capture, int fps)
        {
            var requested = TimeSpan.FromSeconds(1.0 / fps);
            if (enabled == capture && interval == requested) return;
            enabled = capture; interval = requested;
            if (enabled)
            {
                timer.Interval = interval;
                timer.Start();
            }
            else
            {
                timer.Stop();
                ReleaseBitmap();
                if (!reading) StopCapture();
            }
        }

        private void Start()
        {
            var item = CaptureInterop.WindowItem(window);
            var size = item.Size;
            if (size.Width <= 0 || size.Height <= 0) return;
            device = CaptureInterop.Device();
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            session = pool.CreateCaptureSession(item);
            session.StartCapture();
        }

        private async void ReadFrame(object sender, EventArgs e)
        {
            if (reading || disposed || !enabled) return;
            reading = true;
            try
            {
                if (pool == null) Start();
                if (pool == null) return;
                Windows.Graphics.SizeInt32 size;
                using (var frame = pool.TryGetNextFrame())
                {
                    if (frame == null) return;
                    size = frame.ContentSize;
                    if (size.Width <= 0 || size.Height <= 0) return;
                    using (var surface = frame.Surface)
                    {
                        var desc = surface.Description;
                        if (desc.Width == size.Width && desc.Height == size.Height)
                        {
                            using (var copy = await CopyFrame(surface))
                            {
                                if (disposed || !enabled) return;
                                if (bitmap == null || bitmap.PixelWidth != size.Width || bitmap.PixelHeight != size.Height)
                                {
                                    bitmap = new WriteableBitmap(size.Width, size.Height, 96, 96, PixelFormats.Bgr32, null);
                                    Brush.ImageSource = bitmap;
                                }
                                CaptureInterop.Paint(copy, bitmap);
                            }
                            return;
                        }
                    }
                }
                pool.Recreate(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            }
            catch (Exception)
            {
                // Windows may revoke a session or lose the device during a mode
                // change. Keep the last frame and retry without blocking the dock.
                StopCapture();
                timer.Interval = TimeSpan.FromSeconds(2);
            }
            finally
            {
                if (disposed || !enabled) StopCapture();
                else if (pool != null) timer.Interval = interval;
                reading = false;
            }
        }

        private static Task<SoftwareBitmap> CopyFrame(IDirect3DSurface surface)
        {
            var done = new TaskCompletionSource<SoftwareBitmap>();
            var operation = SoftwareBitmap.CreateCopyFromSurfaceAsync(surface, BitmapAlphaMode.Ignore);
            operation.Completed = delegate(IAsyncOperation<SoftwareBitmap> result, AsyncStatus status)
            {
                try { done.TrySetResult(result.GetResults()); }
                catch (Exception error) { done.TrySetException(error); }
                finally { result.Close(); }
            };
            return done.Task;
        }

        private void StopCapture()
        {
            if (session != null) { session.Dispose(); session = null; }
            if (pool != null) { pool.Dispose(); pool = null; }
            if (device != null) { device.Dispose(); device = null; }
        }

        private void ReleaseBitmap()
        {
            Brush.ImageSource = null;
            bitmap = null;
        }

        public void Dispose()
        {
            disposed = true;
            timer.Stop();
            ReleaseBitmap();
            if (!reading) StopCapture();
        }
    }

    internal static class CaptureInterop
    {
        [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMemoryBufferByteAccess
        {
            void GetBuffer(out IntPtr data, out uint capacity);
        }

        internal static void Paint(SoftwareBitmap copy, WriteableBitmap target)
        {
            using (var buffer = copy.LockBuffer(BitmapBufferAccessMode.Read))
            using (var reference = buffer.CreateReference())
            {
#if NET
                var bytes = reference.As<IMemoryBufferByteAccess>();
#else
                var bytes = (IMemoryBufferByteAccess)reference;
#endif
                IntPtr data; uint length;
                bytes.GetBuffer(out data, out length);
                var plane = buffer.GetPlaneDescription(0);
                target.WritePixels(new Int32Rect(0, 0, plane.Width, plane.Height),
                    IntPtr.Add(data, plane.StartIndex), checked((int)length - plane.StartIndex), plane.Stride);
            }
        }
        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IGraphicsCaptureItemInterop
        {
            IntPtr CreateForWindow(IntPtr window, ref Guid iid);
        }

        [DllImport("d3d11", PreserveSig = false)]
        private static extern void D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, uint flags,
            IntPtr levels, uint count, uint sdk, out IntPtr device, out uint level, out IntPtr context);
        [DllImport("d3d11", PreserveSig = false)]
        private static extern void CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr device);

        internal static GraphicsCaptureItem WindowItem(IntPtr hwnd)
        {
            var iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
#if NET
            var factory = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
#else
            var factory = (IGraphicsCaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
#endif
            IntPtr ptr = factory.CreateForWindow(hwnd, ref iid);
            try
            {
#if NET
                return WinRT.MarshalInterface<GraphicsCaptureItem>.FromAbi(ptr);
#else
                return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr);
#endif
            }
            finally { Marshal.Release(ptr); }
        }

        internal static IDirect3DDevice Device()
        {
            IntPtr device, context, dxgi = IntPtr.Zero, projected = IntPtr.Zero;
            uint level;
            D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7,
                out device, out level, out context);
            try
            {
                var iid = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, ref iid, out dxgi));
                CreateDirect3D11DeviceFromDXGIDevice(dxgi, out projected);
#if NET
                return WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(projected);
#else
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(projected);
#endif
            }
            finally
            {
                if (projected != IntPtr.Zero) Marshal.Release(projected);
                if (dxgi != IntPtr.Zero) Marshal.Release(dxgi);
                Marshal.Release(context); Marshal.Release(device);
            }
        }
    }
}
