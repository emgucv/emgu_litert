namespace Maui.Demo.Lite;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
        // Light or dark, following the device (Theme.cs, the Emgu CV demo's palette). Pages take their colours when they
        // are built, so a change rebuilds them - at once on the home page, else when the user is back on it (a chat or a
        // live camera in progress isn't thrown away).
        RequestedThemeChanged += (s, e) => MainThread.BeginInvokeOnMainThread(() =>
        {
            if (Shell.Current?.Navigation.NavigationStack.Count > 1 || Shell.Current?.Navigation.ModalStack.Count > 0)
                ThemeChangePending = true;
            else
                RebuildPages();
        });
        Emgu.CV.Platform.Maui.MauiInvoke.Init();
        Emgu.TF.Lite.Platform.Maui.MauiInvoke.Init();
        // Debug builds: log UI thread stalls (see UiStallWatchdog).
        UiStallWatchdog.Start();
        // A scheduled task's answer tapped: the chat page shows (it opens the run's chat when it appears).
        Emgu.LiteRT.LM.Maui.ChatLaunch.OpenChatRequested += chatId => _ = ShowChatPageAsync();

	}

    /// <summary>The light / dark setting changed while a page above the home page was open (MainPage rebuilds on return).</summary>
    internal static bool ThemeChangePending { get; set; }

    /// <summary>Build the app's pages again in the current theme's colours (back on the home page).</summary>
    internal static void RebuildPages()
    {
        ThemeChangePending = false;
        if (Current == null)
            return;
        foreach (var window in Current.Windows)
            window.Page = new AppShell();
    }

    private static async Task ShowChatPageAsync()
    {
        INavigation? navigation = Shell.Current?.Navigation;
        if (navigation == null)
            return;
        // The chat page already open, under another page (Storage...): back to it; else a new one.
        if (navigation.NavigationStack.Any(p => p is LiteRtLmChatPage))
        {
            while (navigation.NavigationStack.LastOrDefault() is not LiteRtLmChatPage)
                await navigation.PopAsync(false);
        }
        else
            await navigation.PushAsync(new LiteRtLmChatPage());
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new AppShell());
    }
}
