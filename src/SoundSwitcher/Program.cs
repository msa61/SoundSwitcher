namespace SoundSwitcher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Only one tray icon at a time.
        using var mutex = new Mutex(initiallyOwned: true, @"Local\SoundSwitcher-SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance) return;

        ApplicationConfiguration.Initialize();

        // Never die silently: log anything unexpected so it can be diagnosed.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorLog.Write(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ErrorLog.Write(ex);
        };

        // No form is ever created, so install the UI sync context ourselves; audio device
        // notifications arrive on COM worker threads and are marshalled back through it.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        Application.Run(new TrayApplicationContext());
    }
}
