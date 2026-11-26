using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace SteadyWindow.Native;

/// <summary>전역 단축키. 보이지 않는 메시지 전용 창으로 WM_HOTKEY를 받는다.</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 0x5300;

    public List<string> Failed { get; } = new();

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("SteadyWindow.Hotkeys") { ParentWindow = Win32.HWND_MESSAGE, Width = 0, Height = 0 };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
    }

    /// <summary>등록한다. 다른 프로그램이 이미 쓰고 있으면 false.</summary>
    public bool Register(uint modifiers, uint virtualKey, string description, Action action)
    {
        int id = _nextId++;
        if (!Win32.RegisterHotKey(_source.Handle, id, modifiers | Win32.MOD_NOREPEAT, virtualKey))
        {
            Failed.Add(description);
            return false;
        }
        _actions[id] = action;
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _actions.Keys) Win32.UnregisterHotKey(_source.Handle, id);
        _actions.Clear();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
