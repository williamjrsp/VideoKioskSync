using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace VideoKioskSync_Remote;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    public static MainWindow? CurrentInstance { get; private set; }

    public MainWindow()
    {
        CurrentInstance = this;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");

        var hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        if (scale <= 0) scale = 1.0;
        AppWindow.Resize(new SizeInt32((int)(1080 * scale), (int)(740 * scale)));

        RootFrame.Navigate(typeof(MainPage));
    }

    public bool IsDarkTheme => RootShell.RequestedTheme == ElementTheme.Dark;

    public void SetTheme(bool dark)
    {
        RootShell.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
    }
}
