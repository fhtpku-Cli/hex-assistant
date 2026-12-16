#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw '仅支持 Windows' }
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class HiddenOverlayProbe {
    const string User = "user32.dll";
    const uint WS_POPUP = 0x80000000, WS_EX_TOPMOST = 8, WS_EX_TOOLWINDOW = 0x80,
        WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, LWA_ALPHA = 2;
    const int HTTRANSPARENT = -1, MA_NOACTIVATE = 3, GWL_EXSTYLE = -20;
    delegate IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    static readonly Proc Handler = WindowProc;
    static IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l) {
        if (msg == WM_NCHITTEST) return new IntPtr(HTTRANSPARENT);
        if (msg == WM_MOUSEACTIVATE) return new IntPtr(MA_NOACTIVATE);
        return DefWindowProcW(h, msg, w, l);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WndClass {
        public uint style;
        public Proc callback;
        public int classExtra, windowExtra;
        public IntPtr instance, icon, cursor, background;
        public string menu, name;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr GetModuleHandleW(string name);
    [DllImport(User, SetLastError=true)] static extern ushort RegisterClassW(ref WndClass c);
    [DllImport(User, CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool UnregisterClassW(string name, IntPtr instance);
    [DllImport(User, CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateWindowExW(uint ex, string cls, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    [DllImport(User)] static extern IntPtr DefWindowProcW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport(User)] static extern IntPtr SendMessageW(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport(User)] static extern uint GetWindowLongW(IntPtr h, int index);
    [DllImport(User)] static extern bool IsWindowVisible(IntPtr h);
    [DllImport(User, SetLastError=true)] static extern bool DestroyWindow(IntPtr h);
    [DllImport(User, SetLastError=true)] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport(User, SetLastError=true)] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);

    static void Check(bool ok, string api) {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), api);
    }

    public static string Run() {
        var wc = new WndClass { name = "HiddenProbe" + Guid.NewGuid().ToString("N"),
            instance = GetModuleHandleW(null), callback = Handler };
        Check(wc.instance != IntPtr.Zero, "GetModuleHandleW");
        Check(RegisterClassW(ref wc) != 0, "RegisterClassW");
        try {
            const uint ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
            // 不设置 WS_VISIBLE，整个测试不调用显示或激活接口。
            var h = CreateWindowExW(ex, wc.name, "", WS_POPUP, -30000, -30000, 64, 64,
                IntPtr.Zero, IntPtr.Zero, wc.instance, IntPtr.Zero);
            Check(h != IntPtr.Zero, "CreateWindowExW");
            try {
                if (IsWindowVisible(h)) throw new Exception("窗口意外可见");
                Check(SetLayeredWindowAttributes(h, 0, 180, LWA_ALPHA), "SetLayeredWindowAttributes");
                uint key, flags; byte alpha;
                Check(GetLayeredWindowAttributes(h, out key, out alpha, out flags), "GetLayeredWindowAttributes");
                uint actual = GetWindowLongW(h, GWL_EXSTYLE);
                // 仅查询自己的窗口过程，不生成输入事件。
                const int point = -29968;
                var xy = new IntPtr((point << 16) | (point & 0xffff));
                var hit = SendMessageW(h, WM_NCHITTEST, IntPtr.Zero, xy);
                var activate = SendMessageW(h, WM_MOUSEACTIVATE, h, new IntPtr(0x02010001));
                var result = String.Format("ex=0x{0:X8} alpha={1} flags={2} hit={3} activate={4}", actual, alpha, flags, hit, activate);
                if ((actual & ex) != ex || alpha != 180 || (flags & LWA_ALPHA) == 0 ||
                    hit.ToInt64() != HTTRANSPARENT || activate.ToInt64() != MA_NOACTIVATE || IsWindowVisible(h))
                    throw new Exception(result);
                return result;
            } finally { Check(DestroyWindow(h), "DestroyWindow"); }
        } finally { Check(UnregisterClassW(wc.name, wc.instance), "UnregisterClassW"); }
    }
}
'@
$result = [HiddenOverlayProbe]::Run()
"通过 $result hidden=true destroyed=true unregistered=true"
"Windows $([Environment]::OSVersion.Version) PowerShell $($PSVersionTable.PSVersion)"