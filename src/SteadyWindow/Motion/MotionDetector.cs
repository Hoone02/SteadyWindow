using System;
using System.Diagnostics;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace SteadyWindow.Motion;

/// <summary>
/// Desktop Duplication API로 모니터 화면을 약 30Hz로 받아 주변부 움직임 양을 측정한다.
/// 축소는 GPU에서 밉맵으로 처리하고, CPU로는 1/8 크기 영상만 읽어 오므로 부하가 작다.
/// SteadyWindow 오버레이는 캡처 제외(WDA_EXCLUDEFROMCAPTURE) 상태라 여기에도 찍히지 않는다.
/// 그래서 비네트 자체가 움직임으로 잘못 감지되는 피드백 루프가 생기지 않는다.
/// </summary>
public sealed class MotionDetector : IDisposable
{
    private const int DownsampleMip = 3; // 2^3 = 1/8
    private const int TargetIntervalMs = 33;

    private readonly System.Drawing.Rectangle _monitorBounds;
    private Thread? _thread;
    private volatile bool _stop;

    private double _latestDiff;
    private System.Drawing.Rectangle? _region;
    private readonly object _regionGate = new();

    /// <summary>분석할 영역(모니터 왼쪽 위 기준, 물리 픽셀). null이면 모니터 전체.</summary>
    public System.Drawing.Rectangle? Region
    {
        get { lock (_regionGate) return _region; }
        set { lock (_regionGate) _region = value; }
    }
    private long _latestTicks;

    /// <summary>마지막으로 측정한 주변부 평균 차이(0~255). 새 프레임이 300ms 넘게 없으면 0을 돌려준다.</summary>
    public double LatestDifference
    {
        get
        {
            long age = Stopwatch.GetTimestamp() - Interlocked.Read(ref _latestTicks);
            if (age > Stopwatch.Frequency * 300 / 1000) return 0;
            return Volatile.Read(ref _latestDiff);
        }
    }

    public string? LastError { get; private set; }

    private long _analyzed, _skipped;
    /// <summary>분석에 성공한 화면 수 / GPU가 아직 안 끝나서 건너뛴 수 (진단용).</summary>
    public (long Analyzed, long Skipped) Stats => (Interlocked.Read(ref _analyzed), Interlocked.Read(ref _skipped));
    internal void CountAnalyzed() => Interlocked.Increment(ref _analyzed);
    internal void CountSkipped() => Interlocked.Increment(ref _skipped);
    public bool IsRunning => _thread is { IsAlive: true };

    public MotionDetector(System.Drawing.Rectangle monitorBounds)
    {
        _monitorBounds = monitorBounds;
    }

    public void Start()
    {
        if (IsRunning) return;
        _stop = false;
        _thread = new Thread(Run) { IsBackground = true, Name = "SteadyWindow.MotionDetector", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _stop = true;
        _thread?.Join(1000);
        _thread = null;
    }

    public void Dispose() => Stop();

    private void Publish(double diff)
    {
        Volatile.Write(ref _latestDiff, diff);
        Interlocked.Exchange(ref _latestTicks, Stopwatch.GetTimestamp());
    }

    private void Run()
    {
        while (!_stop)
        {
            try
            {
                using var session = new DuplicationSession(_monitorBounds, () => Region, this);
                LastError = null;
                session.Loop(() => _stop, Publish);
            }
            catch (Exception ex)
            {
                // 해상도 변경, UAC 보안 데스크톱, 독점 전체화면 전환 같은 경우 AccessLost가 난다. 잠시 뒤 다시 연결한다.
                LastError = ex.Message;
                Debug.WriteLine($"[MotionDetector] {ex}");
                for (int i = 0; i < 10 && !_stop; i++) Thread.Sleep(100);
            }
        }
    }

    private sealed class DuplicationSession : IDisposable
    {
        private readonly ID3D11Device _device;
        private readonly ID3D11DeviceContext _context;
        private readonly IDXGIOutputDuplication _duplication;

        private ID3D11Texture2D? _mipTexture;
        private ID3D11ShaderResourceView? _mipView;
        // 읽기용 텍스처 두 개를 번갈아 쓴다: 이번 화면은 GPU에 복사만 맡기고,
        // CPU는 한 박자 전에 맡긴(이미 끝난) 것을 읽는다. GPU를 기다리며 CPU가 도는 일이 없다.
        private readonly ID3D11Texture2D?[] _staging = new ID3D11Texture2D?[2];
        private readonly bool[] _stagingPending = new bool[2];
        private int _writeIndex;
        private int _srcW, _srcH, _w, _h;
        private byte[] _prev = Array.Empty<byte>();
        private byte[] _cur = Array.Empty<byte>();
        private bool _hasPrev;
        private readonly Func<System.Drawing.Rectangle?> _region;
        private readonly MotionDetector _owner;

        public DuplicationSession(System.Drawing.Rectangle bounds, Func<System.Drawing.Rectangle?> region, MotionDetector owner)
        {
            _region = region;
            _owner = owner;
            using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
            IDXGIAdapter1? foundAdapter = null;
            IDXGIOutput? foundOutput = null;

            for (uint a = 0; foundOutput == null && factory.EnumAdapters1(a, out var adapter).Success; a++)
            {
                for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
                {
                    var r = output.Description.DesktopCoordinates;
                    if (r.Left == bounds.Left && r.Top == bounds.Top && r.Right == bounds.Right && r.Bottom == bounds.Bottom)
                    {
                        foundAdapter = adapter;
                        foundOutput = output;
                        break;
                    }
                    output.Dispose();
                }
                if (foundOutput == null) adapter.Dispose();
            }

            if (foundAdapter == null || foundOutput == null)
                throw new InvalidOperationException("선택한 모니터에 해당하는 DXGI 출력을 찾지 못했습니다.");

            try
            {
                D3D11.D3D11CreateDevice(foundAdapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                    new[] { FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 },
                    out _device!, out _context!).CheckError();

                // 게임이 GPU를 먼저 쓰도록 우리 작업의 GPU 우선순위를 가장 낮게 둔다.
                try
                {
                    using var dxgiDevice = _device.QueryInterface<IDXGIDevice>();
                    dxgiDevice.SetGPUThreadPriority(-7);
                }
                catch (Exception) { /* 지원하지 않는 드라이버면 무시 */ }

                using var output1 = foundOutput.QueryInterface<IDXGIOutput1>();
                _duplication = output1.DuplicateOutput(_device);
            }
            finally
            {
                foundOutput.Dispose();
                foundAdapter.Dispose();
            }
        }

        public void Loop(Func<bool> shouldStop, Action<double> publish)
        {
            var sw = Stopwatch.StartNew();
            while (!shouldStop())
            {
                long start = sw.ElapsedMilliseconds;
                var result = _duplication.AcquireNextFrame(100, out var info, out var resource);
                if (result == Vortice.DXGI.ResultCode.WaitTimeout)
                {
                    publish(0); // 화면이 바뀌지 않았다 = 움직임 없음
                    continue;
                }
                result.CheckError();

                try
                {
                    // LastPresentTime이 0이면 마우스 커서만 움직인 프레임이다.
                    if (info.LastPresentTime != 0)
                    {
                        using var tex = resource.QueryInterface<ID3D11Texture2D>();
                        double? diff = Process(tex);
                        if (diff.HasValue) publish(diff.Value);
                    }
                }
                finally
                {
                    resource.Dispose();
                    _duplication.ReleaseFrame();
                }

                int wait = TargetIntervalMs - (int)(sw.ElapsedMilliseconds - start);
                if (wait > 0) Thread.Sleep(wait);
            }
        }

        private double? Process(ID3D11Texture2D desktop)
        {
            var desc = desktop.Description;
            EnsureResources((int)desc.Width, (int)desc.Height, desc.Format);

            // 1) 이번 화면: 축소해서 읽기용 텍스처에 복사하도록 GPU에 맡기기만 한다.
            int write = _writeIndex;
            _context.CopySubresourceRegion(_mipTexture!, 0, 0, 0, 0, desktop, 0);
            _context.GenerateMips(_mipView!);
            _context.CopySubresourceRegion(_staging[write]!, 0, 0, 0, 0, _mipTexture!, DownsampleMip);
            _context.Flush();
            _stagingPending[write] = true;

            // 2) 지난번에 맡긴 것을 읽는다. 아직 GPU가 안 끝냈으면 기다리지 않고 이번엔 건너뛴다.
            int read = write ^ 1;
            _writeIndex = read;
            if (!_stagingPending[read]) return null;
            var result = _context.Map(_staging[read]!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.DoNotWait, out var mapped);
            if (result.Failure) { _owner.CountSkipped(); return null; } // DXGI_ERROR_WAS_STILL_DRAWING
            _owner.CountAnalyzed();
            try
            {
                unsafe
                {
                    var span = new ReadOnlySpan<byte>((void*)mapped.DataPointer, (int)mapped.RowPitch * _h);
                    MotionAnalyzer.BgraToLuma(span, (int)mapped.RowPitch, _w, _h, _cur);
                }
            }
            finally
            {
                _context.Unmap(_staging[read]!, 0);
                _stagingPending[read] = false;
            }

            // 게임 창 영역만 본다 (축소 비율에 맞춰 좌표를 줄인다).
            int x0 = 0, y0 = 0, rw = _w, rh = _h;
            if (_region() is { } r)
            {
                x0 = Math.Clamp(r.X >> DownsampleMip, 0, _w - 1);
                y0 = Math.Clamp(r.Y >> DownsampleMip, 0, _h - 1);
                rw = Math.Clamp(r.Width >> DownsampleMip, 1, _w - x0);
                rh = Math.Clamp(r.Height >> DownsampleMip, 1, _h - y0);
            }
            double? diff = _hasPrev ? MotionAnalyzer.PeripheralDifference(_prev, _cur, _w, x0, y0, rw, rh) : null;
            (_prev, _cur) = (_cur, _prev);
            _hasPrev = true;
            return diff;
        }

        private void EnsureResources(int srcW, int srcH, Format format)
        {
            if (_mipTexture != null && srcW == _srcW && srcH == _srcH) return;
            ReleaseResources();

            _srcW = srcW;
            _srcH = srcH;
            _w = Math.Max(1, srcW >> DownsampleMip);
            _h = Math.Max(1, srcH >> DownsampleMip);

            _mipTexture = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)srcW,
                Height = (uint)srcH,
                MipLevels = DownsampleMip + 1,
                ArraySize = 1,
                Format = format,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
                MiscFlags = ResourceOptionFlags.GenerateMips,
            });
            _mipView = _device.CreateShaderResourceView(_mipTexture);
            for (int i = 0; i < _staging.Length; i++)
            {
                _staging[i] = _device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)_w,
                    Height = (uint)_h,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = format,
                    SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Staging,
                    CPUAccessFlags = CpuAccessFlags.Read,
                    BindFlags = BindFlags.None,
                });
                _stagingPending[i] = false;
            }
            _writeIndex = 0;
            _prev = new byte[_w * _h];
            _cur = new byte[_w * _h];
            _hasPrev = false;
        }

        private void ReleaseResources()
        {
            for (int i = 0; i < _staging.Length; i++) { _staging[i]?.Dispose(); _staging[i] = null; }
            _mipView?.Dispose(); _mipView = null;
            _mipTexture?.Dispose(); _mipTexture = null;
        }

        public void Dispose()
        {
            ReleaseResources();
            _duplication?.Dispose();
            _context?.Dispose();
            _device?.Dispose();
        }
    }
}
