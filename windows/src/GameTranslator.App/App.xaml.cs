// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.CompilerServices;
using System.Windows;
using GameTranslator.App.Services;
using GameTranslator.App.Theme;
using GameTranslator.Core;
using GameTranslator.Shell;

namespace GameTranslator.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // İndirilen dosyalardaki Windows Smart App Control (0xc0e90002) ve Zone.Identifier engellerini otomatik kaldır
        StartupGuard.UnblockFiles(AppContext.BaseDirectory);

        var renderFolder = e.Args is ["--render-screens" or "--render-arabic" or "--render-notice-review" or "--render-repair-084" or "--probe-capture" or "--render-dex-review", var folder] ? folder : null;
        // Eksik bir DLL, onu kullanan yöntem derlenirken hata verir. Bu yüzden denetim ve yakalama burada, uygulamanın
        // kendi türlerine dokunan kod ise ayrı yöntemde (Start) durur.
        var missing = StartupGuard.MissingFiles(AppContext.BaseDirectory);
        if (missing.Count > 0)
        {
            StartupGuard.Fail(this, StartupGuard.MissingMessage(missing), null, renderFolder);
            return;
        }
        if (renderFolder is null) StartupGuard.Watch(this);
        try
        {
            Start(renderFolder);
        }
        catch (Exception error)
        {
            StartupGuard.Fail(this, StartupGuard.ErrorMessage(error), error, renderFolder);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Start(string? renderFolder)
    {
        if (renderFolder is not null)
        {
            if(Environment.GetCommandLineArgs().Contains("--render-dex-review"))ScreenRenderer.RunDexReview(this,renderFolder);
            else if(Environment.GetCommandLineArgs().Contains("--render-repair-084"))RepairReviewRenderer084.Run(this,renderFolder);
            else if(Environment.GetCommandLineArgs().Contains("--render-notice-review"))NoticeReviewRenderer.Run(this,renderFolder);
            else if(Environment.GetCommandLineArgs().Contains("--probe-capture"))CaptureProbe.Run(this,renderFolder);
            else if(Environment.GetCommandLineArgs().Contains("--render-arabic"))ScreenRenderer.RunArabic(this,renderFolder);
            else ScreenRenderer.Run(this, renderFolder);
            return;
        }
        RemotePlayDiagnostics.Start();
        ThemeManager.Apply(Resources);
        ThemeManager.Follow(Resources);
        var settings = new FileSettingsStore();
        var firstRun = settings.IsNewInstallation && !System.IO.File.Exists(System.IO.Path.Combine(AppPaths.Data, "secure.dat"));
        var controller = new AppController(new LiveServices(), new DpapiAppStore(), settings, new WindowsSleepGuard(),
            Localizer.Current, action => Dispatcher.BeginInvoke(action))
        {
            // Samsung'un sertifika için giriş sayfası varsayılan tarayıcıda açılır.
            OpenInBrowser = url => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true }),
        };
        var window = new GameTranslator.App.Views.XboxTestWindow(controller, firstRun: firstRun);
        MainWindow = window;
        window.Show();
    }
}
