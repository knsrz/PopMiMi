using System.IO;
using System.Windows;
using PopMiMi;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int status = 1;
        app.Startup += async (_, _) =>
        {
            try
            {
                Theme.Initialize(PopMiMi.ThemeMode.System);
                var toolbar = new ToolbarWindow(() => { }, () => { }, _ => { });
                var first = toolbar.ShowCopiedFeedbackAsync();
                toolbar.CancelFeedback();
                var second = toolbar.ShowCopiedFeedbackAsync();
                if (await first || !await second)
                    throw new InvalidOperationException("Only the current copy feedback may dismiss the toolbar.");
                toolbar.Close();

                var root = Directory.CreateTempSubdirectory("PopMiMi-Test-");
                var directory = root.CreateSubdirectory("PopMiMi-Update-test");
                var installer = Path.Combine(directory.FullName, "PopMiMi-v1.4.0-win-x64-Setup.exe");
                var unrelated = Path.Combine(directory.FullName, "keep.txt");
                File.WriteAllText(unrelated, "keep");
                using (File.Create(installer))
                {
                    AppUpdates.CleanPreviousDownloads(root.FullName);
                    if (!File.Exists(installer))
                        throw new IOException("Active installer was removed.");
                }
                await Task.Delay(TimeSpan.FromSeconds(6));
                if (File.Exists(installer) || !File.Exists(unrelated))
                    throw new IOException("Released installer cleanup failed.");
                File.Delete(unrelated);
                directory.Delete();
                root.Delete();
                Console.WriteLine("PASS toolbar feedback cancellation and locked update cleanup");
                status = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
            }
            finally
            {
                Theme.Cleanup();
                app.Shutdown();
            }
        };
        app.Run();
        return status;
    }
}
