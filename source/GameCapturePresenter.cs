using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PinClock
{
    /// <summary>
    /// Presents pre-rendered BGRA frames (with alpha) through a hidden Direct3D 11
    /// DXGI swapchain. OBS / Bilibili Livehime "Game Capture" hooks DXGI Present
    /// inside the target process; because the WPF desktop clock is a layered
    /// window it has no hookable swapchain, so this hidden presenter gives game
    /// capture a real DXGI swapchain to grab while the visible desktop window
    /// stays fully transparent and pretty. With "Allow Transparency" enabled on
    /// the capture source, the alpha channel keeps only the clock visible.
    /// </summary>
    internal sealed class GameCapturePresenter : IDisposable
    {
        private const int DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        private const uint D3D11_USAGE_DYNAMIC = 2;
        private const uint D3D11_CPU_ACCESS_WRITE = 0x10000;
        private const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
        private const uint D3D11_MAP_WRITE_DISCARD = 4;
        private const uint D3D11_SDK_VERSION = 7;
        private const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
        private static readonly Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        [StructLayout(LayoutKind.Sequential)]
        private struct DxgiRational
        {
            public uint Numerator;
            public uint Denominator;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DxgiModeDesc
        {
            public uint Width;
            public uint Height;
            public DxgiRational RefreshRate;
            public uint Format;
            public uint ScanlineOrdering;
            public uint Scaling;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DxgiSampleDesc
        {
            public uint Count;
            public uint Quality;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DxgiSwapChainDesc
        {
            public DxgiModeDesc BufferDesc;
            public DxgiSampleDesc SampleDesc;
            public uint BufferUsage;
            public uint BufferCount;
            public IntPtr OutputWindow;
            [MarshalAs(UnmanagedType.Bool)]
            public bool Windowed;
            public uint SwapEffect;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Texture2DDesc
        {
            public uint Width;
            public uint Height;
            public uint MipLevels;
            public uint ArraySize;
            public uint Format;
            public uint SampleCount;
            public uint SampleQuality;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MappedSubresource
        {
            public IntPtr Data;
            public uint RowPitch;
            public uint DepthPitch;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateTexture2DDelegate(IntPtr self, ref Texture2DDesc desc, IntPtr initialData, out IntPtr texture);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int MapDelegate(IntPtr self, IntPtr resource, uint subresource, uint mapType, uint flags, out MappedSubresource mapped);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void UnmapDelegate(IntPtr self, IntPtr resource, uint subresource);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void CopyResourceDelegate(IntPtr self, IntPtr destination, IntPtr source);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetBufferDelegate(IntPtr self, uint buffer, ref Guid riid, out IntPtr surface);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PresentDelegate(IntPtr self, uint syncInterval, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint ReleaseDelegate(IntPtr self);

        [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3D11CreateDeviceAndSwapChain(
            IntPtr adapter, uint driverType, IntPtr software, uint flags,
            [In] uint[] featureLevels, uint featureLevelCount, uint sdkVersion,
            ref DxgiSwapChainDesc swapChainDesc, out IntPtr swapChain,
            out IntPtr device, out uint featureLevel, out IntPtr immediateContext);

        private Form _hiddenForm;
        private IntPtr _windowHandle;
        private IntPtr _swapChain;
        private IntPtr _device;
        private IntPtr _context;
        private IntPtr _dynamicTexture;
        private CreateTexture2DDelegate _createTexture2D;
        private MapDelegate _map;
        private UnmapDelegate _unmap;
        private CopyResourceDelegate _copyResource;
        private GetBufferDelegate _getBuffer;
        private PresentDelegate _present;
        private ReleaseDelegate _release;
        private int _width;
        private int _height;
        private bool _ready;

        public bool IsReady
        {
            get { return _ready; }
        }

        public GameCapturePresenter()
        {
            Program.DebugLog("GameCapturePresenter ctor start");
            try
            {
                CreateHiddenWindow();
                Program.DebugLog("GameCapturePresenter hidden window ok hwnd=" + _windowHandle);
            }
            catch (Exception ex)
            {
                Program.DebugLog("GameCapturePresenter hidden window failed: " + ex.Message);
                throw;
            }
        }

        private void CreateHiddenWindow()
        {
            _hiddenForm = new Form();
            _hiddenForm.FormBorderStyle = FormBorderStyle.None;
            _hiddenForm.ShowInTaskbar = false;
            _hiddenForm.StartPosition = FormStartPosition.Manual;
            _hiddenForm.Location = new Point(-32000, -32000);
            _hiddenForm.Size = new Size(1, 1);
            _hiddenForm.Text = "PinClockDGXIHost";
            // Force creation of the HWND without ever showing the window.
            _windowHandle = _hiddenForm.Handle;
        }

        public void Resize(int width, int height)
        {
            if (width < 1) width = 1;
            if (height < 1) height = 1;
            if (_ready && width == _width && height == _height) return;
            DisposeDevice();
            _width = width;
            _height = height;
            try
            {
                CreateDevice(width, height);
                _ready = true;
                Program.DebugLog("GameCapturePresenter ready " + width + "x" + height);
            }
            catch (Exception ex)
            {
                _ready = false;
                Program.DebugLog("GameCapturePresenter init failed: " + ex.Message);
            }
        }

        private void CreateDevice(int width, int height)
        {
            DxgiSwapChainDesc desc = new DxgiSwapChainDesc();
            desc.BufferDesc.Width = (uint)width;
            desc.BufferDesc.Height = (uint)height;
            desc.BufferDesc.RefreshRate.Numerator = 0;
            desc.BufferDesc.RefreshRate.Denominator = 1;
            desc.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            desc.SampleDesc.Count = 1;
            desc.SampleDesc.Quality = 0;
            desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            desc.BufferCount = 2;
            desc.OutputWindow = _windowHandle;
            desc.Windowed = true;
            desc.SwapEffect = 0; // DXGI_SWAP_EFFECT_DISCARD
            desc.Flags = 0;

            uint[] featureLevels = new uint[] { 0xb000, 0xa000 }; // 11.0, 10.0
            uint featureLevel;
            Program.DebugLog("GameCapturePresenter calling D3D11CreateDeviceAndSwapChain");
            int hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0, featureLevels,
                (uint)featureLevels.Length, D3D11_SDK_VERSION, ref desc, out _swapChain, out _device, out featureLevel, out _context);
            Program.DebugLog("GameCapturePresenter D3D hr=0x" + hr.ToString("X8") + " dev=" + _device + " ctx=" + _context + " sc=" + _swapChain);
            if (hr < 0)
            {
                hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 5, IntPtr.Zero, 0, featureLevels,
                    (uint)featureLevels.Length, D3D11_SDK_VERSION, ref desc, out _swapChain, out _device, out featureLevel, out _context);
                Program.DebugLog("GameCapturePresenter D3D WARP hr=0x" + hr.ToString("X8"));
            }
            if (hr < 0)
            {
                throw new InvalidOperationException("D3D11CreateDeviceAndSwapChain failed: 0x" + hr.ToString("X8"));
            }

            // ID3D11Device starts its own methods right after IUnknown (no
            // ID3D11DeviceChild base): CreateBuffer=3, CreateTexture1D=4,
            // CreateTexture2D=5.
            _createTexture2D = GetDelegate<CreateTexture2DDelegate>(_device, 5);
            Program.DebugLog("GameCapturePresenter got device delegate");
            _map = GetDelegate<MapDelegate>(_context, 14);
            _unmap = GetDelegate<UnmapDelegate>(_context, 15);
            _copyResource = GetDelegate<CopyResourceDelegate>(_context, 47);
            _getBuffer = GetDelegate<GetBufferDelegate>(_swapChain, 9);
            _present = GetDelegate<PresentDelegate>(_swapChain, 8);
            _release = GetDelegate<ReleaseDelegate>(_device, 2);

            Texture2DDesc textureDesc = new Texture2DDesc();
            textureDesc.Width = (uint)width;
            textureDesc.Height = (uint)height;
            textureDesc.MipLevels = 1;
            textureDesc.ArraySize = 1;
            textureDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            textureDesc.SampleCount = 1;
            textureDesc.SampleQuality = 0;
            textureDesc.Usage = D3D11_USAGE_DYNAMIC;
            textureDesc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            textureDesc.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
            textureDesc.MiscFlags = 0;
            hr = _createTexture2D(_device, ref textureDesc, IntPtr.Zero, out _dynamicTexture);
            if (hr < 0)
            {
                throw new InvalidOperationException("CreateTexture2D failed: 0x" + hr.ToString("X8"));
            }
        }

        private static T GetDelegate<T>(IntPtr comObject, int vtableIndex) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(comObject);
            IntPtr function = Marshal.ReadIntPtr(vtable, vtableIndex * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(function, typeof(T)) as T;
        }

        /// <summary>Uploads a top-down BGRA (premultiplied) frame and presents it via DXGI.</summary>
        public bool Present(byte[] pixels, int width, int height)
        {
            if (!_ready || width != _width || height != _height) return false;
            try
            {
                MappedSubresource mapped;
                int hr = _map(_context, _dynamicTexture, 0, D3D11_MAP_WRITE_DISCARD, 0, out mapped);
                if (hr < 0)
                {
                    Program.DebugLog("GameCapturePresenter Map failed: 0x" + hr.ToString("X8"));
                    return false;
                }
                int srcStride = width * 4;
                int rowPitch = (int)mapped.RowPitch;
                for (int y = 0; y < height; y++)
                {
                    IntPtr dst = new IntPtr(mapped.Data.ToInt64() + (long)y * rowPitch);
                    Marshal.Copy(pixels, y * srcStride, dst, srcStride);
                }
                _unmap(_context, _dynamicTexture, 0);

                IntPtr backBuffer;
                Guid iid = IID_ID3D11Texture2D;
                hr = _getBuffer(_swapChain, 0, ref iid, out backBuffer);
                if (hr < 0)
                {
                    Program.DebugLog("GameCapturePresenter GetBuffer failed: 0x" + hr.ToString("X8"));
                    return false;
                }
                _copyResource(_context, backBuffer, _dynamicTexture);
                ReleaseCom(backBuffer);
                hr = _present(_swapChain, 0, 0);
                if (hr < 0)
                {
                    Program.DebugLog("GameCapturePresenter Present failed: 0x" + hr.ToString("X8"));
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Program.DebugLog("GameCapturePresenter Present exception: " + ex.Message);
                return false;
            }
        }

        private void ReleaseCom(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return;
            try
            {
                IntPtr vtable = Marshal.ReadIntPtr(ptr);
                IntPtr function = Marshal.ReadIntPtr(vtable, 2 * IntPtr.Size);
                ReleaseDelegate release = Marshal.GetDelegateForFunctionPointer(function, typeof(ReleaseDelegate)) as ReleaseDelegate;
                if (release != null) release(ptr);
            }
            catch
            {
            }
        }

        private void DisposeDevice()
        {
            _ready = false;
            ReleaseCom(_dynamicTexture); _dynamicTexture = IntPtr.Zero;
            ReleaseCom(_context); _context = IntPtr.Zero;
            ReleaseCom(_swapChain); _swapChain = IntPtr.Zero;
            ReleaseCom(_device); _device = IntPtr.Zero;
            _createTexture2D = null; _map = null; _unmap = null; _copyResource = null;
            _getBuffer = null; _present = null; _release = null;
        }

        public void Dispose()
        {
            DisposeDevice();
            if (_hiddenForm != null)
            {
                try { _hiddenForm.Dispose(); }
                catch { }
                _hiddenForm = null;
            }
        }
    }
}
