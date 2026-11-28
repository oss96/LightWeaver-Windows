using System.Runtime.InteropServices;
using LightWeaver.Player;
using LightWeaver.WinUI.Player;

namespace LightWeaver.WinUI.Shell;

/// <summary>Tracks the monitor under the window and its detected HDR capabilities across monitor
/// crossings and Windows display/HDR changes (WM_DISPLAYCHANGE, DisplayInformation's advanced-color
/// events and reactivation), updating mpv's
/// HDR target, RTX Video HDR peak brightness, and open Settings views live.</summary>
public sealed partial class MainWindow
{
    private const uint WmDisplayChange = 0x007E;
    private const nuint DisplaySubclassId = 0x4C57_4450;
    private static readonly Dictionary<nint, MainWindow> DisplayWindows = [];
    private nint _currentMonitor;
    private DisplayTarget? _currentDisplay;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _displaySettle;
    private Microsoft.Graphics.Display.DisplayInformation? _displayInformation;
    private bool _displayClosed;

    public DisplayTarget CurrentDisplay
    {
        get
        {
            if (_currentDisplay is null)
            {
                var hwnd = WindowHandle;
                _currentMonitor = DisplayProbe.MonitorForWindow(hwnd);
                _currentDisplay = DisplayProbe.ForWindow(hwnd);
            }
            return _currentDisplay;
        }
    }

    public event EventHandler? DisplayChanged;

    private unsafe void InitializeDisplay()
    {
        var hwnd = WindowHandle;
        _currentMonitor = DisplayProbe.MonitorForWindow(hwnd);
        _currentDisplay = DisplayProbe.ForWindow(hwnd);
        _displaySettle = DispatcherQueue.CreateTimer();
        _displaySettle.Interval = TimeSpan.FromMilliseconds(350);
        _displaySettle.IsRepeating = false;
        _displaySettle.Tick += (_, _) => RefreshDisplay();

        DisplayWindows[hwnd] = this;
        SetWindowSubclass(hwnd, (nint)(delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint>)&DisplayProc, DisplaySubclassId, 0);
        _displayInformation = TryCreateDisplayInformation();
        if (_displayInformation is not null) _displayInformation.AdvancedColorInfoChanged += (_, _) => OnDisplayMessage();
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidPositionChange || e.DidSizeChange) RefreshDisplay();
        };
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != Microsoft.UI.Xaml.WindowActivationState.Deactivated) RefreshDisplay();
        };
        Closed += (_, _) =>
        {
            _displayClosed = true;
            _displaySettle?.Stop();
            _displayInformation?.Dispose();
            _displayInformation = null;
            DisplayWindows.Remove(hwnd);
            RemoveWindowSubclass(hwnd, (nint)(delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint>)&DisplayProc, DisplaySubclassId);
        };
    }

    private Microsoft.Graphics.Display.DisplayInformation? TryCreateDisplayInformation()
    {
        try
        {
            return Microsoft.Graphics.Display.DisplayInformation.CreateForWindowId(AppWindow.Id);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            Diagnostics.AppLog.Error("player", $"event=display_information outcome=failure error={ex.GetType().Name}");
            return null;
        }
    }

    private void OnDisplayMessage()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_displayClosed) return;
            RefreshDisplay();
            // DWM can finish switching the HDR color space slightly after the change is announced.
            _displaySettle?.Start();
        });
    }

    private void RefreshDisplay()
    {
        var hwnd = WindowHandle;
        if (hwnd == 0 || _displayClosed) return;
        var monitor = DisplayProbe.MonitorForWindow(hwnd);
        var display = DisplayProbe.ForWindow(hwnd);
        if (monitor == _currentMonitor && display == _currentDisplay) return;
        _currentMonitor = monitor;
        _currentDisplay = display;
        UpdateDisplaySize();
        _playback?.Retarget(display);
        DisplayChanged?.Invoke(this, EventArgs.Empty);
    }

    [UnmanagedCallersOnly]
    private static nint DisplayProc(nint hwnd, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (message == WmDisplayChange && DisplayWindows.TryGetValue(hwnd, out var window))
            window.OnDisplayMessage();
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveWindowSubclass(nint hwnd, nint proc, nuint id);
}
