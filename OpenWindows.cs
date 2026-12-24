using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace EdgeRail;

/// <summary>An open window, as Alt+Tab would list it.</summary>
public sealed class OpenWindow(IntPtr handle, string title)
{
    public IntPtr Handle => handle;
    public string Title => title;
    /// <summary>Filled in shortly after the window is listed, as reading them can be slow.</summary>
    public volatile Bitmap? Icon;
    public volatile string? App;
    /// <summary>The colour of the icon. Set before the icon itself.</summary>
    public Color Colour = IconColour.Neutral;
}

/// <summary>Lists open windows, most recently used first, and brings one to the front.</summary>
public static unsafe class OpenWindows
{
    static readonly ConcurrentDictionary<string, (Bitmap? Icon, string Name, Color Colour)> Cache = new();

    public static List<OpenWindow> List()
    {
        var found = new List<OpenWindow>();
        EnumWindows((h, _) =>
        {
            const long Tool = 0x80, App = 0x40000, NoActivate = 0x08000000;
            if (!IsWindowVisible(h)) return true;
            long style = GetWindowLongPtrW(h, -20);
            if ((style & Tool) != 0 || ((style & NoActivate) != 0 && (style & App) == 0)) return true;
            if (GetWindow(h, 4) != 0 && (style & App) == 0) return true; // a dialog belongs to its owner
            // Hidden by Windows: suspended store apps and windows on other virtual desktops.
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            char* text = stackalloc char[256];
            int n = GetWindowTextW(h, text, 256);
            if (n > 0) found.Add(new OpenWindow(h, new string(text, 0, n)));
            return true;
        }, 0);
        return found;
    }

    public static void Activate(IntPtr window)
    {
        if (!IsWindow(window)) return; // closed while the wheel was open
        Native.AllowForeground();
        if (IsIconic(window)) ShowWindowAsync(window, 9);
        if (!SetForegroundWindow(window)) SwitchToThisWindow(window, true);
    }

    /// <summary>Finds the app's name and icon. Slow, so call it away from the UI thread.</summary>
    public static void Describe(OpenWindow w)
    {
        var (path, package) = Program(w.Handle);
        string id = AppId(w.Handle);
        if (id == "") id = package;
        var (icon, name, colour) = Cache.GetOrAdd($"{id}|{path}", _ =>
        {
            // The app's own identity comes first: web apps and store apps share a host program.
            string label = "";
            var image = id == "" ? null : ShellIcon($@"shell:AppsFolder\{id}", out label);
            bool host = path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            if (image is null && path != "" && !host) image = ShellIcon(path, out _);
            if (label == "" && path != "" && !host)
                try { label = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; } catch (IOException) { }
            return (image, label, image is null ? IconColour.Neutral : IconColour.Of(image));
        });
        w.App = name;
        if (icon is null && WindowIcon(w.Handle) is { } own) (icon, colour) = (own, IconColour.Of(own));
        w.Colour = colour;
        w.Icon = icon;
    }

    /// <summary>The program behind a window, and the identity of a store app that does not put it on its window, such as WhatsApp.</summary>
    static (string Path, string Package) Program(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint id);
        var process = OpenProcess(0x1000, false, id);
        if (process == 0) return ("", "");
        try
        {
            StringBuilder path = new(1024), package = new(256);
            int pathSize = path.Capacity, packageSize = package.Capacity;
            return (QueryFullProcessImageNameW(process, 0, path, ref pathSize) ? path.ToString() : "",
                GetApplicationUserModelId(process, ref packageSize, package) == 0 ? package.ToString() : "");
        }
        finally { CloseHandle(process); }
    }

    static string AppId(IntPtr window)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return "";
        var key = new PropertyKey { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        if (store.GetValue(ref key, out var value) != 0) return "";
        string id = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
        PropVariantClear(ref value);
        return id;
    }

    static Bitmap? ShellIcon(string name, out string label)
    {
        label = "";
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(name, 0, ref iid, out var factory) != 0) return null;
        if (factory is IShellItem item && item.GetDisplayName(0, out var text) == 0)
        {
            label = Marshal.PtrToStringUni(text) ?? "";
            Marshal.FreeCoTaskMem(text);
        }
        if (factory.GetImage(new Size(128, 128), 4 | 1, out var handle) != 0) return null; // icon only, bigger is fine
        try
        {
            // Image.FromHbitmap would lose the transparency.
            using var plain = Image.FromHbitmap(handle);
            int w = plain.Width, h = plain.Height;
            var icon = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var bits = icon.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            int* header = stackalloc int[10]; // BITMAPINFOHEADER; a negative height means top row first
            (header[0], header[1], header[2], header[3]) = (40, w, -h, 1 | 32 << 16);
            var dc = GetDC(0);
            int rows = GetDIBits(dc, handle, 0, (uint)h, bits.Scan0, header, 0);
            ReleaseDC(0, dc);
            icon.UnlockBits(bits);
            if (rows == h) return icon;
            icon.Dispose();
            return null;
        }
        finally { DeleteObject(handle); }
    }

    static Bitmap? WindowIcon(IntPtr window)
    {
        SendMessageTimeoutW(window, 0x7F, 1, 0, 2, 100, out var icon); // give up on a hung app
        if (icon == 0) icon = GetClassLongPtrW(window, -14);
        if (icon == 0) return null;
        try { using var i = Icon.FromHandle(icon); return i.ToBitmap(); }
        catch (Exception e) when (e is ArgumentException or ExternalException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Format; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, A, B, C; public IntPtr Pointer, Extra; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap); }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        [PreserveSig] int GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(int form, out IntPtr name);
    }

    delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc proc, IntPtr data);
    [DllImport("user32")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr w, uint which);
    [DllImport("user32")] static extern long GetWindowLongPtrW(IntPtr w, int index);
    [DllImport("user32")] static extern IntPtr GetClassLongPtrW(IntPtr w, int index);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr w, char* text, int max);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint process);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr w, int command);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32")] static extern void SwitchToThisWindow(IntPtr w, bool altTab);
    [DllImport("user32")] static extern IntPtr SendMessageTimeoutW(IntPtr w, uint message, IntPtr wp, IntPtr lp, uint flags, uint ms, out IntPtr result);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("gdi32")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, IntPtr bits, int* info, uint usage);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr w, int attribute, out int value, int size);
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder text, ref int size);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int size, StringBuilder id);
    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr w, ref Guid iid, out IPropertyStore store);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string name, IntPtr context, ref Guid iid, out IShellItemImageFactory item);
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant value);
}
