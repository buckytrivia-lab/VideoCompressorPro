using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Video_Compressor_Pro
{
    /// <summary>
    /// The application window. This hosts a Frame that displays pages. Add your
    /// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
    /// can use Page features such as navigation events and the Loaded lifecycle.
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            AppTitleBar.Loaded += (_, _) => UpdateCaptionColors();
            AppTitleBar.ActualThemeChanged += (_, _) => UpdateCaptionColors();

            AppWindow.SetIcon("Assets/AppIcon.ico");

            // Navigate the root frame to the main page on startup.
            RootFrame.Navigate(typeof(MainPage));
            ((MainPage)RootFrame.Content).Attach(this);
        }

        private void UpdateCaptionColors()
        {
            if (!Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported()) return;

            var caption = AppWindow.TitleBar;
            bool light = AppTitleBar.ActualTheme == ElementTheme.Light;
            var ink = light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White;
            caption.ButtonForegroundColor = ink;
            caption.ButtonInactiveForegroundColor = light ? Microsoft.UI.Colors.DimGray : Microsoft.UI.Colors.Silver;
            caption.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
            caption.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            caption.ButtonHoverForegroundColor = ink;
            caption.ButtonPressedForegroundColor = ink;
            caption.ButtonHoverBackgroundColor = Windows.UI.Color.FromArgb(28, ink.R, ink.G, ink.B);
            caption.ButtonPressedBackgroundColor = Windows.UI.Color.FromArgb(48, ink.R, ink.G, ink.B);
        }
    }
}
